"""Compare two standalone World Grass runs using matched view/backend/repeat.

GPU median minus the no-grass baseline is an estimate; differences are not GPU
pass timestamps. Missing/unpaired measurements are deliberately not compared.
Standard library only. Verify environment.txt from both runs before comparison.
"""
import csv
import sys
from summarize_benchmark import summarize


def compare(before, after):
    a = {tuple(r[:4]): r for r in summarize(before) if r[2] != 'Baseline'}
    b = {tuple(r[:4]): r for r in summarize(after) if r[2] != 'Baseline'}
    for key in sorted(a.keys() | b.keys()):
        old, new = a.get(key), b.get(key)
        old_delta = old[8] if old else None
        new_delta = new[8] if new else None
        delta = new_delta - old_delta if old_delta is not None and new_delta is not None else None
        pct = 100 * delta / old_delta if delta is not None and old_delta > 0 and new_delta >= 0 else None
        yield (*key, old[5] if old else 0, new[5] if new else 0,
               old[6] if old else None, new[6] if new else None,
               old_delta, new_delta, delta, pct)


if __name__ == '__main__':
    if len(sys.argv) != 3:
        raise SystemExit('Usage: python compare_benchmark.py before/frames.csv after/frames.csv')
    with open(sys.argv[1], newline='', encoding='utf-8-sig') as a, open(sys.argv[2], newline='', encoding='utf-8-sig') as b:
        out = csv.writer(sys.stdout)
        out.writerow(['view_id','view','backend','repeat','before_valid_gpu','after_valid_gpu',
                      'before_gpu_p50_ms','after_gpu_p50_ms','before_grass_estimate_ms',
                      'after_grass_estimate_ms','change_grass_estimate_ms','change_grass_estimate_percent'])
        out.writerows(compare(csv.DictReader(a), csv.DictReader(b)))
