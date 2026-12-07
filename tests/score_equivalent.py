"""Supplement the existing exact-span benchmark without editing labels.

A missed gold span and an unmatched prediction may pair only if one span
contains the other and applying a proposed correction to the same original
UTF-16 region produces equal NFC text after normalizing horizontal spaces.
Existing exact hits and stored labels are unchanged.
"""

import argparse
from collections import defaultdict
import json
import re
from pathlib import Path
from unicodedata import normalize


def equivalent(text, prediction, gold):
    if not prediction['suggestion']:
        return False
    ps, pe = prediction['start'], prediction['end']
    gs, ge = gold['start'], gold['end']
    if not (ps <= gs < ge <= pe or gs <= ps < pe <= ge):
        return False
    left, right = min(ps, gs), max(pe, ge)

    def corrected(start, end, replacement):
        prefix = text[left * 2:start * 2].decode('utf-16-le')
        suffix = text[end * 2:right * 2].decode('utf-16-le')
        return re.sub(r'[ \u00a0]+', ' ', normalize('NFC', prefix + replacement + suffix))

    proposed = corrected(ps, pe, prediction['suggestion'])
    return any(proposed == corrected(gs, ge, value) for value in gold['expected'])


def summarize(report):
    groups = defaultdict(lambda: [0, 0, 0, 0])
    for case in report['cases']:
        matched = set()
        text = case['text'].encode('utf-16-le')
        for prediction in case['falsePositives']:
            candidates = [i for i, gold in enumerate(case['falseNegatives'])
                          if i not in matched and equivalent(text, prediction, gold)]
            if len(candidates) == 1:
                matched.add(candidates[0])
        extra = len(matched)
        for label in (case['group'], 'overall') if case['inMainBenchmark'] else (case['group'],):
            row = groups[label]
            row[0] += case['tp'] + extra
            row[1] += case['fn'] - extra
            row[2] += case['fp'] - extra
            row[3] += extra
    return {group: dict(tp=tp, fn=fn, fp=fp, additionalEquivalent=extra,
                        precision=round(tp / (tp + fp), 4) if tp + fp else None,
                        recall=round(tp / (tp + fn), 4) if tp + fn else None)
            for group, (tp, fn, fp, extra) in groups.items()}


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('report', nargs='+', type=Path)
    args = parser.parse_args()
    for path in args.report:
        result = json.loads(path.read_text(encoding='utf-8'))
        print(json.dumps({'report': path.name, 'dataset': result['datasetVersion'],
                          'exact': result['mainBenchmark'], 'correctionEquivalent': summarize(result)},
                         ensure_ascii=False))
