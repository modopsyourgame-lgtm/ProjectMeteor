# -*- coding: utf-8 -*-
# 9차 7단계 분석: python -I Tools/difficulty/events.py <UTC 시작 문자열 예 20261105T123700> [prefix]
# TestResults\phase6measure\baseline_<UTC> 중 시작 시각 이후 폴더마다 시드 · 방식 · building_killed / death / 건물 수 이벤트를 요약한다.
import sys, os, re, csv, glob
sys.stdout.reconfigure(encoding='utf-8')
ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'TestResults', 'phase6measure'))
since = sys.argv[1] if len(sys.argv) > 1 else '00000000T000000'
folders = sorted(d for d in os.listdir(ROOT) if d.startswith('baseline_') and d[len('baseline_'):] >= since)
for d in folders:
    path = os.path.join(ROOT, d)
    ev = glob.glob(os.path.join(path, '*_events.csv'))
    name = None
    for f in ev:
        b = os.path.basename(f)
        if b.startswith('p6s5_'):
            continue
        name = b.replace('_events.csv', '')
    if not name:
        continue
    kills = []; spawns = []
    f = os.path.join(path, name + '_events.csv')
    with open(f, encoding='utf-8', errors='replace', newline='') as fh:
        for row in csv.reader(fh):
            if len(row) < 3: continue
            if row[1] == 'building_killed':
                kills.append((float(row[0]), row[3] if len(row) > 3 else ''))
    # 건물 수 변화는 summary.csv 에서 읽지 않고 flow csv 가 따로 있으니 여기서는 파괴 이벤트만 정리한다
    print('%s  %s  building_killed=%d' % (d[len('baseline_'):], name, len(kills)))
    for t, detail in kills[:12]:
        print('     t=%8.1f  %s' % (t, detail))
