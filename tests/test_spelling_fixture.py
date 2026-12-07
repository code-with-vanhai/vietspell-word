import tempfile
import unittest
import unicodedata
from pathlib import Path
from xml.etree import ElementTree as ET
from zipfile import ZipFile

from tools.make_fixture import write_fixture

W = '{http://schemas.openxmlformats.org/wordprocessingml/2006/main}'


class SpellingFixtureTest(unittest.TestCase):
    def test_ordinary_docx_has_raw_errors_and_negative_controls(self):
        for pages in (3, 20, 100):
            with self.subTest(pages=pages), tempfile.TemporaryDirectory() as temp:
                path = Path(temp) / 'ordinary.docx'
                write_fixture(path, pages, 'spelling')
                with ZipFile(path) as package:
                    self.assertIsNone(package.testzip())
                    doc = ET.fromstring(package.read('word/document.xml'))
                    settings = ET.fromstring(package.read('word/settings.xml'))
                self.assertIsNone(doc.find('.//' + W + 'bookmarkStart'))
                self.assertIsNone(settings.find('.//' + W + 'docVars'))
                self.assertEqual(len(list(doc.iter(W + 'tbl'))), pages)
                self.assertEqual(len(list(doc.iter(W + 'pageBreakBefore'))), pages - 1)
                text = '\n'.join(node.text for node in doc.iter(W + 't'))
                self.assertEqual(text.lower().count('bổ xung'), 3)
                self.assertIn('🙂 tiến độ chậmm', text)
                self.assertIn(unicodedata.normalize('NFD', 'chậmm'), text)
                self.assertIn('bổ sung. Nguyễn Minh An dùng Microsoft Word', text)
                last_cell = list(doc.iter(W + 'tc'))[-1]
                self.assertEqual(last_cell.find('.//' + W + 't').text, 'Ghi chú bổ xung')
                instructions, = list(doc.iter(W + 'instrText'))
                self.assertIn('dử liệu', instructions.text)
                field_paragraph, = [p for p in doc.iter(W + 'p') if p.find('.//' + W + 'instrText') is not None]
                self.assertIn('thốg kê', [t.text for t in field_paragraph.iter(W + 't')])
                self.assertEqual([val.get(W + 'fldCharType') for val in field_paragraph.iter(W + 'fldChar')],
                                 ['begin', 'separate', 'end'])
                hidden, = [r for r in doc.iter(W + 'r') if r.find('.//' + W + 'vanish') is not None]
                self.assertEqual(hidden.find(W + 't').text, 'sữ dụng')
                revision, = list(doc.iter(W + 'ins'))
                self.assertEqual(revision.find('.//' + W + 't').text, 'chính tã')
