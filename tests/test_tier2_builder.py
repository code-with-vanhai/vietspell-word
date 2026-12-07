import io
import json
from pathlib import Path
import struct
import subprocess
import sys
import tempfile
import unittest

from tools.build_tier2_data import canonical, extract, write_index


class Tier2BuilderTest(unittest.TestCase):
    def test_normalization_and_headword_filter(self):
        def row(word, *, pos='noun', lang='vi', tags=()):
            return json.dumps(dict(word=word, pos=pos, lang_code=lang, senses=[dict(tags=tags)]))

        data = extract([row('hòa bình'), row('hoà bình'), row('lí luận'), row('lý luận'),
                        row('nói năng nhỏ'), row('của', pos='prep'), row('đúng sai', tags=['misspelling']),
                        row('thử thách', lang='en'), row('Trân Trọng')])
        self.assertEqual(data, ({'hoà', 'bình', 'lí', 'luận', 'nói', 'năng', 'nhỏ', 'của'},
                                {('hoà', 'bình'), ('lí', 'luận')}, {('nói', 'năng', 'nhỏ')}))
        for a, b in [('thúy', 'thuý'), ('khỏe', 'khoẻ'), ('kĩ', 'kỹ'), ('mĩ', 'mỹ'), ('tỉ', 'tỷ'), ('qui', 'quy')]:
            self.assertEqual(canonical(a), canonical(b))
        self.assertNotEqual(canonical('toán'), canonical('tóan'))

    def test_deterministic_binary_and_index_rotations(self):
        words = ['đẹp', 'tiếng', 'việt']
        pair = [('tiếng', 'việt')]
        triple = [('việt', 'đẹp', 'tiếng')]
        left, right = io.BytesIO(), io.BytesIO()
        write_index(left, words, pair, triple)
        write_index(right, list(reversed(words)), pair, triple)
        self.assertEqual(left.getvalue(), right.getvalue())
        magic, version, n, chars, pairs, triples = struct.unpack_from('<4sIIIII', left.getvalue())
        self.assertEqual((magic, version, n, chars, pairs, triples), (b'VSLX', 1, 3, 12, 1, 1))
        self.assertEqual(struct.unpack_from('<IIQQQ', left.getvalue(), 24 + 4 * (n + 1) + 2 * chars),
                         (16 << 16 | 17, 17 << 16 | 16, 17 << 32 | 18 << 16 | 16,
                          18 << 32 | 16 << 16 | 17, 16 << 32 | 17 << 16 | 18))

    def test_unpinned_archive_cannot_overwrite_existing_output(self):
        with tempfile.TemporaryDirectory() as tmp:
            source, output = (Path(tmp) / name for name in ('wrong.gz', 'lexicon-vi.bin'))
            source.write_bytes(b'invalid dump')
            output.write_bytes(b'original')
            builder = Path(__file__).resolve().parents[1] / 'tools' / 'build_tier2_data.py'
            run = subprocess.run([sys.executable, str(builder), str(source), str(output)], capture_output=True)
            self.assertNotEqual(run.returncode, 0)
            self.assertIn(b'SHA-256 mismatch', run.stderr)
            self.assertEqual(output.read_bytes(), b'original')
