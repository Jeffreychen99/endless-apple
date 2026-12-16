"""Explicit gathering profiles; node identity is verified before any tool input."""
import hashlib
from playthrough.automation.common.limits import valid_duration
import json
from pathlib import Path
from playthrough.automation.routing import router

from playthrough.automation.common.paths import ROOT, GATHERS

DEFAULT_CATALOG=GATHERS
LOCATION_FIELDS=('mapId','mapName','mapSha256','nodes','returnStrategy','validationStatus','notes')


def validate(profile):
    if not isinstance(profile,dict):raise router.RouteError('Resource profile must be an object.')
    for key in ('id','name','mapName'):
        if not isinstance(profile.get(key),str) or not profile[key].strip():raise router.RouteError('Missing resource '+key+'.')
    if any(c not in 'abcdefghijklmnopqrstuvwxyz0123456789-' for c in profile['id']):raise router.RouteError('Resource id must use lowercase letters, digits and hyphens.')
    for key in ('itemId','mapId','yieldWeight'):
        if type(profile.get(key)) is not int or profile[key]<(0 if key=='yieldWeight' else 1):raise router.RouteError('Invalid resource '+key+'.')
    if profile.get('validationStatus')=='blocked':
        if not isinstance(profile.get('blocker'),str) or not profile['blocker'].strip():
            raise router.RouteError('Blocked resources require a concrete blocker.')
        return profile  # Discovery record only; never authorizes collection.
    if type(profile.get('baiting')) is not bool:raise router.RouteError('Resource baiting must be true or false.')
    if profile.get('returnStrategy') not in ('router','grimite-corridor'):raise router.RouteError('Unknown resource return strategy.')
    if profile['returnStrategy']=='grimite-corridor' and profile['mapId']!=368:raise router.RouteError('Grimite corridor requires map368.')
    mode=profile.get('collectionMode','tool')
    if mode not in ('tool','ground','hand'):raise router.RouteError('Unknown resource collection mode.')
    from playthrough.automation.gathering.clearing import validate_policy
    try:validate_policy(profile.get('clearing'),mode)
    except ValueError as error:raise router.RouteError(str(error)) from error
    if mode=='ground':
        if profile['baiting'] or profile['returnStrategy']!='router':raise router.RouteError('Ground resources cannot bait or use the mine corridor.')
        if not isinstance(profile.get('resourceTypes'),list) or not isinstance(profile.get('nodes'),list):raise router.RouteError('Ground resources require empty node/type lists.')
        if profile.get('toolItemId') is not None or profile.get('resourceTypes',[]) or profile.get('nodes',[]):raise router.RouteError('Ground resources must not configure a tool or harvest nodes.')
        if profile.get('minimumHpFraction')!=.95 or type(profile.get('threatRadius')) is not int or not 8<=profile['threatRadius']<=20:raise router.RouteError('Ground collection requires conservative health and threat margins.')
    elif mode=='hand':
        if profile.get('toolItemId') is not None or profile['returnStrategy']!='router':raise router.RouteError('Hand collection cannot equip tools or use the mine corridor.')
        if profile.get('minimumHpFraction')!=.95 or type(profile.get('threatRadius')) is not int or not 8<=profile['threatRadius']<=20:raise router.RouteError('Hand collection requires conservative health and threat margins.')
    elif type(profile.get('toolItemId')) is not int or profile['toolItemId']<1 or not isinstance(profile.get('toolName'),str) or not profile['toolName'].strip():raise router.RouteError('Tool identity required.')
    types=profile.get('resourceTypes')
    if mode=='tool' and (not isinstance(types,list) or not types or any(type(t) is not int or t not in (3,4,5,6) for t in types)):raise router.RouteError('Choose supported ore/wood resource types3–6.')
    if mode=='hand' and (not isinstance(types,list) or not types or any(type(t) is not int or t not in (0,1,2) for t in types)):raise router.RouteError('Hand resource types must be0–2.')
    nodes=profile.get('nodes')
    if not isinstance(nodes,list) or mode in ('tool','hand') and not nodes:raise router.RouteError('Verified resource nodes are required.')
    seen=set()
    for node in nodes:
        if not isinstance(node,dict) or any(type(node.get(k)) is not int or node[k]<0 for k in ('id','x','y','type')) or node['id']>252 or node['type'] not in types or node['id'] in seen:raise router.RouteError('Invalid or duplicate resource node.')
        seen.add(node['id'])
    sha=profile.get('mapSha256')
    if not isinstance(sha,str) or len(sha)!=64 or any(c not in '0123456789abcdef' for c in sha):raise router.RouteError('Verified resource map hash is required.')
    aliases=profile.get('aliases',[])
    avoided=profile.get('avoidPortals',[])
    if not isinstance(avoided,list) or any(not isinstance(p,list) or len(p)!=4 or any(type(v) is not int or v<0 for v in p) for p in avoided):
        raise router.RouteError('Avoided portals require [sourceMap,x,y,destinationMap] records.')
    if not isinstance(aliases,list) or any(not isinstance(a,str) or not a.strip() for a in aliases):raise router.RouteError('Invalid resource aliases.')
    if 'locations' in profile:
        if not isinstance(profile['locations'],list) or not profile['locations']:
            raise router.RouteError('Gather locations must be a nonempty list.')
        seen_maps=set()
        allowed=set(LOCATION_FIELDS)
        for location in profile['locations']:
            if not isinstance(location,dict) or set(location)-allowed:
                raise router.RouteError('Gather locations may override map/node/access evidence only.')
            candidate=dict(profile,**location);candidate.pop('locations',None)
            validate(candidate)
            if candidate['mapId'] in seen_maps:raise router.RouteError('Duplicate gather map.')
            seen_maps.add(candidate['mapId'])
        if profile['mapId'] not in seen_maps:raise router.RouteError('Preferred gather map must be a configured location.')
    return profile


def locations(profile):
    """Keep output/tool/goal identity shared; vary only verified location fields."""
    base={k:v for k,v in profile.items() if k!='locations'}
    return [dict(base,**area) for area in profile.get('locations',[{}])]


def at_map(profile, map_id):
    if map_id in (None,'closest'):return profile
    matches=[area for area in locations(profile) if area['mapId']==map_id]
    if len(matches)!=1:raise router.RouteError('Selected map is not configured for this resource.')
    return matches[0] # Explicit selection excludes automatic switching to other maps.


def catalog(path=DEFAULT_CATALOG):
    data=json.loads(Path(path).read_text())
    if not isinstance(data,dict) or data.get('version')!=1 or not isinstance(data.get('resources'),list):raise router.RouteError('Invalid resource catalog.')
    profiles=[validate(p) for p in data['resources']]
    if len({p['id'] for p in profiles})!=len(profiles):raise router.RouteError('Duplicate resource id.')
    if len({p['itemId'] for p in profiles})!=len(profiles):raise router.RouteError('Duplicate resource output itemId; keep one preferred collection location per resource.')
    return profiles


def select(profiles,query):
    needle=str(query).strip().casefold()
    matches=[p for p in profiles if needle in [str(v).casefold() for v in [p['id'],p['name'],p['itemId'],*p.get('aliases',[])]]]
    if len(matches)!=1:raise router.RouteError('Resource selection is unknown or ambiguous: '+str(query)+'. Available: '+', '.join(p['id'] for p in profiles))
    return matches[0]


def verify_map(profile,root=ROOT):
    if profile.get('validationStatus')=='blocked':ensure_runnable(profile)
    for location in locations(profile):_verify_location(location,root)


def _verify_location(profile,root):
    paths=[root/f'.local/official-0459/{folder}/maps/{profile["mapId"]:05}.emf' for folder in ('cache','data')]
    path=next((p for p in paths if p.is_file()),None)
    if path is None or hashlib.sha256(path.read_bytes()).hexdigest()!=profile['mapSha256']:raise router.RouteError('Resource map changed or is missing; verify its node configuration before gathering.')


# Compatibility for direct library callers. Launchers always require a selection.
DEFAULT_RESOURCE=select(catalog(DEFAULT_CATALOG),'grimite')


def selection_label(profile):
    label=profile['name']
    if profile.get('validationStatus')=='blocked':
        label+=' [blocked — '+profile['blocker']+']'
    if profile.get('validationStatus')=='offline-only':
        label+=' [experimental — validation required; unavailable for normal runs]'
    return label


def ensure_runnable(profile, allow_unvalidated=False):
    if profile.get('validationStatus')=='blocked':
        raise router.RouteError(profile['name']+' is blocked: '+profile['blocker'])
    if profile.get('validationStatus')=='offline-only' and not allow_unvalidated:
        raise router.RouteError(profile['name']+' is experimental and has not been live-validated. Normal collection is not enabled. Validate access, pickup and safe routing first; --allow-unvalidated is for an explicitly requested bounded test, not a normal run.')


def validate_run_limits(goal,minutes):
    """Zero selects continuous; positive limits are explicit caller choices."""
    if type(goal) is not int or not 0<=goal<=2147483647:
        raise ValueError('Goal must be 0 (continuous) or a positive inventory quantity up to 2147483647.')
    if not valid_duration(minutes,scale=60,allow_zero=True):
        raise ValueError('Duration must be nonnegative and fit the platform timer; 0 means unlimited.')
