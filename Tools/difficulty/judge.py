# -*- coding: utf-8 -*-
# 11차 난이도 판정: python -I Tools/difficulty/judge.py <태그> [<태그> ...]
# 태그마다 TestResults\<태그>_play.log 의 [P7DIFFICULTY] 줄(과 기본 방어가 일찍 끝난 판의 [P5S8FLOW] -1 줄)을 읽어 방어 경우마다 15판 모음을 만들고
# Assets/Scripts/Tests/Common/DifficultyTargets.cs 와 같은 기준으로 판정한다 (숫자를 바꾸면 두 곳을 같이 고친다).
#  - 무방어: 모든 판 본부 파괴 8~18분, 파괴 시각 중앙값 10~15분
#  - 포탑 1기: 모든 판 16~32분(30분 생존은 1800 으로 센다, 2판까지), 중앙값 20~28분
#  - 기본 방어: 모든 판 30분 생존 + 30분 동안의 최저 본부 체력 20~95%, 최저 체력 중앙값 40~80%, 적이 건물을 부순 판 9판 이상
import sys, re, os
sys.stdout.reconfigure(encoding='utf-8')
ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'TestResults'))
NO_MED, NO_GAME = (600, 900), (480, 1080)
ONE_MED, ONE_GAME, ONE_SURV = (1200, 1680), (960, 1920), 2
B_MED, B_GAME, B_KILLED = (.40, .80), (.20, .95), 9
SET = 15

def kv(line):
    return {m.group(1): m.group(2) for m in re.finditer(r'(\w+)=([^\s;|]+)', line)}

def median(v):
    s = sorted(v); n = len(s)
    return s[n // 2] if n % 2 else (s[n // 2 - 1] + s[n // 2]) / 2

rows, early = {}, {}
for tag in sys.argv[1:]:
    p = os.path.join(ROOT, tag + '_play.log')
    if not os.path.exists(p): print('missing', p); continue
    for line in open(p, encoding='utf-8', errors='replace'):
        if '[P7DIFFICULTY] method=' in line:
            d = kv(line)
            if 'seed' in d: rows[(d['method'], int(d['seed']))] = d
        elif '[P5S8FLOW] -1,' in line:
            m = re.search(r'\[P5S8FLOW\] -1,([\d.]+),GameOver,.*?,p6s6_basic_defense(?:_seed(\d+))?,', line)
            if m: early[int(m.group(2) or 0)] = {'method': 'DefaultDefense', 'endedAt': m.group(1), 'state': 'GameOver', 'minHqRatio': '0', 'enemyKilledBuildings': '0'}
for s, d in early.items(): rows.setdefault(('DefaultDefense', s), d)

def seeds_of(method): return sorted(s for (m, s) in rows if m == method)

def report(title, method):
    seeds = seeds_of(method)
    print('### %s (%d판)' % (title, len(seeds)))
    if not seeds: print('(없음)\n'); return True
    ok = True; why = []
    if len(seeds) != SET: ok = False; why.append('판 수 %d != %d' % (len(seeds), SET))
    if method == 'DefaultDefense':
        vals = []; killed = 0; surv_fail = 0
        print('| 시드 | 끝 | 최저 본부 체력 | 적이 부순 건물 | 사망 | 판 판정 |'); print('|---:|---|---:|---:|---:|---|')
        for s in seeds:
            d = rows[(method, s)]; r = float(d.get('minHqRatio', 'nan')); end = float(d['endedAt']); over = d['state'] == 'GameOver'
            g = (not over) and B_GAME[0] <= r <= B_GAME[1]
            if over: surv_fail += 1
            vals.append(r); killed += 1 if int(d.get('enemyKilledBuildings', '0')) >= 1 else 0
            print('| %d | %s | %.3f | %s | %s | %s |' % (s, ('본부 파괴 %d초' % end) if over else '30분 생존', r, d.get('enemyKilledBuildings', '-'), d.get('deaths', '-'), '통과' if g else '**실패**'))
            if not g: ok = False; why.append('시드 %d 판' % s)
        med = median(vals)
        if not (B_MED[0] <= med <= B_MED[1]): ok = False; why.append('중앙값 %.3f' % med)
        if killed < B_KILLED: ok = False; why.append('건물 파괴 판 %d < %d' % (killed, B_KILLED))
        print('\n최저 본부 체력: 최소 %.3f · **중앙값 %.3f** · 최대 %.3f; 적이 건물을 부순 판 %d/%d' % (min(vals), med, max(vals), killed, len(seeds)))
    else:
        lo, hi = NO_GAME if method == 'NoDefense' else ONE_GAME
        mlo, mhi = NO_MED if method == 'NoDefense' else ONE_MED
        print('| 시드 | 끝 | 시각(초) | 판 판정 |'); print('|---:|---|---:|---|')
        vals = []; surv = 0
        for s in seeds:
            d = rows[(method, s)]; end = float(d['endedAt']); over = d['state'] == 'GameOver'
            t = end if over else 1800.0
            if not over:
                surv += 1
                if method == 'NoDefense': ok = False; why.append('시드 %d 생존' % s)
            g = lo <= t <= hi and (over or method == 'OneTurret')
            vals.append(t)
            print('| %d | %s | %.0f | %s |' % (s, '본부 파괴' if over else '30분 생존', t, '통과' if g else '**실패**'))
            if not g: ok = False; why.append('시드 %d 판' % s)
        med = median(vals)
        if not (mlo <= med <= mhi): ok = False; why.append('중앙값 %.0f' % med)
        if method == 'OneTurret' and surv > ONE_SURV: ok = False; why.append('생존 %d > %d' % (surv, ONE_SURV))
        print('\n시각: 최소 %.0f · **중앙값 %.0f** · 최대 %.0f (목표 중앙값 %d~%d, 판마다 %d~%d)%s' % (min(vals), med, max(vals), mlo, mhi, lo, hi, ('; 30분 생존 %d판' % surv) if method == 'OneTurret' else ''))
    print('\n=> %s%s\n' % ('**통과**' if ok else '**실패**', '' if ok else ' (' + ', '.join(why[:8]) + ')'))
    return ok

a = report('방어 없음', 'NoDefense'); b = report('포탑 1기', 'OneTurret'); c = report('기본 방어', 'DefaultDefense')
print('전체: %s' % ('통과' if a and b and c else '실패'))
