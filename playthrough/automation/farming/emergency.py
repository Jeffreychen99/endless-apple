"""Server-confirmed recovery kills; attempts and EXP alone never credit kills."""
def reconcile_kills(farmer,snapshot):
    cursor=getattr(farmer,'emergency_kill_cursor',0)
    if not hasattr(farmer,'deferred_loot'):farmer.deferred_loot=set()
    rows=snapshot.get('recovery-combat') or []
    visible={(d['Id'],d['X'],d['Y']):d for d in snapshot.get('nearby',{}).get('items',[])}
    for row in rows:
        ident,definition=row.get('id'),row.get('definitionId')
        if type(ident) is not int or type(definition) is not int or definition not in farmer.primary_monsters:continue
        if ident>cursor:
            farmer.kills+=1;farmer.life_kills+=1
            name=farmer.primary_monsters[definition]
            count=farmer.kills_by_enemy.setdefault(definition,dict(definitionId=definition,name=name,kills=0))
            count['kills']+=1
            if farmer.hunt_manager:
                trial=farmer.hunt_manager.trial(farmer.profile)
                trial['kills']=trial.get('kills',0)+1
            cursor=ident
        for drop in row.get('drops') or []:
            key=(drop['Id'],drop['X'],drop['Y'])
            current=visible.get(key)
            if (row.get('mapId')==snapshot.get('map') and current is not None
                    and current.get('ItemId')==drop.get('ItemId')
                    and current.get('AppearedMilliseconds')==drop.get('AppearedMilliseconds')):
                farmer.deferred_loot.add((row['mapId'],key))
    farmer.emergency_kill_cursor=cursor
