"""Shared no-login checks. Unknown live facts stay deferred, never pass silently."""
import json
import time
from pathlib import Path
from playthrough.automation.routing.errors import RouteError

class Preflight:
    def __init__(self, kind):
        self.kind, self.checks = kind, []

    def add(self, name, state, detail):
        self.checks.append(dict(check=name, status=state, detail=str(detail)))

    def check(self, name, action):
        try:
            value=action()
            self.add(name,'pass','Checked')
            return value
        except (RouteError,OSError,ValueError,KeyError,TypeError) as error:
            self.add(name,'blocked',str(error))
            return None

    @property
    def blocked(self):
        return any(c['status']=='blocked' for c in self.checks)

    def as_dict(self):
        return dict(version=1,kind=self.kind,status='blocked' if self.blocked else
                    'needs-live-check' if any(c['status']=='deferred' for c in self.checks) else 'ready',checks=self.checks)

    def text(self):
        return '\n'.join(['Preflight: '+self.as_dict()['status']]+[
            c['status'].upper()+' '+c['check']+': '+c['detail'] for c in self.checks if c['status']!='pass'])


def equipment_ids(snapshot):
    equipment=snapshot.get('equipment')
    if not isinstance(equipment,list):return None
    return {v.get('id') for v in equipment if isinstance(v,dict)}


def inspect_target(kind, loader, map_check, *, source_map=None, snapshot=None, access_check=None, route=None):
    report=Preflight(kind)
    profile=report.check('catalog/target',loader)
    if profile is None:return report,None
    report.check('map compatibility',lambda:map_check(profile))
    if access_check:report.check('profile validity',lambda:access_check(profile))
    if source_map is None and isinstance(snapshot,dict):source_map=snapshot.get('map',snapshot.get('mapId'))
    if type(source_map) is int and source_map>0:
        if route is None:
            from playthrough.automation.routing.router import destination_route
            route=destination_route
        if kind=='farm' and profile['mapId']==666 and profile.get('combatPosition'):
            if source_map not in (28,662,663,665,666):
                report.check('route to Aeven Theatre',lambda:route(source_map,28))
            report.add('Hall passage','deferred','Quest access, shuffled doors and hat switches require live observation.')
        elif source_map==666 and profile['mapId'] not in (666,667):
            report.add('Hall exit','deferred','Shuffled return doors require live room and enemy observations.')
            if profile['mapId'] not in (663,665):
                report.check('route after Hall exit',lambda:route(663,profile['mapId']))
        else:
            report.check('route availability',lambda:route(source_map,profile['mapId']))
    else:report.add('route availability','deferred','Starting map unknown; verify from first live observation or supply --from-map.')
    fresh=(isinstance(snapshot,dict) and snapshot.get('authority')=='live'
           and type(snapshot.get('observedAt')) in (int,float)
           and 0<=time.time()-snapshot['observedAt']<=120 and snapshot.get('settled') is True)
    if not fresh:
        report.add('equipment/build','deferred','Fresh settled live build not supplied; existing runtime admission must verify it before work.')
    else:
        def requirements():
            equipped=equipment_ids(snapshot)
            if equipped is None:raise ValueError('Equipped gear is unknown.')
            if kind=='farm' and profile.get('combatMode') in ('kite','ranged'):
                from playthrough.automation.farming.loadout import equipped_bow_range, owned_kite_weapon
                if not equipped_bow_range(snapshot) and owned_kite_weapon(snapshot) is None:
                    raise ValueError('Kiting requires an owned Frost Bow, Lotus Longbow or Broken Bow in the bag or weapon slot.')
            tool=profile.get('toolItemId')
            if tool and tool not in equipped:
                bag=snapshot.get('inventory',{}).get('items')
                if not isinstance(bag,list):raise ValueError('Tool ownership is unknown.')
                if not any(v.get('id')==tool and v.get('Amount',0)>0 for v in bag):raise ValueError('Required collection tool is not owned.')
            if kind=='farm':
                player=snapshot.get('player') or {}
                attrs=snapshot.get('attributes') or {}
                if not all(type(attrs.get(k)) is int for k in ('MinDamage','MaxDamage','Accuracy','Evade','Armor')) or not player.get('MaxHp'):
                    raise ValueError('Complete combat attributes and maximum HP are required.')
        report.check('equipment/build',requirements)
    return report,profile


def read_snapshot(path):
    return json.loads(Path(path).read_text()) if path else None
