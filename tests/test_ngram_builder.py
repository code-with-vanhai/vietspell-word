import io
from pathlib import Path
import struct
import subprocess
import sys
import tempfile
import unittest
import xml.etree.ElementTree as ET
import zlib

from tools.build_tier2_data import FIRST_ID, write_index
from tools.build_ngram_data import (
    BOS,
    CAP,
    ENG,
    EOS,
    NUM,
    UNK,
    clean_wikitext,
    count_ngrams,
    iter_clauses_from_text,
    load_lexicon_vocab,
    tokenize_clause,
    write_ngram,
)


class NgramBuilderTest(unittest.TestCase):
    def test_wikitext_cleaner_strips_markup_and_tail_sections(self):
        self.assertEqual(clean_wikitext('#REDIRECT [[Trang khác]]'), '')
        raw = (
            '{{Infobox|a={{nested|1}}}}\n'
            '{| class="wikitable"\n| a || b\n|}\n'
            '[[Tập tin:Anh.jpg|thumb|Chú thích]]\n'
            "'''Tiếng Việt''' là [[Ngôn ngữ học|ngôn ngữ]] chính thức<ref>nguồn</ref>.\n"
            '== Tham khảo ==\n'
            'Nội dung tham khảo không được lấy.'
        )
        cleaned = clean_wikitext(raw)
        self.assertIn('Tiếng Việt là ngôn ngữ chính thức', cleaned)
        self.assertNotIn('Infobox', cleaned)
        self.assertNotIn('wikitable', cleaned)
        self.assertNotIn('Anh.jpg', cleaned)
        self.assertNotIn('nguồn', cleaned)
        self.assertNotIn('Nội dung tham khảo', cleaned)

    def test_tokenization_sentinels_and_canonical_variants(self):
        vocab = {
            'buổi': 16, 'sáng': 17, 'lí': 18, 'hoà': 19,
            'no': 20, 'lo': 21, 'líu': 22, 'dùng': 23,
        }
        # Clause-initial single cap lowercases; mid-clause cap -> CAP; multi-word initial cap -> CAP CAP.
        self.assertEqual(tokenize_clause('Buổi sáng dùng database 2026', vocab), [16, 17, 23, ENG, NUM])
        self.assertEqual(tokenize_clause('Microsoft Word dùng líu no', vocab), [CAP, CAP, 23, 22, 20])
        self.assertEqual(tokenize_clause('hòa hoà lý lí', vocab), [19, 19, 18, 18])
        self.assertEqual(tokenize_clause('VN-01 chậmm@example.com', vocab), [UNK, UNK])

    def test_deterministic_vsng_binary_and_lexicon_vocab_hash(self):
        with tempfile.TemporaryDirectory() as tmp:
            lex_path = Path(tmp) / 'lexicon-vi.bin'
            words = ['rực', 'rỡ', 'thật', 'líu', 'lo', 'no', 'trò', 'chuyện']
            pairs = [('rực', 'rỡ'), ('líu', 'lo'), ('trò', 'chuyện')]
            with lex_path.open('wb') as f:
                write_index(f, words, pairs, [])
            vocab, wc, vh = load_lexicon_vocab(lex_path)
            self.assertEqual(wc, len(words))
            self.assertEqual(len(vh), 32)

            text = 'thật rực rỡ. thật rực rỡ. thật rực rỡ. thật rực rỡ.\nlíu lo. líu lo. líu lo. líu lo.'
            clauses_a = list(iter_clauses_from_text(text, vocab))
            clauses_b = list(reversed(clauses_a))
            ua, bia, tria, _, _ = count_ngrams(clauses_a, FIRST_ID + wc)
            ub, bib, trib, _, _ = count_ngrams(clauses_b, FIRST_ID + wc)

            left, right = io.BytesIO(), io.BytesIO()
            write_ngram(left, wc, vh, ua, bia, tria, min_bigram=2, min_trigram=2)
            write_ngram(right, wc, vh, ub, bib, trib, min_bigram=2, min_trigram=2)
            self.assertEqual(left.getvalue(), right.getvalue())

            raw = left.getvalue()
            magic, ver, h_wc, h_vh, nbi, ntri, alpha_m = struct.unpack_from('<4sII32sIII', raw, 0)
            self.assertEqual((magic, ver, h_wc, h_vh, alpha_m), (b'VSNG', 1, wc, vh, 400))
            self.assertGreater(nbi, 0)
            self.assertGreater(ntri, 0)
            # Raw Deflate body must decompress cleanly.
            body = zlib.decompress(raw[56:], -15)
            self.assertGreater(len(body), (FIRST_ID + wc) * 8)

    def test_truncation_prefers_association_to_alphabetical_key(self):
        # Equal counts: the later IDs have a stronger association than the first entries.
        first, last = (16 << 16) | 17, (19 << 16) | 18
        first_tri, last_tri = (first << 16) | 17, (last << 16) | 18
        unigram = [0] * 16 + [200, 300, 5, 10]
        out = io.BytesIO()
        write_ngram(out, 4, bytes(32), unigram, {first: 4, last: 4}, {first_tri: 3, last_tri: 3},
                    min_trigram=3, max_bigrams=1, max_trigrams=1)
        body = io.BytesIO(zlib.decompress(out.getvalue()[56:], -15))
        body.seek(8 * len(unigram))

        def read_key():
            value, shift = 0, 0
            while True:
                byte = body.read(1)[0]
                value |= (byte & 127) << shift
                if byte < 128:
                    return value
                shift += 7

        self.assertEqual(read_key(), last)
        body.read(4)
        self.assertEqual(read_key(), last_tri)

    def test_unpinned_dump_cannot_overwrite_existing_ngram_output(self):
        with tempfile.TemporaryDirectory() as tmp:
            lex = Path(tmp) / 'lexicon-vi.bin'
            with lex.open('wb') as f:
                write_index(f, ['rực', 'rỡ'], [('rực', 'rỡ')], [])
            dump = Path(tmp) / 'wrong.bz2'
            output = Path(tmp) / 'ngram-vi.bin'
            dump.write_bytes(b'not the pinned dump')
            output.write_bytes(b'keep-me')
            builder = Path(__file__).resolve().parents[1] / 'tools' / 'build_ngram_data.py'
            run = subprocess.run(
                [sys.executable, str(builder), str(dump), str(lex), str(output)],
                capture_output=True,
            )
            self.assertNotEqual(run.returncode, 0)
            self.assertIn(b'SHA-256 mismatch', run.stderr)
            self.assertEqual(output.read_bytes(), b'keep-me')

    def test_packaging_manifests_and_script_include_phase2_payloads(self):
        repo = Path(__file__).resolve().parents[1]
        addin = ET.parse(repo / 'packaging' / 'AddIn.wxs').getroot()
        bundle = ET.parse(repo / 'packaging' / 'Bundle.wxs').getroot()
        script = (repo / 'packaging' / 'Build-Setup.ps1').read_text(encoding='utf-8')

        sources = {elem.attrib.get('Source') for elem in addin.iter() if 'Source' in elem.attrib}
        expected = {
            'VietSpell.Probe.vsto',
            'VietSpell.Probe.dll.manifest',
            'VietSpell.Probe.dll',
            'Microsoft.Office.Tools.Common.v4.0.Utilities.dll',
            'lexicon-vi.bin',
            'ngram-vi.bin',
            'LICENSE',
            'DATA-LICENSES.md',
            'NOTICE',
        }
        self.assertTrue(expected.issubset(sources), f'Missing sources in AddIn.wxs: {expected - sources}')
        bundle_xml = ET.tostring(bundle, encoding='unicode')
        self.assertIn('VietSpell-Phase2.msi', bundle_xml)
        self.assertIn('NativeMachine = 34404', bundle_xml)
        self.assertIn("'-oba'", script)
        for name in expected:
            self.assertIn(name, script)

        # Verify single canonical Word Add-in key and MajorUpgrade in AddIn.wxs, and Release skip-registration in csproj.
        addin_text = (repo / 'packaging' / 'AddIn.wxs').read_text(encoding='utf-8')
        self.assertIn('Software\\Microsoft\\Office\\Word\\Addins\\VietSpell.Word', addin_text)
        self.assertIn('<MajorUpgrade ', addin_text)

        csproj_root = ET.parse(repo / 'VietSpell.Probe.csproj').getroot()
        csproj_text = (repo / 'VietSpell.Probe.csproj').read_text(encoding='utf-8')
        self.assertIsNotNone(csproj_root)
        self.assertIn("Name=\"RegisterOfficeAddin\"", csproj_text)
        self.assertIn("'$(Configuration)' == 'Release'", csproj_text)
        self.assertIn("'$(RegisterAddIn)' == 'true'", csproj_text)
