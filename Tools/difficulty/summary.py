# -*- coding: utf-8 -*-
# 9차 7단계 실행 요약: python -I Tools/difficulty/summary.py <tag> [<tag> ...]
# TestResults\<tag>_play_results.xml (시험별 결과 · 시간 · 실패 메시지) 와 <tag>_play.log 의 [P7DIFFICULTY] 줄을 표로 묶는다.
import sys, re, os, xml.etree.ElementTree as ET
sys.stdout.reconfigure(encoding='utf-8')
ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'TestResults'))

def kv(line):
    d = {}
    for m in re.finditer(r'(\w+)=([^\s;]+)', line):
        d[m.group(1)] = m.group(2)
    return d

def short(name):
    m = re.search(r'\.(\w+)\(([^)]*)\)$', name)
    return (m.group(1)[:28], m.group(2)) if m else (name[-40:], '')

for tag in sys.argv[1:]:
    print('=' * 100); print(tag)
    xp = os.path.join(ROOT, tag + '_play_results.xml')
    if os.path.exists(xp):
        root = ET.parse(xp).getroot()
        for tc in root.iter('test-case'):
            n, a = short(tc.get('fullname'))
            msg = ''
            f = tc.find('failure/message')
            if f is not None and f.text:
                msg = ' | '.join([x.strip() for x in f.text.strip().split('\n')[:3]])
            print('%-6s %6.1fs  %-30s %-4s %s' % (tc.get('result')[:6], float(tc.get('duration')), n, a, msg[:260]))
    else:
        print('(no xml)')
    lp = os.path.join(ROOT, tag + '_play.log')
    if os.path.exists(lp):
        rows = []
        with open(lp, encoding='utf-8', errors='replace') as fh:
            for line in fh:
                if '[P7DIFFICULTY]' in line:
                    d = kv(line)
                    rows.append(d)
        seen = set(); out = []
        for d in rows:
            key = (d.get('method'), d.get('seed'), d.get('endedAt'))
            if key in seen: continue
            seen.add(key); out.append(d)
        for d in out:
            print('  ' + ' '.join('%s=%s' % (k, v) for k, v in d.items()))
