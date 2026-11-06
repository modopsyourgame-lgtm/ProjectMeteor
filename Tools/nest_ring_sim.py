"""Dev tool (7th phase, stage 3): Monte-Carlo model of EnemyDirector.PlaceRings on an abstract sphere with the HQ at the pole.
Use it to check a ring table (NestConfig.rings) BEFORE a long difficulty run: placement success, first arrival and cohort spacing per seed.
A faithful port of WorldHash plus the ring placement rule (phase / slot / attempt hashes, bearing-only widening on retries, minSpacing between nests).
The only thing left out is the obstacle test (Free: forest trees under the 3 m footprint); a rejected candidate is modelled as an extra random retry with probability P_BLOCK.
Arrival model measured in the 6th phase: first HQ50 entry = spawn time + (HQ distance - 50) / groundSpeed (291.656 s measured vs 292.25 predicted for the 1215 m nest).
Usage: python ring_sim.py [--seeds N] [--rings "1000x3,1080x3,..."] [--jitter 40] [--bearing 8] [--spacing 500] [--attempts 32] [--pblock 0.10]"""
import argparse, math, random, statistics, sys

M = (1 << 64) - 1
R = 6000.0
V = 4.0


def mix(v):
    v &= M
    v = ((v ^ (v >> 30)) * 0xbf58476d1ce4e5b9) & M
    v = ((v ^ (v >> 27)) * 0x94d049bb133111eb) & M
    return (v ^ (v >> 31)) & M


def u32(x):
    return x & 0xffffffff


def hsh(seed, a, b=0, c=0, d=0, e=0, f=0):
    v = mix((u32(seed) + 0x9e3779b97f4a7c15) & M)
    for x in (a, b, c, d, e, f):
        v = mix((v ^ u32(x)) & M)
    return v


def to01(v):
    return (v >> 40) / 16777216.0


def point(distance, bearing_deg):
    phi = distance / R
    th = math.radians(bearing_deg)
    return (math.sin(phi) * math.cos(th), math.sin(phi) * math.sin(th), math.cos(phi))


def arc(p, q):
    d = max(-1.0, min(1.0, p[0] * q[0] + p[1] * q[1] + p[2] * q[2]))
    return R * math.acos(d)


def place(seed, rings, jitter, bearing_jitter, spacing, attempts, pblock, rng):
    placed = []   # (distance, point)
    skipped = 0
    retries = 0
    for ring, (dist, count) in enumerate(rings):
        phase = to01(hsh(seed, ring, -1)) * 360.0
        for slot in range(count):
            ok = False
            for attempt in range(attempts):
                widen = 1.0 + min(attempt, 8) * 0.5
                bn = to01(hsh(seed, ring * 4096 + slot, attempt, 1)) * 2 - 1
                dn = to01(hsh(seed, ring * 4096 + slot, attempt, 2)) * 2 - 1
                bearing = phase + 360.0 * slot / count + bn * bearing_jitter * widen
                meters = max(1.0, dist + dn * jitter)
                p = point(meters, bearing)
                if any(arc(p, q) < spacing for _, q in placed) or rng.random() < pblock:
                    retries += 1
                    continue
                placed.append((meters, p)); ok = True
                break
            if not ok:
                skipped += 1
    return placed, skipped, retries


def cohorts(distances, caps=(2, 6, 12, 20), group=2, first=1.0, interval=150.0):   # 11차 2단계: 새 기본 주기 (8차 180)
    """first-engagement estimate per cohort for the undefended case: cohort k spawns the next (caps[k]/group - alive groups) nearest nests at first + interval*k"""
    d = sorted(distances)
    out = []
    used = 0
    for k, cap in enumerate(caps):
        groups = cap // group - used
        if groups <= 0:
            out.append(None); continue
        members = d[used:used + groups]
        if not members:
            out.append(None); continue
        spawn = first + interval * k
        out.append(spawn + (members[0] - 50.0) / V)
        used += groups
    return out


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--seeds", type=int, default=5)
    ap.add_argument("--base", type=int, default=20261031)
    ap.add_argument("--rings", default="1050x7,1650x8,2400x10,3400x8,4600x7")
    ap.add_argument("--jitter", type=float, default=40.0)
    ap.add_argument("--bearing", type=float, default=8.0)
    ap.add_argument("--spacing", type=float, default=500.0)
    ap.add_argument("--attempts", type=int, default=32)
    ap.add_argument("--pblock", type=float, default=0.10)
    ap.add_argument("--verbose", action="store_true")
    a = ap.parse_args()
    rings = [(float(x.split("x")[0]), int(x.split("x")[1])) for x in a.rings.split(",")]
    total = sum(c for _, c in rings)
    rng = random.Random(7)
    rows = []
    for offset in range(a.seeds):
        placed, skipped, retries = place(a.base + offset, rings, a.jitter, a.bearing, a.spacing, a.attempts, a.pblock, rng)
        dists = [d for d, _ in placed]
        e = cohorts(dists)
        spacings = [e[i + 1] - e[i] for i in range(3) if e[i] is not None and e[i + 1] is not None]
        rows.append((offset, len(placed), skipped, retries, e, spacings, sorted(dists)[:10]))
        if a.verbose or a.seeds <= 8:
            print("seed+%d placed=%d/%d skipped=%d retries=%d E0..E3=%s spacings=%s nearest10=%s" % (
                offset, len(placed), total, skipped, retries, [round(x, 1) if x else None for x in e],
                [round(s, 1) for s in spacings], [round(x) for x in sorted(dists)[:10]]))
    ok0 = sum(1 for r in rows if r[4][0] and 180 <= r[4][0] <= 300)
    okS = sum(1 for r in rows if len(r[5]) == 3 and all(120 <= s <= 240 for s in r[5]))
    allp = sum(1 for r in rows if r[2] == 0)
    e0 = [r[4][0] for r in rows if r[4][0]]
    smin = [min(r[5]) for r in rows if len(r[5]) == 3]
    smax = [max(r[5]) for r in rows if len(r[5]) == 3]
    print("seeds=%d fullPlacement=%d firstInWindow=%d spacingsInWindow=%d" % (len(rows), allp, ok0, okS))
    print("E0 min/avg/max = %.1f / %.1f / %.1f" % (min(e0), statistics.mean(e0), max(e0)))
    print("spacing min over cohorts min/avg = %.1f / %.1f ; spacing max over cohorts avg/max = %.1f / %.1f" % (min(smin), statistics.mean(smin), statistics.mean(smax), max(smax)))


if __name__ == "__main__":
    main()
