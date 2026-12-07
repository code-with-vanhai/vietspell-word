#!/usr/bin/env python3
"""Build VSLX v1 from the pinned Vietnamese Wiktionary extraction."""
import argparse
import gzip
import hashlib
import json
from pathlib import Path
import struct
import unicodedata as ud

SOURCE_SHA256 = '1f0abd21982660b5fc2eff5eb3fbacbed2d9fe8f476af794dbed0d927ffb8187'
HEAD_POS = {'noun', 'verb', 'adj', 'adv', 'phrase'}
VOCAB_POS = HEAD_POS | {'pron', 'conj', 'prep', 'num', 'particle', 'det', 'intj'}
EXCLUDED = {'misspelling', 'obsolete', 'archaic', 'proper-noun', 'abbreviation', 'alternative-spelling'}
TONES = frozenset('\u0300\u0301\u0303\u0309\u0323')
IY_ONSETS = frozenset(('k', 'l', 'm', 't', 'h', 'qu', 's', 'v', 'b', 'd', 'n', 'r', 'x'))
FIRST_ID = 16


def canonical(word):
    nfd = ud.normalize('NFD', word)
    base = ''.join(c for c in nfd if c not in TONES)
    tone = ''.join(c for c in nfd if c in TONES)
    if base.endswith(('oa', 'oe', 'uy')) and not base.endswith(('qoa', 'qoe', 'quy')):
        word = base + tone
    if base.endswith(('i', 'y')) and base[:-1] in IY_ONSETS:
        word = base[:-1] + 'i' + tone
    return ud.normalize('NFC', word)


def extract(rows):
    words, pairs, triples = set(), set(), set()
    for line in rows:
        row = json.loads(line)
        pos = row.get('pos')
        if row.get('lang_code') != 'vi' or pos not in VOCAB_POS:
            continue
        head = ud.normalize('NFC', row['word']).split(' ')
        if not (1 <= len(head) <= 3 and all(w.isalpha() and w.islower() for w in head)):
            continue
        if not any(not EXCLUDED.intersection(s.get('tags', ())) for s in row.get('senses', ())):
            continue
        tokens = tuple(canonical(w) for w in head)
        words.update(tokens)
        if pos in HEAD_POS:
            if len(tokens) == 2:
                pairs.add(tokens)
            elif len(tokens) == 3:
                triples.add(tokens)
    return words, pairs, triples


def pack(seq, width):
    result = 0
    for item in seq:
        result = (result << width) | item
    return result


def write_index(out, words, pairs, triples):
    # Sort by UTF-16 code unit for .NET ordinal binary search, not Unicode scalar order.
    ordered = sorted(words, key=lambda s: s.encode('utf-16-be'))
    ids = {word: i for i, word in enumerate(ordered, FIRST_ID)}
    if len(ids) + FIRST_ID > 65536:
        raise ValueError('Syllable IDs exceed uint16')
    offsets = [0]
    blob = bytearray()
    for word in ordered:
        blob.extend(word.encode('utf-16-le'))
        offsets.append(len(blob) // 2)
    pair_ids = [tuple(ids[w] for w in pair) for pair in pairs]
    triple_ids = [tuple(ids[w] for w in triple) for triple in triples]
    out.write(struct.pack('<4sIIIII', b'VSLX', 1, len(words), offsets[-1], len(pairs), len(triples)))
    out.write(struct.pack(f'<{len(offsets)}I', *offsets))
    out.write(blob)
    # Each rotation is sorted with the candidate in the low 16 bits.
    for seqs, size, fmt in ((pair_ids, 2, 'I'), (triple_ids, 3, 'Q')):
        for shift in range(size):
            values = sorted(pack(seq[shift:] + seq[:shift], 16) for seq in seqs)
            out.write(struct.pack(f'<{len(values)}{fmt}', *values))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('dump', type=Path)
    parser.add_argument('output', type=Path)
    args = parser.parse_args()
    digest = hashlib.sha256()
    # Hash and parse the same open input; a mismatched upstream dump creates no output.
    with args.dump.open('rb') as raw:
        for block in iter(lambda: raw.read(1 << 20), b''):
            digest.update(block)
        if digest.hexdigest() != SOURCE_SHA256:
            parser.error(f'dump SHA-256 mismatch: {digest.hexdigest()}')
        raw.seek(0)
        with gzip.open(raw, 'rt', encoding='utf-8') as source:
            words, pairs, triples = extract(source)
    with args.output.open('wb') as out:
        write_index(out, words, pairs, triples)
    print(f'{len(words)} syllables, {len(pairs)} bigrams, {len(triples)} trigrams; {args.output.stat().st_size} bytes')


if __name__ == '__main__':
    main()
