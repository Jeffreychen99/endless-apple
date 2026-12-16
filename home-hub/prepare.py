from pathlib import Path
from html import escape
from subprocess import run, TimeoutExpired
from sys import executable
import json,re
hub=Path(__file__).resolve().parent
project=hub.parent
# Publish membership from the same hunt definitions used by the launcher.
# A source-only UI build avoids restarting a Hub that may own an active runner.
hunts = project / 'playthrough/scripts/hunts.json'
hunt_rows = json.loads(hunts.read_text())['hunts'] if hunts.is_file() else []
hunt_membership = {}
for hunt in hunt_rows:
    primary = hunt.get('primaryMonsters', [{'id':hunt['monsterDefinitionId'], 'name':hunt['monsterName']}])
    identity = str(hunt['mapId']) + ':' + ','.join(str(m['id']) for m in sorted(primary, key=lambda m:m['id']))
    names = lambda rows: list(dict.fromkeys(m['name'] for m in rows))
    hunt_membership[identity] = {'primary':names(primary), 'secondary':names(hunt.get('secondaryMonsters', [])), 'iconNpcId':hunt.get('monsterDefinitionId') or primary[0]['id']}


(hub/'membership.local.json').write_text(json.dumps(hunt_membership))
# Publish only the name and ID from the existing local publication catalog.
# Keep it in the EO fragment and parse it when a name search is first used.
try:
    completed = run([executable, '-B', '-c', """
import json
from playthrough.automation.common.paths import map_assets
from playthrough.automation.lookup import bridge
assets = map_assets()
catalog = bridge.load_catalog(assets, bridge.catalog_fingerprint(assets))
print(json.dumps([[item['id'], item['name']] for item in catalog['items']
                  if item['id'] > 1 and item['name'].strip() and item['name'] != 'Unknown item'],
                 ensure_ascii=False, separators=(',', ':')))
"""], cwd=project, check=False, capture_output=True, text=True, timeout=30)
    data = json.loads(completed.stdout) if completed.returncode == 0 else []
except (OSError, ValueError, TimeoutExpired):
    data = []
source = hub / 'public/endless.html'
catalog = escape(json.dumps(data, ensure_ascii=False, separators=(',', ':')), quote=False)
rendered, replacements = re.subn(r'(<template id="eo-auction-catalog">).*?(</template>)',
    lambda match: match[1] + catalog + match[2], source.read_text(), flags=re.DOTALL)
if replacements and not data and re.search(r'id="eo-auction-catalog">\s*\[\[', source.read_text()):
    raise RuntimeError("Auction catalog unavailable. Keeping the previous catalog.")
if replacements:
    source.write_text(rendered)
    print(f'Auction catalog: {len(data)} local names')
