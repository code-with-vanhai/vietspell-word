#!/usr/bin/env python3
"""Build VSNG v1 (3-gram language model) from the pinned Vietnamese Wikipedia dump.

Licensed under MIT (code). Output ngram-vi.bin is an adaptation of Vietnamese Wikipedia
(CC BY-SA 4.0) pinned to the exact lexicon-vi.bin vocabulary.
"""
import argparse
import bz2
from collections import Counter
import hashlib
import html
import math
from pathlib import Path
import re
import struct
import sys
import unicodedata as ud
import xml.etree.ElementTree as ET
import zlib

# Allow running either as `python3 tools/build_ngram_data.py` or imported as `tools.build_ngram_data`.
if __package__ in (None, ''):
    sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from tools.build_tier2_data import FIRST_ID, canonical

SOURCE_SHA256 = '564426089b2a122773c79fd9b37cc325cf25ae8cd38db78527e55f573d0028d7'
SOURCE_NAME = 'viwiki-20261201-pages-articles1.xml-p1p832082.bz2'

UNK = 0
BOS = 1
EOS = 2
NUM = 3
CAP = 4
ENG = 5

BACKOFF_ALPHA_MILLI = 400
DISCOUNT = 0.75
MAX_NEG_LOGP = 16.0

# Clause / sentence separators matching the C# detector.
CLAUSE_SPLIT_RE = re.compile(r'[.!?\u2026,;:\(\)\[\]\{\}\u201c\u201d"\u2014\u2013\r\n\t\u0007\u000b]+')
TOKEN_RE = re.compile(r'\S+')
WORD_RE = re.compile(r'^[^\W\d_]+$', re.UNICODE)
NUM_RE = re.compile(r'^\d+(?:[.,:/-]\d+)*%?$')
JOINED_CONNECTOR_RE = re.compile(r'[-/\u2011\\\.@\'\u2019_]')

# Wikitext cleaning regexes.
REDIRECT_RE = re.compile(r'^\s*#(?:redirect|đổi)\b', re.IGNORECASE)
TAIL_SECTION_RE = re.compile(
    r'^\s*==+\s*(?:tham khảo|liên kết ngoài|chú thích|xem thêm|đọc thêm|nguồn|thư mục)\s*==+',
    re.IGNORECASE | re.MULTILINE,
)
COMMENT_RE = re.compile(r'<!--.*?-->', re.DOTALL)
REF_PAIR_RE = re.compile(r'<ref\b[^>]*>.*?</ref>', re.IGNORECASE | re.DOTALL)
SKIP_TAG_RE = re.compile(
    r'<(?:math|code|pre|gallery|timeline|source|syntaxhighlight|nowiki|score|chem|hiero)\b[^>]*>.*?'
    r'</(?:math|code|pre|gallery|timeline|source|syntaxhighlight|nowiki|score|chem|hiero)>',
    re.IGNORECASE | re.DOTALL,
)
HTML_TAG_RE = re.compile(r'<[^>]+>')
URL_RE = re.compile(r'https?://\S+')
EXT_LINK_RE = re.compile(r'\[https?://[^\s\]]+(?:\s+([^\]]+))?\]')
FILE_CAT_RE = re.compile(
    r'\[\[(?:tập tin|hình|file|image|thể loại|category|media|phương tiện):[^\]]*\]\]',
    re.IGNORECASE,
)
WIKILINK_RE = re.compile(r'\[\[(?:[^|\]]*\|)?([^\]]+)\]\]')
BOLD_ITALIC_RE = re.compile(r"'{2,5}")


def load_lexicon_vocab(path: Path):
    """Load canonical syllable -> ID map and exact 32-byte vocabulary hash from VSLX v1."""
    raw = path.read_bytes()
    if len(raw) < 24:
        raise ValueError('Lexicon file too small')
    magic, version, words, units, bigrams, trigrams = struct.unpack_from('<4sIIIII', raw, 0)
    if magic != b'VSLX' or version != 1:
        raise ValueError(f'Unsupported lexicon header: {magic!r} v{version}')
    offsets_end = 24 + 4 * (words + 1)
    letters_end = offsets_end + 2 * units
    if letters_end > len(raw):
        raise ValueError('Truncated lexicon vocabulary section')

    # Vocabulary hash covers (words, units, offsets LE, letters LE) — exact match with C#.
    vocab_hash = hashlib.sha256()
    vocab_hash.update(struct.pack('<II', words, units))
    vocab_hash.update(raw[24:letters_end])

    offsets = struct.unpack_from(f'<{words + 1}I', raw, 24)
    letters = raw[offsets_end:letters_end].decode('utf-16-le')
    vocab = {}
    for idx in range(words):
        vocab[letters[offsets[idx]:offsets[idx + 1]]] = idx + FIRST_ID
    return vocab, words, vocab_hash.digest()


TEMPLATE_TOKEN_RE = re.compile(r'\{\{|\}\}')
TABLE_TOKEN_RE = re.compile(r'\{\||\|\}')


def strip_nested(text: str, token_re: re.Pattern, open_tok: str) -> str:
    """Remove balanced wiki templates {{...}} or tables {|...|} by jumping between markers."""
    if open_tok not in text:
        return text
    parts = []
    depth = 0
    cursor = 0
    for m in token_re.finditer(text):
        tok = m.group(0)
        if tok == open_tok:
            if depth == 0:
                parts.append(text[cursor:m.start()])
            depth += 1
        elif depth > 0:
            depth -= 1
            if depth == 0:
                cursor = m.end()
    if depth == 0:
        parts.append(text[cursor:])
    return ''.join(parts)


def clean_wikitext(raw: str) -> str:
    """Convert raw MediaWiki article markup into clean prose paragraphs."""
    if not raw or REDIRECT_RE.match(raw):
        return ''
    m = TAIL_SECTION_RE.search(raw)
    if m:
        raw = raw[:m.start()]
    text = COMMENT_RE.sub(' ', raw)
    text = REF_PAIR_RE.sub(' ', text)
    text = SKIP_TAG_RE.sub(' ', text)
    text = strip_nested(text, TABLE_TOKEN_RE, '{|')
    text = strip_nested(text, TEMPLATE_TOKEN_RE, '{{')
    # Iteratively strip nested file/category links then unwrap ordinary wiki links.
    for _ in range(2):
        text = FILE_CAT_RE.sub(' ', text)
    text = WIKILINK_RE.sub(r'\1', text)
    text = EXT_LINK_RE.sub(lambda match: match.group(1) or ' ', text)
    text = URL_RE.sub(' ', text)
    text = HTML_TAG_RE.sub(' ', text)
    text = BOLD_ITALIC_RE.sub('', text)
    text = html.unescape(text)

    kept_lines = []
    for line in text.splitlines():
        s = line.strip()
        if not s:
            continue
        if s[0] in ('=', '|', '!', '{', '}', '-', ':', ';'):
            continue
        if s[0] in ('*', '#'):
            s = s.lstrip('*# ').strip()
            if not s:
                continue
        kept_lines.append(s)
    return '\n'.join(kept_lines)


def _classify_word(tok: str, vocab: dict, cache: dict) -> tuple[int, bool]:
    """Return (lower_id_or_sentinel, starts_upper) for a raw whitespace token."""
    hit = cache.get(tok)
    if hit is not None:
        return hit
    tok_nfc = ud.normalize('NFC', tok) if not tok.isascii() else tok
    if NUM_RE.match(tok_nfc):
        res = (NUM, False)
    elif JOINED_CONNECTOR_RE.search(tok_nfc) or not WORD_RE.match(tok_nfc):
        res = (UNK, False)
    else:
        first_upper = tok_nfc[0].isupper()
        if any(ch.isupper() for ch in tok_nfc[1:]):
            res = (CAP, True)
        else:
            key = canonical(tok_nfc.lower())
            wid = vocab.get(key)
            if wid is not None:
                res = (wid, first_upper)
            elif tok_nfc.isascii():
                res = (ENG, first_upper)
            else:
                res = (UNK, first_upper)
    if len(cache) < 250_000:
        cache[tok] = res
    return res


def tokenize_clause(clause: str, vocab: dict, cache: dict = None) -> list[int]:
    """Map one clause into canonical IDs + sentinels (0..5), matching C# detector semantics."""
    raw_tokens = clause.split()
    if not raw_tokens:
        return []
    if cache is None:
        cache = {}
    classified = [_classify_word(tok, vocab, cache) for tok in raw_tokens]
    n = len(classified)
    ids = []
    for idx, (wid, first_upper) in enumerate(classified):
        if first_upper and wid != CAP:
            if idx > 0 or (idx + 1 < n and classified[idx + 1][1]):
                ids.append(CAP)
                continue
        ids.append(wid)
    return ids


def iter_clauses_from_text(text: str, vocab: dict, cache: dict = None):
    """Yield token-ID sequences for prose clauses containing Vietnamese tokens."""
    if cache is None:
        cache = {}
    for piece in CLAUSE_SPLIT_RE.split(text):
        if not piece or piece.isspace():
            continue
        ids = tokenize_clause(piece, vocab, cache)
        if len(ids) < 2:
            continue
        for i in ids:
            if i >= FIRST_ID:
                yield ids
                break


def iter_viwiki_articles(bz2_path: Path, verify_sha256: bool = True, max_articles: int = 0):
    """Stream main-namespace article texts from a MediaWiki XML .bz2 dump."""
    if verify_sha256:
        digest = hashlib.sha256()
        with bz2_path.open('rb') as raw:
            for block in iter(lambda: raw.read(1 << 20), b''):
                digest.update(block)
        if digest.hexdigest() != SOURCE_SHA256:
            raise ValueError(f'dump SHA-256 mismatch: {digest.hexdigest()} (expected {SOURCE_SHA256})')

    count = 0
    with bz2.open(bz2_path, 'rb') as stream:
        ns = None
        text = None
        for event, elem in ET.iterparse(stream, events=('end',)):
            tag = elem.tag
            if tag.endswith('}ns') or tag == 'ns':
                ns = (elem.text or '').strip()
            elif tag.endswith('}text') or tag == 'text':
                text = elem.text or ''
            elif tag.endswith('}page') or tag == 'page':
                if ns == '0' and text:
                    yield text
                    count += 1
                    if max_articles and count >= max_articles:
                        elem.clear()
                        break
                ns = None
                text = None
                elem.clear()


def count_ngrams(clause_iter, vocab_size: int, prune_every: int = 0, prune_min: int = 2):
    """Count unigrams, bigrams, and trigrams using packed integer keys."""
    unigrams = [0] * vocab_size
    bigrams = {}
    trigrams = {}
    clauses = 0
    tokens = 0
    bi_get = bigrams.get
    tri_get = trigrams.get

    for ids in clause_iter:
        clauses += 1
        tokens += len(ids)
        seq = [BOS] + ids + [EOS]
        for tid in seq:
            unigrams[tid] += 1
        slen = len(seq)
        for i in range(slen - 1):
            a = seq[i]
            b = seq[i + 1]
            if a != UNK and b != UNK and (a >= FIRST_ID or b >= FIRST_ID):
                k = (a << 16) | b
                bigrams[k] = bi_get(k, 0) + 1
        for i in range(slen - 2):
            a = seq[i]
            b = seq[i + 1]
            c = seq[i + 2]
            if a != UNK and b != UNK and c != UNK and (a >= FIRST_ID or b >= FIRST_ID or c >= FIRST_ID):
                k = (a << 32) | (b << 16) | c
                trigrams[k] = tri_get(k, 0) + 1

        if prune_every and clauses % prune_every == 0:
            trigrams = {k: v for k, v in trigrams.items() if v >= prune_min}
            tri_get = trigrams.get

    return unigrams, bigrams, trigrams, clauses, tokens


def encode_uleb128(value: int, buf: bytearray):
    while True:
        byte = value & 0x7F
        value >>= 7
        if value:
            buf.append(byte | 0x80)
        else:
            buf.append(byte)
            return


def quantize_logp(logp: float, max_val: int) -> int:
    # Store magnitude in [0, MAX_NEG_LOGP] -> [0, max_val]; 0 means logP = 0.0.
    neg = -logp
    if neg <= 0.0:
        return 0
    if neg >= MAX_NEG_LOGP:
        return max_val
    return int(round((neg / MAX_NEG_LOGP) * max_val))


def _grams_for_output(items, minimum, limit, association_denominator):
    kept = [(key, count) for key, count in items if count >= minimum]
    if limit and len(kept) > limit:
        # At equal counts, a smaller denominator means a stronger association.
        # Break exact ties with a reversible hash rather than vocabulary order.
        kept.sort(key=lambda row: (-row[1], association_denominator(row[0]),
                                  (row[0] * 0x9E3779B97F4A7C15) & 0xFFFFFFFFFFFFFFFF))
        del kept[limit:]
    kept.sort(key=lambda row: row[0])
    return kept


def write_ngram(
    out,
    vocab_word_count: int,
    vocab_hash: bytes,
    unigrams: list[int],
    bigrams: Counter,
    trigrams: Counter,
    min_bigram: int = 3,
    min_trigram: int = 4,
    max_bigrams: int = 600_000,
    max_trigrams: int = 2_000_000,
):
    """Serialize VSNG v1 deterministically with uncompressed header + raw Deflate body."""
    if len(vocab_hash) != 32:
        raise ValueError('vocab_hash must be 32 bytes')
    vocab_size = FIRST_ID + vocab_word_count
    if len(unigrams) != vocab_size:
        raise ValueError(f'Expected {vocab_size} unigram slots, got {len(unigrams)}')

    kept_bi = _grams_for_output(
        bigrams.items(), min_bigram, max_bigrams,
        lambda key: max(1, unigrams[key >> 16]) * max(1, unigrams[key & 0xffff]),
    )
    # The unpruned prefix distribution supplies the denominator, even when the prefix
    # is absent from the final bigram index.
    tri_with_prefix = ((key, count) for key, count in trigrams.items() if bigrams.get(key >> 16))
    kept_tri = _grams_for_output(
        tri_with_prefix, min_trigram, max_trigrams,
        lambda key: bigrams[key >> 16] * max(1, unigrams[key & 0xffff]),
    )

    # Uncompressed 56-byte header.
    out.write(struct.pack(
        '<4sII32sIII',
        b'VSNG',
        1,
        vocab_word_count,
        vocab_hash,
        len(kept_bi),
        len(kept_tri),
        BACKOFF_ALPHA_MILLI,
    ))

    # Build uncompressed body, then compress with raw Deflate (RFC 1951, wbits=-15).
    body = bytearray()
    total_uni = sum(unigrams) + vocab_size
    for c in unigrams:
        capped_u = min(c, 0xFFFFFFFF)
        logp = math.log((c + 1.0) / total_uni)
        body.extend(struct.pack('<If', capped_u, logp))

    prev_bi = 0
    for key, count in kept_bi:
        w1 = key >> 16
        denom = max(unigrams[w1], count)
        prob = max(count - DISCOUNT, 0.1) / denom
        logp = math.log(prob)
        qlogp = quantize_logp(logp, 65535)
        capped = min(count, 65535)
        encode_uleb128(key - prev_bi, body)
        prev_bi = key
        body.extend(struct.pack('<HH', capped, qlogp))

    prev_tri = 0
    for key, count in kept_tri:
        prefix = key >> 16
        denom = max(bigrams[prefix], count)
        prob = max(count - DISCOUNT, 0.1) / denom
        logp = math.log(prob)
        qlogp = quantize_logp(logp, 255)
        capped = min(count, 255)
        encode_uleb128(key - prev_tri, body)
        prev_tri = key
        body.append(qlogp)
        body.append(capped)

    compressor = zlib.compressobj(level=6, method=zlib.DEFLATED, wbits=-15)
    out.write(compressor.compress(body))
    out.write(compressor.flush())

    return len(kept_bi), len(kept_tri)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('dump', type=Path, help='Pinned viwiki XML .bz2 dump')
    parser.add_argument('lexicon', type=Path, help='VSLX v1 lexicon-vi.bin')
    parser.add_argument('output', type=Path, help='Output VSNG v1 ngram-vi.bin')
    parser.add_argument('--min-bigram', type=int, default=3)
    parser.add_argument('--min-trigram', type=int, default=4)
    parser.add_argument('--max-bigrams', type=int, default=600_000)
    parser.add_argument('--max-trigrams', type=int, default=2_000_000)
    args = parser.parse_args()

    vocab, word_count, vocab_hash = load_lexicon_vocab(args.lexicon)
    vocab_size = FIRST_ID + word_count

    def clauses():
        articles = 0
        tok_cache = {}
        for raw_text in iter_viwiki_articles(args.dump, verify_sha256=True):
            articles += 1
            clean = clean_wikitext(raw_text)
            if clean:
                yield from iter_clauses_from_text(clean, vocab, tok_cache)
            if articles % 25000 == 0:
                print(f'  parsed {articles} articles...', file=sys.stderr, flush=True)

    try:
        unigrams, bigrams, trigrams, n_clauses, n_tokens = count_ngrams(
            clauses(), vocab_size, prune_every=0
        )
    except ValueError as err:
        parser.error(str(err))

    tmp_out = args.output.with_suffix(args.output.suffix + '.tmp')
    with tmp_out.open('wb') as out:
        nbi, ntri = write_ngram(
            out,
            word_count,
            vocab_hash,
            unigrams,
            bigrams,
            trigrams,
            min_bigram=args.min_bigram,
            min_trigram=args.min_trigram,
            max_bigrams=args.max_bigrams,
            max_trigrams=args.max_trigrams,
        )
    tmp_out.replace(args.output)
    size = args.output.stat().st_size
    ram_bytes = vocab_size * 8 + nbi * 8 + ntri * 8
    print(
        f'{n_clauses} clauses, {n_tokens} tokens; '
        f'{nbi} bigrams, {ntri} trigrams; '
        f'disk={size:,} bytes ({size / 1048576:.2f} MB), '
        f'ram={ram_bytes:,} bytes ({ram_bytes / 1048576:.2f} MB)'
    )


if __name__ == '__main__':
    main()
