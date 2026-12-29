"""Summarize standalone benchmark CSV, using matched view/repeat baselines.
Standard library only. Missing GPU measurements are not zero.
"""
import csv, math, statistics, sys
from collections import defaultdict

def percentile(values, p):
    values=sorted(values)
    if not values:return None
    i=(len(values)-1)*p;lo=int(i);hi=min(lo+1,len(values)-1)
    return values[lo]+(values[hi]-values[lo])*(i-lo)

def summarize(rows):
    groups=defaultdict(list);seen=set()
    for row in rows:
        key=(row['view_id'],row['view'],row['backend'],int(row['repeat']))
        timestamp=row['timestamp']
        if (key,timestamp) in seen:continue
        seen.add((key,timestamp))
        try:value=float(row['gpu_ms'])
        except (ValueError,TypeError):value=None
        groups[key].append(value if value is not None and math.isfinite(value) and value>0 else None)
    output=[]
    for (view_id,view,backend,repeat),samples in sorted(groups.items()):
        values=[v for v in samples if v is not None]
        baseline=[v for v in groups.get((view_id,view,'Baseline',repeat),[]) if v is not None]
        median=statistics.median(values) if values else None
        delta=median-statistics.median(baseline) if median is not None and baseline else None
        output.append((view_id,view,backend,repeat,len(samples),len(values),median,percentile(values,.95),delta))
    return output

if __name__=='__main__':
    if len(sys.argv)!=2:raise SystemExit('Usage: python summarize_benchmark.py frames.csv')
    with open(sys.argv[1],newline='',encoding='utf-8-sig') as f:rows=summarize(csv.DictReader(f))
    out=csv.writer(sys.stdout);out.writerow(['view_id','view','backend','repeat','records','valid_gpu_records','gpu_p50_ms','gpu_p95_ms','paired_baseline_delta_ms']);out.writerows(rows)
