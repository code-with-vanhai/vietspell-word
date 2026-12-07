import tempfile
import unittest
import unicodedata
from pathlib import Path
from xml.etree import ElementTree as ET
from zipfile import ZipFile

from tools.make_fixture import write_fixture

W = '{http://schemas.openxmlformats.org/wordprocessingml/2006/main}'
REL = '{http://schemas.openxmlformats.org/package/2006/relationships}'


class FixtureTest(unittest.TestCase):
    def fixture(self, pages=3, case='normal'):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / 'fixture.docx'
            write_fixture(path, pages, case)
            with ZipFile(path) as package:
                self.assertIsNone(package.testzip())
                self.assertEqual(len(package.namelist()), 5)
                for name, target in (('_rels/.rels', 'word/document.xml'),
                                     ('word/_rels/document.xml.rels', 'settings.xml')):
                    relationships = ET.fromstring(package.read(name))
                    link, = relationships.findall(REL + 'Relationship')
                    self.assertEqual(link.get('Target'), target)
                    self.assertIsNone(link.get('TargetMode'))
                document = ET.fromstring(package.read('word/document.xml'))
                settings = ET.fromstring(package.read('word/settings.xml'))
        variables = {v.get(W + 'name'): v.get(W + 'val') for v in settings.iter(W + 'docVar')}
        self.assertEqual(variables.pop('VietSpellFixture'), 'synthetic-v1')
        return document, variables

    def spans(self, document):
        text = []
        opened = {}
        spans = {}
        names = []
        for node in document.iter():
            if node.tag == W + 'bookmarkStart':
                name = node.get(W + 'name')
                identifier = node.get(W + 'id')
                self.assertNotIn(identifier, opened)
                self.assertNotIn(name, names)
                opened[identifier] = (name, len(text))
                names.append(name)
            elif node.tag == W + 'bookmarkEnd':
                name, start = opened.pop(node.get(W + 'id'))
                spans[name] = ''.join(text[start:])
            elif node.tag == W + 't':
                text.append(node.text)
        self.assertFalse(opened)
        return names, spans, ''.join(text)

    def test_duplicate_errors_keep_distinct_anchors_and_unmarked_control(self):
        document, variables = self.fixture()
        names, spans, text = self.spans(document)
        self.assertEqual(names, ['VsIssue_90', 'VsIssue_10', 'VsIssue_80', 'VsIssue_20', 'VsIssue_05'])
        self.assertEqual(spans, variables)
        self.assertEqual(text.count('quy trìn'), 4)
        self.assertEqual([name for name in names if spans[name] == 'quy trìn'],
                         ['VsIssue_90', 'VsIssue_10', 'VsIssue_20'])

    def test_nfd_existing_highlight_and_exact_end_of_cell_span(self):
        document, variables = self.fixture()
        nfd = variables['VsIssue_80']
        self.assertEqual(unicodedata.normalize('NFC', nfd), 'xử líi')
        self.assertNotEqual(nfd, 'xử líi')
        merged, = [cell for cell in document.iter(W + 'tc') if cell.find('.//' + W + 'gridSpan') is not None]
        self.assertEqual(self.spans(merged)[1], {'VsIssue_80': nfd})
        self.assertEqual(merged.find('.//' + W + 'highlight').get(W + 'val'), 'yellow')
        end_cell = next(cell for cell in document.iter(W + 'tc') if 'VsIssue_05' in self.spans(cell)[1])
        self.assertEqual(self.spans(end_cell)[2], 'Vùng tận cùng ô: đièu kiên')
        self.assertEqual(end_cell[-1][-1].tag, W + 'bookmarkEnd')

    def test_overlap_and_empty_variants(self):
        document, variables = self.fixture(case='overlap')
        self.assertEqual(self.spans(document)[1], variables)
        ids = {node.get(W + 'name'): node.get(W + 'id') for node in document.iter(W + 'bookmarkStart')}
        boundaries = [(node.tag.removeprefix(W), node.get(W + 'id')) for node in document.iter()
                      if node.tag in (W + 'bookmarkStart', W + 'bookmarkEnd')]
        a, b = ids['VsIssue_OverlapA'], ids['VsIssue_OverlapB']
        self.assertEqual(boundaries[:4], [('bookmarkStart', a), ('bookmarkStart', b),
                                          ('bookmarkEnd', b), ('bookmarkEnd', a)])
        document, variables = self.fixture(case='empty')
        self.assertEqual(variables, {})
        self.assertIn('quy trìn', self.spans(document)[2])

    def test_20_and_100_page_breaks_with_table_per_section(self):
        for pages in (20, 100):
            with self.subTest(pages=pages):
                document, variables = self.fixture(pages=pages)
                self.assertEqual(len(list(document.iter(W + 'pageBreakBefore'))), pages - 1)
                self.assertEqual(len(list(document.iter(W + 'tbl'))), pages)
                self.assertEqual(self.spans(document)[1], variables)
                self.assertIn(f'MỤC {pages:03d}', self.spans(document)[2])


if __name__ == '__main__':
    unittest.main()
