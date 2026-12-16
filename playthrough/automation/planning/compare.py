#!/usr/bin/env python3
"""Offline, compact research queries and whole-route comparisons. Never logs in."""
import argparse,json,math
from pathlib import Path
ROOT=Path(__file__).resolve().parents[3]/'playthrough/guide'
def finite(v,name,positive=False):
 if isinstance(v,bool) or not isinstance(v,(int,float)) or not math.isfinite(v) or v<0 or (positive and v==0):raise ValueError(name+' must be a finite '+('positive' if positive else 'nonnegative')+' number')
 return v
def compare(s):
 xp=finite(s['remaining_xp'],'remaining_xp'); cash=finite(s['starting_eons'],'starting_eons');reserve=finite(s['reserve_eons'],'reserve_eons');base=finite(s['hunt_xp_per_min'],'hunt_xp_per_min',True);endpoint=s['common_endpoint'];rows=[]
 for c in s['candidates']:
  if c.get('eligible') is not True or c.get('runner_validated') is not True:
   rows.append({'id':c['id'],'status':'not executable','reason':'eligibility or runner not validated'});continue
  if c.get('endpoint')!=endpoint:
   rows.append({'id':c['id'],'status':'not comparable','reason':'normalize onward travel to common endpoint'});continue
  if not all(k in c for k in ['minutes_low','minutes_high','xp','net_eons']):
   rows.append({'id':c['id'],'status':'unmeasured','reason':'missing time/reward inputs'});continue
  lo=finite(c['minutes_low'],'minutes_low');hi=finite(c['minutes_high'],'minutes_high')
  if hi<lo:raise ValueError('minutes_high below minutes_low')
  gain=finite(c['xp'],'xp');rate=finite(c.get('subsequent_xp_per_min',base),'subsequent_xp_per_min',True)
  net=c['net_eons']
  if isinstance(net,bool) or not isinstance(net,(int,float)) or not math.isfinite(net):raise ValueError('net_eons must be finite')
  deficit=max(0,reserve-cash-net);fund=0
  if deficit:
   if not s.get('net_funding_eons_per_min'):
    rows.append({'id':c['id'],'status':'unmeasured','reason':'funding deficit without a funding rate'});continue
   fund=deficit/finite(s['net_funding_eons_per_min'],'net_funding_eons_per_min',True)
  # Any funding XP must already be explicitly accounted for; conservative otherwise.
  tail=max(0,xp-gain)/rate
  rows.append({'id':c['id'],'status':'ranked','minutes_low':round(lo+fund+tail,3),'minutes_high':round(hi+fund+tail,3),'funding_minutes':round(fund,3),'agent_interventions':c.get('agent_interventions'),'note':'whole supplied bundle; no partial completion interpolation'})
 ranked=sorted([r for r in rows if r['status']=='ranked'],key=lambda r:(r['minutes_high'],r['minutes_low']))
 return {'ranking_basis':'conservative total minutes; overlapping intervals need simpler automation or better evidence','ranked':ranked,'unranked':[r for r in rows if r['status']!='ranked']}
def main():
 p=argparse.ArgumentParser();sub=p.add_subparsers(dest='cmd',required=True)
 q=sub.add_parser('query');q.add_argument('kind',choices=['quests','monsters','equipment','recipes','drops']);q.add_argument('term');q.add_argument('--limit',type=int,default=8)
 c=sub.add_parser('rank');c.add_argument('scenario',type=Path)
 a=p.parse_args()
 if a.cmd=='rank':out=compare(json.loads(a.scenario.read_text()))
 else:
  cat=json.loads((ROOT/'data/catalog.json').read_text());rs=[r for r in cat[a.kind] if a.term.casefold() in str(r.get('name',r.get('resource',''))).casefold()]
  out={'matches':len(rs),'rows':rs[:max(0,min(a.limit,30))],'warning':'public historical data; external IDs are not live action IDs'}
 print(json.dumps(out,indent=2))
if __name__=='__main__':main()
