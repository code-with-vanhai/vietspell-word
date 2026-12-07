#!/usr/bin/env python3
"""Write macro-free synthetic DOCX fixtures using only the Python standard library."""

import argparse
from pathlib import Path
import unicodedata
from xml.etree import ElementTree as ET
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

W = 'http://schemas.openxmlformats.org/wordprocessingml/2006/main'
CT = 'http://schemas.openxmlformats.org/package/2006/content-types'
REL = 'http://schemas.openxmlformats.org/package/2006/relationships'
DOC_REL = 'http://schemas.openxmlformats.org/officeDocument/2006/relationships/'
ET.register_namespace('w', W)


def w(parent, tag, **attributes):
    return ET.SubElement(parent, f'{{{W}}}{tag}', {f'{{{W}}}{key}': value for key, value in attributes.items()})


def run(paragraph, text, *, highlight=False, hidden=False):
    r = w(paragraph, 'r')
    if highlight or hidden:
        properties = w(r, 'rPr')
        if highlight:
            w(properties, 'highlight', val='yellow')
        if hidden:
            w(properties, 'vanish')
    t = w(r, 't')
    t.set('{http://www.w3.org/XML/1998/namespace}space', 'preserve')
    t.text = text


def table(body):
    t = w(body, 'tbl')
    properties = w(t, 'tblPr')
    w(properties, 'tblW', w='9000', type='dxa')
    grid = w(t, 'tblGrid')
    for _ in range(2):
        w(grid, 'gridCol', w='4500')
    return t


def cell(row, *, merged=False):
    c = w(row, 'tc')
    properties = w(c, 'tcPr')
    w(properties, 'tcW', w='9000' if merged else '4500', type='dxa')
    if merged:
        w(properties, 'gridSpan', val='2')
    return w(c, 'p')


def content(pages, case):
    document = ET.Element(f'{{{W}}}document')
    body = w(document, 'body')
    settings = ET.Element(f'{{{W}}}settings')
    variables = w(settings, 'docVars')
    w(variables, 'docVar', name='VietSpellFixture', val='synthetic-v1')
    seeds = {}

    def begin(p, name, text):
        identifier = str(len(seeds) + 1)
        seeds[name] = text
        w(p, 'bookmarkStart', id=identifier, name=name)
        return identifier

    def marked(p, name, text, *, highlight=False):
        identifier = begin(p, name, text)
        run(p, text, highlight=highlight)
        w(p, 'bookmarkEnd', id=identifier)

    for page in range(1, pages + 1):
        title = w(body, 'p')
        if page != 1:
            w(w(title, 'pPr'), 'pageBreakBefore')
        run(title, f'VIETSPELL — DỮ LIỆU GIẢ LẬP | MỤC {page:03d}')
        p = w(body, 'p')
        if page == 1:
            run(p, 'Thân văn bản: ')
            if case == 'overlap':
                one = begin(p, 'VsIssue_OverlapA', 'quy trìn mẫu')
                two = begin(p, 'VsIssue_OverlapB', 'quy trìn')
                run(p, 'quy trìn')
                w(p, 'bookmarkEnd', id=two)
                run(p, ' mẫu')
                w(p, 'bookmarkEnd', id=one)
                run(p, '. ')
            marked(p, 'VsIssue_90', 'quy trìn')
            run(p, ' — đối chứng không gắn dấu: quy trìn.')
        elif page == pages:
            run(p, 'Lần lặp cuối: ')
            marked(p, 'VsIssue_20', 'quy trìn')
            run(p, '.')
        else:
            run(p, 'Nội dung minh họa. Không có dữ liệu thật.')

        for line in range(1, 10):
            run(w(body, 'p'), f'Dòng {line:02d}. Tài liệu tổng hợp dùng để thử điều hướng và cuộn trang.')
        t = table(body)
        row = w(t, 'tr')
        run(cell(row), 'Mã giả lập')
        run(cell(row), 'Nội dung bảng')
        row = w(t, 'tr')
        run(cell(row), f'MỤC-{page:03d}')
        p = cell(row)
        if page == 2:
            run(p, 'Cụm lặp trong ô: ')
            marked(p, 'VsIssue_10', 'quy trìn')
            run(p, ' (không chọn dấu cuối ô).')
            merged = cell(w(t, 'tr'), merged=True)
            run(merged, 'Unicode NFD có tô vàng sẵn: ')
            marked(merged, 'VsIssue_80', unicodedata.normalize('NFD', 'xử líi'), highlight=True)
            run(merged, '.')
        elif page == pages:
            run(p, 'Vùng tận cùng ô: ')
            marked(p, 'VsIssue_05', 'đièu kiên')
        else:
            run(p, 'Ô đối chứng.')

    section = w(body, 'sectPr')
    w(section, 'pgSz', w='11906', h='16838')
    w(section, 'pgMar', top='1440', right='1440', bottom='1440', left='1440', header='720', footer='720', gutter='0')
    if case != 'empty':
        # Intentionally not in document order; Word positions, not names or metadata order, drive the pane.
        for name in sorted(seeds):
            w(variables, 'docVar', name=name, val=seeds[name])
    return document, settings

def spelling_content(pages):
    document = ET.Element(f'{{{W}}}document')
    body = w(document, 'body')
    settings = ET.Element(f'{{{W}}}settings')
    for page in range(1, pages + 1):
        title = w(body, 'p')
        if page > 1:
            w(w(title, 'pPr'), 'pageBreakBefore')
        run(title, f'VIETSPELL — DOCX GIẢ LẬP KHÔNG GẮN MỐC | MỤC {page:03d}')
        if page == 1:
            run(w(body, 'p'), 'Bổ xung phụ lục rồi bổ xung danh mục.')
            run(w(body, 'p'), '🙂 tiến độ chậmm; văn bản đã sửa đúng: bổ sung. Nguyễn Minh An dùng Microsoft Word.')
            run(w(body, 'p'), unicodedata.normalize('NFD', 'Máy chạy chậmm.'))
            p = w(body, 'p')
            run(p, 'Đoạn field: ')
            w(w(p, 'r'), 'fldChar', fldCharType='begin')
            instr = w(w(p, 'r'), 'instrText')
            instr.set('{http://www.w3.org/XML/1998/namespace}space', 'preserve')
            instr.text = ' QUOTE \"dử liệu\" '
            w(w(p, 'r'), 'fldChar', fldCharType='separate')
            run(p, 'thốg kê')
            w(w(p, 'r'), 'fldChar', fldCharType='end')
            p = w(body, 'p')
            run(p, 'Đoạn có chữ ẩn: ')
            run(p, 'sữ dụng', hidden=True)
            p = w(body, 'p')
            run(p, 'Đoạn có sửa đổi được ghi nhận: ')
            run(w(p, 'ins', id='1', author='Synthetic author'), 'chính tã')
        for line in range(1, 9):
            run(w(body, 'p'), f'Dòng {line:02d}. Đây là văn bản tổng hợp dùng để kiểm tra.')
        t = table(body)
        row = w(t, 'tr')
        run(cell(row), 'Mã giả lập')
        run(cell(row), 'Nội dung bảng')
        row = w(t, 'tr')
        run(cell(row), f'MỤC-{page:03d}')
        run(cell(row), 'Ghi chú bổ xung' if page == pages else 'Ô đối chứng.')
    section = w(body, 'sectPr')
    w(section, 'pgSz', w='11906', h='16838')
    w(section, 'pgMar', top='1440', right='1440', bottom='1440', left='1440', header='720', footer='720', gutter='0')
    return document, settings



def write_fixture(path, pages, case='normal'):
    if not 3 <= pages <= 100:
        raise ValueError('pages must be between 3 and 100')
    if case not in ('normal', 'overlap', 'empty', 'spelling'):
        raise ValueError('unknown fixture case')
    document, settings = spelling_content(pages) if case == 'spelling' else content(pages, case)
    types = ET.Element('Types', xmlns=CT)
    ET.SubElement(types, 'Default', Extension='rels', ContentType='application/vnd.openxmlformats-package.relationships+xml')
    ET.SubElement(types, 'Default', Extension='xml', ContentType='application/xml')
    ET.SubElement(types, 'Override', PartName='/word/document.xml',
                  ContentType='application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml')
    ET.SubElement(types, 'Override', PartName='/word/settings.xml',
                  ContentType='application/vnd.openxmlformats-officedocument.wordprocessingml.settings+xml')
    root_rels = ET.Element('Relationships', xmlns=REL)
    ET.SubElement(root_rels, 'Relationship', Id='rId1', Type=DOC_REL + 'officeDocument', Target='word/document.xml')
    doc_rels = ET.Element('Relationships', xmlns=REL)
    ET.SubElement(doc_rels, 'Relationship', Id='rId1', Type=DOC_REL + 'settings', Target='settings.xml')
    path.parent.mkdir(parents=True, exist_ok=True)
    with ZipFile(path, 'w') as package:
        for name, element in (
            ('[Content_Types].xml', types), ('_rels/.rels', root_rels),
            ('word/document.xml', document), ('word/_rels/document.xml.rels', doc_rels),
            ('word/settings.xml', settings),
        ):
            package.writestr(ZipInfo(name), ET.tostring(element, encoding='utf-8', xml_declaration=True), ZIP_DEFLATED)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output', type=Path)
    parser.add_argument('--pages', type=int, default=3)
    parser.add_argument('--case', choices=('normal', 'overlap', 'empty', 'spelling'), default='normal')
    args = parser.parse_args()
    if not 3 <= args.pages <= 100:
        parser.error('--pages must be between 3 and 100')
    if args.output.suffix.lower() != '.docx':
        parser.error('output must end with .docx')
    write_fixture(args.output, args.pages, args.case)
    print(args.output)


if __name__ == '__main__':
    main()
