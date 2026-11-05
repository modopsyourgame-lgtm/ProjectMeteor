# -*- coding: utf-8 -*-
# 9차 7단계 최종 표 생성: python -I Tools/difficulty/tables.py <태그> [<태그> ...]   (태그마다 TestResults\<태그>_play.log 의 [P7DIFFICULTY] 줄을 읽는다)
# 5시드 x 3방식 표(마크다운)를 만든다. 같은 (방식, 시드)가 여러 번 있으면 마지막 줄을 쓴다.
import sys, re, os
sys.stdout.reconfigure(encoding='utf-8')
ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'TestResults'))

def kv(line):
    d = {}
    for m in re.finditer(r'(\w+)=([^\s;]+)', line):
        d[m.group(1)] = m.group(2)
    return d

rows = {}
for tag in sys.argv[1:]:
    p = os.path.join(ROOT, tag + '_play.log')
    if not os.path.exists(p):
        print('missing', p); continue
    early = {}
    for line in open(p, encoding='utf-8', errors='replace'):
        if '[P7DIFFICULTY] method=' in line:
            d = kv(line)
            if d.get('method') in ('NoDefense', 'OneTurret', 'DefaultDefense') and 'seed' in d:
                rows[(d['method'], int(d['seed']))] = d
        elif '[P5S8FLOW] -1,' in line:
            # 기본 방어가 1800초 전에 본부 파괴로 끝나면 시험이 중간에 멈춰 [P7DIFFICULTY] 줄이 없다 - 흐름 기록의 마지막 줄(-1,<시각>,GameOver)에서 읽는다.
            m = re.search(r'\[P5S8FLOW\] -1,([\d.]+),GameOver,.*?,p6s6_basic_defense(?:_seed(\d+))?,(\w+),(?:True|False),([\d.]+|NaN)', line)
            if m:
                early[int(m.group(2) or 0)] = {'method': 'DefaultDefense', 'seed': m.group(2) or '0', 'endedAt': m.group(1), 'state': 'GameOver',
                                               'reason': m.group(3), 'hqHp': '0', 'firstNativeHq50': m.group(4)}
    for seed_, d_ in early.items():
        rows.setdefault(('DefaultDefense', seed_), d_)

def f(d, k, nd=0):
    try:
        return ('%.' + str(nd) + 'f') % float(d[k])
    except Exception:
        return '-'

def sec(x):
    try:
        return '%d분 %02d초' % (int(float(x)) // 60, int(float(x)) % 60)
    except Exception:
        return '-'

print('| 방식 | 시드 | 끝난 시각 | 본부 HP | 첫 도착 | 부서진 건물 (적이) | 사망 | 처치 | 하차 병력 | 판정 |')
print('|---|---:|---:|---:|---:|---:|---:|---:|---:|---|')
names = {'NoDefense': '무방어', 'OneTurret': '포탑 1기', 'DefaultDefense': '기본 방어'}
for method in ('NoDefense', 'OneTurret', 'DefaultDefense'):
    for seed in range(5):
        d = rows.get((method, seed))
        if not d:
            print('| %s | %d | (없음) |  |  |  |  |  |  |  |' % (names[method], seed)); continue
        end = float(d['endedAt']); hq = float(d.get('hqHp', 'nan')) if 'hqHp' in d else float('nan')
        first = float(d.get('firstNativeHq50', 'nan'))
        ok = True
        if method == 'NoDefense': ok = d.get('state') == 'GameOver' and d.get('reason') == 'HeadquartersDestroyed' and 600 <= end <= 900
        if method == 'OneTurret': ok = d.get('state') == 'GameOver' and d.get('reason') == 'HeadquartersDestroyed' and 1200 <= end <= 1680
        if method == 'DefaultDefense': ok = d.get('state') == 'Playing' and 400 <= hq <= 800 and int(d.get('enemyKilledBuildings', '0')) >= 1
        ok = ok and 180 <= first <= 300
        hqtxt = '파괴' if method != 'DefaultDefense' else f(d, 'hqHp', 1)
        if method == 'NoDefense': hqtxt = '파괴'
        print('| %s | %d | %s (%ss) | %s | %ss | %s (%s) | %s | %s | %s | %s |' % (
            names[method], seed, sec(end), f(d, 'endedAt', 1), hqtxt, f(d, 'firstNativeHq50', 1),
            d.get('buildingsDestroyed', '-'), d.get('enemyKilledBuildings', '-'), d.get('deaths', '-'), d.get('kills', '-'), d.get('troops', '-'), '통과' if ok else '**실패**'))
