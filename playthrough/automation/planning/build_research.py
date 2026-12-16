from pathlib import Path
import json,csv,math,collections,hashlib
R=Path(__file__).resolve().parents[3]; raw=R/'.local/leveling-research';out=R/'playthrough/guide/data';out.mkdir(exist_ok=True)
I=json.loads((raw/'items.json').read_text());N=json.loads((raw/'npcs.json').read_text());Q=json.loads((raw/'quests.json').read_text());L=json.loads((R/'.local/leveling-precompute/assets.json').read_text())['quests'];by={i['id']:i for i in I}
def writecsv(name,rows):
 if not rows:return
 with (out/name).open('w') as f:
  w=csv.DictWriter(f,fieldnames=list(rows[0]));w.writeheader();w.writerows(rows)
def eq(i):
 return dict(mean_damage=(i['min_damage']+i['max_damage'])/2+4*i['power'],hit=i['hit_rate']+4*i['accuracy']+i['dexterity'],evade=i['evasion']+i['accuracy']+4*i['dexterity'],armor=i['armor']+3*i['defense'],hp=i['hp']+10*i['vitality'],mp=i['tp']+10*i['aura'],crit=i['critical_chance'])
fields=['min_damage','max_damage','power','hit_rate','accuracy','dexterity','evasion','armor','defense','hp','vitality','tp','aura','critical_chance','required_level','required_class','weight']
gear=[]
for i in I:
 if 0<i['required_level']<=45 and any(i[k] for k in fields[:14]):
  row={'external_id':i['id'],'name':i['name'],'slot_type':i['item_type'],**{k:i[k] for k in fields},**{'derived_'+k:v for k,v in eq(i).items()},'source':'https://endless-online.info/items/'+str(i['id']),'status':'historical_public_snapshot; derived attributes provisional'};gear.append(row)
writecsv('equipment.csv',gear)
mons=[]
for n in N:
 if n['hp']>0 and n['experience']>0:
  mons.append({'external_id':n['id'],'name':n['name'],'level':n['level'],'hp':n['hp'],'base_xp':n['experience'],'damage_min':n['min_damage'],'damage_max':n['max_damage'],'accuracy':n['accuracy'],'evade':n['evasion'],'armor':n['armor'],'boss':n['boss'],'global_spawns_not_local':n.get('spawns',0),'respawn_raw':n.get('respawn','unknown'),'xp_per_1000hp':round(1000*n['experience']/n['hp'],3),'max_cycle_seconds_120k_base':round(n['experience']*3600/120000,3),'source':'https://endless-online.info/npcs/'+str(n['id']),'status':'historical; no measured kill time'})
writecsv('monsters.csv',sorted(mons,key=lambda m:-m['xp_per_1000hp']))
# Never join item IDs across snapshots. Quest ID plus matching title is required.
apiq={q['id']:q for q in Q};questrows=[]
for q in L:
 a=apiq.get(q['id']);a=a if a and a['title'].casefold()==q['name'].casefold() else None
 xp=q['reward']['Experience'];qtype=a['quest_type'] if a else None
 questrows.append({'local_id':q['id'],'name':q['name'],'local_xp':xp,'public_xp':a['reward_exp'] if a else '', 'reward_conflict':bool(a and a['reward_exp']!=xp),'public_min_level':a['min_level'] if a else '', 'public_max_level':a['max_level'] if a else '', 'public_prereq_id':a['required_quest'] if a else '', 'public_type_raw':qtype if a else '', 'public_repeat_raw':a['repeatable'] if a else '', 'budget_min_60k':xp/1000,'budget_min_120k':xp/2000,'budget_min_240k':xp/4000,'local_item_records_uninterpreted':json.dumps(q['reward']['PossibleItems'],separators=(',',':')),'source':'local 0.4.58 quest export; https://eor-api.exile-studios.com/api/quests/'+str(q['id']) if a else 'local 0.4.58 quest export','status':'reward ceiling not duration; objectives and live gates required'})
writecsv('quests.csv',questrows)
recipes=[]
for i in I:
 for index,r in enumerate(i.get('craftables',[])):
  recipes.append({'external_id':i['id'],'name':i['name'],'alternative':index,'shop':r['shopName'],'eons':r['craftEon'],'gold':r['craftGold'],'inputs':json.dumps([{'external_id':x['itemID'],'name':by.get(x['itemID'],{}).get('name','UNRESOLVED'),'quantity':x['quantity']} for x in r['craftIngredients']],separators=(',',':')),'output_quantity':'UNVERIFIED','source':r['shop_url']})
writecsv('recipes.csv',recipes)
drops=[]
for n in N:
 for drop in n.get('drops',[]):
  i=by.get(drop['itemID']);chance=drop['drop_percent']/100
  if not i or not 0<chance<=1:continue
  drops.append({'resource':i['name'],'resource_external_id':i['id'],'monster':n['name'],'monster_external_id':n['id'],'chance':chance,'expected_kills_one_assuming_one_per_drop':round(1/chance,3),'kills_95pct_one':1 if chance==1 else math.ceil(math.log(.05)/math.log1p(-chance)),'monster_hp':n['hp'],'base_xp':n['experience'],'source':'https://endless-online.info/items/'+str(i['id']),'status':'not time ranking; quantity/credit/access require validation'})
writecsv('drops.csv',drops)
# Queryable compact rows, not full raw dumps in the playthrough context.
(out/'catalog.json').write_text(json.dumps({'quests':questrows,'monsters':mons,'equipment':gear,'recipes':recipes,'drops':drops},separators=(',',':')))
manifest={'fetched_date':'2026-10-14','public_documented_version':'4.50 (API documentation); rates payload 4.48; not current-server proof','local_quest_version':'0.4.58','counts':{'raw_items':len(I),'raw_npcs':len(N),'raw_shops':140,'raw_classes':7,'raw_spells':562,'raw_quests':len(Q),'local_quests':len(L),'equipment_rows':len(gear),'monster_rows':len(mons),'recipe_alternatives':len(recipes),'drop_rows':len(drops)},'files_sha256':{f.name:hashlib.sha256(f.read_bytes()).hexdigest() for f in raw.glob('*.json')},'note':'No account login; external IDs are not local action IDs. Rewards are not quest objectives; possible item arrays may contain intermediate/alternative items.'}
(out/'manifest.json').write_text(json.dumps(manifest,indent=2))
# Human-sized stat comparison includes all nine slots, not only bracelets.
sets=['Tribal','Gallop','Ice','Sand','Jungle','Ancient','Ocean','Shadow','Yeti'];slots=[('Bracelet',2),('Ring',2),('Bracer',2),('Necklace',1),('Gloves',1),('Belt',1)]
lines=['# Jewelry stat comparisons','', 'Derived from the cached public item snapshot and published per-point gains. These are additive screening estimates, not live character totals, hit percentages or DPS. Each row links its item source; class/skill layers still require a live check. Read only the relevant tier.','', '| Tier / slot | Qty | Level | Mean damage* | Hit* | Evade* | Armor* | HP* | MP* | Crit rating |','|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|']
for tier in sets:
 for slot,qty in slots:
  candidates=[i for i in I if i['name']==tier+' '+slot]
  if not candidates:continue
  i=candidates[0];e=eq(i)
  lines.append(f"| [{i['name']}](https://endless-online.info/items/{i['id']}) | {qty} | {i['required_level']} | "+' | '.join(f'{e[k]*qty:g}' for k in ['mean_damage','hit','evade','armor','hp','mp','crit'])+' |')
lines+=['','*Includes the published attribute conversion once: Power→damage, Accuracy/Dexterity→hit/evade, Defense→armor, Vitality→HP, Aura→MP. Do not add these estimates to a live total that already includes the item. Quantities are paired where two slots exist. Missing tier/slot names are not proof that no alternative exists.','', 'The important comparison is the difference from equipped pieces, followed by measured time saved. MP-heavy jewelry can be weaker for a melee plan than its level suggests; neck/belt Power and bracer damage can be substantial.']
(R/'playthrough/guide/data/jewelry-stats.md').write_text('\n'.join(lines)+'\n')
print(json.dumps(manifest['counts']))
