"""Read-only local farming dashboard and window-close detection."""

import math
import os
import shutil
import sys
import threading
import time

from playthrough.automation.common.dashboard import Display as SharedDisplay, STYLE, dashboard_page
from playthrough.automation.common.inventory import inventory_counts
from playthrough.automation.farming.telemetry import RecentExperience


def duration(seconds):
    seconds = int(seconds)
    return "%02d:%02d:%02d" % (seconds // 3600, seconds // 60 % 60, seconds % 60)


class Status:
    def __init__(self, target):
        self.lock = threading.Lock()
        self.started = time.monotonic()
        self.first_exp = None
        self.recent_experience = RecentExperience()
        self.finished_clock = None
        self.activity_updated = self.started
        self.finished = False
        self.user_stopped = False
        self.terminal_finished = False
        self.viewer_warning = False
        self.data = dict(
            status="Connecting",
            target=target,
            mapName="Waiting for map",
            kills=0,
            killsWithoutExp=0,
            pickups=0,
            materials=[],
            recoverySeconds=0,
            waitingSeconds=0,
            reconnects=0,
            expGained=None,
            level=None,
            levelPercent=None,
            expRemaining=None,
            note="",
            activity="checking",
            activitySeconds={},
            inactivityRechecks=0,
        )
        self.done = threading.Event()
        self.worker = threading.Thread(target=self.render_loop, daemon=True)
        self.worker.start()

    def observe(self, state, counts):
        with self.lock:
            self.data.update(counts)
            bag_counts = inventory_counts(state)
            self.data["materials"] = [
                dict(row, inBag=None if bag_counts is None else bag_counts.get(row["itemId"], 0))
                for row in self.data.get("collectedMaterials", [])
            ]
            self.data["status"] = {
                "check": "Checking state and health",
                "hunt": "Hunting",
                "relocate": "Relocating",
            }.get(counts.get("phase"), "Farming")
            if "activity" in counts:
                self.activity_updated = time.monotonic()
                self.data["status"] = {
                    "waiting": "Waiting for enemies", "healing": "Healing",
                    "fighting": "Hunting", "moving": "Moving",
                    "looting": "Collecting drops", "paused": "Reconciling",
                    "checking": "Checking health and targets", "retreating": "Retreating",
                }.get(counts["activity"], self.data["status"])
            if counts.get("activity")=="waiting" and counts.get("decisionCode")=="targets-deferred":
                self.data["status"]="Waiting for an opening"
            if "decisionNote" in counts:
                self.data["note"] = counts["decisionNote"]
                loot=counts.get('lootDecision') or {}
                if loot.get('decisionNote') and loot['decisionNote']!=counts['decisionNote']:
                    self.data['note']+=' Last loot: '+loot['decisionNote']
            exp = (state.get("experience") or {}).get("Total")
            if counts.get("freshObservation", True):
                self.recent_experience.observe(time.monotonic(), exp)
            if type(exp) is int:
                if self.first_exp is None:
                    self.first_exp = exp
                self.data["expGained"] = exp - self.first_exp
            progress = state.get("levelProgress") or {}
            valid = (
                type(exp) is int
                and progress.get("Total") == exp
                and type(progress.get("Level")) is int
                and type(progress.get("LevelStart")) is int
                and type(progress.get("NextLevel")) is int
                and progress["LevelStart"] <= exp < progress["NextLevel"]
            )
            self.data.update(
                level=progress["Level"] if valid else None,
                levelPercent=(
                    100
                    * (exp - progress["LevelStart"])
                    / (progress["NextLevel"] - progress["LevelStart"])
                    if valid
                    else None
                ),
                expRemaining=progress["NextLevel"] - exp if valid else None,
            )
            player = state.get("player") or {}
            bag = state.get("inventory") or {}
            self.data.update(
                hp=player.get("Hp"),
                maxHp=player.get("MaxHp"),
                weight=bag.get("Weight"),
                capacity=bag.get("Capacity"),
            )

    def event(self, event):
        with self.lock:
            status = event.get("status")
            if status == "ready":
                self.data["mapName"] = event.get("Name") or "Map %s" % event.get(
                    "mapId", "?"
                )
                self.data["session"] = self.data.get("session", 0) + 1
            elif status in ("hunt-switch", "hunt-selected", "hunt-fallback"):
                self.data.update(
                    status="Travelling" if status == "hunt-switch" else "Farming",
                    mapName=event.get("mapName") or str(event["mapId"]),
                    target=event["target"],
                    note=event.get("reason", ""),
                )
            elif status == "viewer-port":
                self.data["spectatorPort"] = event["port"]
            elif status == "viewer-connection":
                self.viewer_warning = event["missing"]
            elif status == "reconnecting":
                self.data["activity"] = "paused"
                self.data.update(
                    status="Reconnecting",
                    reconnects=event["attempt"],
                    note="Logging in again in %s seconds." % event["delaySeconds"],
                )
            elif status == "reconciling":
                self.data.update(
                    status="Recovering farming",
                    note=event.get("reason", ""),
                    deaths=event.get("deaths", self.data.get("deaths", 0)),
                )
            elif status == "farming-resumed":
                self.data.update(
                    status="Farming", note="Recovery complete; farming resumed."
                )
            elif status == "patrol-point-skipped":
                self.data["note"] = (
                    "A patrol destination is unreachable; trying the next one."
                )
            elif status == "opportunity":
                self.data["note"] = (
                    "Clearing a nearby easy monster, then checking the main target again."
                )
            elif status == "unstuck":
                self.data["note"] = "Stalled target deferred; checking a fresh route."
            elif status == "target-skipped":
                self.data["note"] = (
                    event.get("reason")
                    or "Target unavailable; choosing another reachable target."
                )
            elif status == "loot-skipped":
                self.data["note"] = (
                    event.get("reason")
                    or "An unreachable drop was skipped for 30 seconds."
                )
            elif (
                status in ("blocked", "stopped", "duration-complete")
                and "finishedAt" in event
            ):
                self.data.update(
                    {
                        k: event[k]
                        for k in (
                            "kills",
                            "pickups",
                            "recoverySeconds",
                            "reconnects",
                            "seconds",
                        )
                    }
                )
                self.data["waitingSeconds"] = event.get("waitingSeconds", 0)
                self.data["status"] = {
                    "blocked": "Stopped — needs attention",
                    "stopped": "Stopped",
                    "duration-complete": "Completed",
                }[status]
                reason = event.get("reason", "")
                if "No supported route" in reason:
                    reason = "No reachable route to the next destination. Farming stopped without repeating the move."
                context = event.get("failureContext") or {}
                action = context.get("action") or {}
                if action.get("phase"):
                    reason += " Phase: %s." % action["phase"]
                if action.get("x") is not None:
                    reason += " Destination: (%s, %s)." % (action["x"], action["y"])
                self.data["note"] = reason
                for key in ("activitySeconds", "inactivityRechecks"):
                    if key in event:
                        self.data[key] = event[key]
                self.finished_clock = time.monotonic()
                self.finished = True
            # Routine host JSON is intentionally not printed.

    def snapshot(self):
        with self.lock:
            result = dict(self.data)
            result["seconds"] = (
                result.get("seconds", 0)
                if self.finished
                else round(time.monotonic() - self.started)
            )
            result["finished"] = self.finished
            now = self.finished_clock if self.finished_clock is not None else time.monotonic()
            result["recentExpPerHour"] = self.recent_experience.rate(now)
            activity = dict(result.get("activitySeconds") or {})
            if not self.finished and result.get("activity") in activity and result["status"] != "Reconnecting":
                key = result["activity"]
                activity[key] += max(0, now - self.activity_updated)
            result["activitySeconds"] = activity
            measured = sum(activity.values())
            result["activityPercent"] = {
                key: round(100 * seconds / measured, 1) if measured else 0
                for key, seconds in activity.items()
            }
            if self.viewer_warning and not self.finished:
                result["note"] = (
                    "Dashboard heartbeat missing; farming continues. "
                    + result.get("note", "")
                )
            exp = result["expGained"]
            result["expPerHour"] = (
                round(exp * 3600 / result["seconds"])
                if exp is not None and result["seconds"]
                else None
            )
            remaining = result["expRemaining"]
            result["levelEtaSeconds"] = (
                math.ceil(remaining * result["seconds"] / exp)
                if remaining is not None
                and exp is not None
                and exp > 0
                and result["seconds"] >= 60
                and not self.finished
                else None
            )
            return result

    def render(self):
        d = self.snapshot()
        xp = "—" if d["expGained"] is None else format(d["expGained"], ",")
        line = (
            "%s | %s | Kills %s · Pickups %s · EXP %s | Time %s · Recovery %s | Reconnects %s"
            % (
                d["status"],
                d["mapName"],
                d["kills"],
                d["pickups"],
                xp,
                duration(d["seconds"]),
                duration(d["recoverySeconds"]),
                d["reconnects"],
            )
        )
        if d["recentExpPerHour"] is not None:
            line += " | Recent XP/h %s" % format(d["recentExpPerHour"], ",")
        if d["expRemaining"] is not None:
            line += " | TNL %s · ETA %s" % (
                format(d["expRemaining"], ","),
                (
                    duration(d["levelEtaSeconds"])
                    if d["levelEtaSeconds"] is not None
                    else "—"
                ),
            )
        if sys.stdout.isatty():
            try:
                width = os.get_terminal_size(sys.stdout.fileno()).columns
            except (OSError, ValueError):
                width = shutil.get_terminal_size().columns
            clean = "".join(ch for ch in line if ch.isprintable())
            print("\r\033[2K" + clean[: max(1, width - 2)], end="", flush=True)
        return line

    def render_loop(self):
        while not self.done.wait(1):
            self.render()

    def finish_terminal(self):
        if self.terminal_finished:
            return
        self.done.set()
        self.worker.join(timeout=2)
        self.terminal_finished = True
        if sys.stdout.isatty():
            print("\r\033[2K", end="")
        d = self.snapshot()
        print("%s — %s" % (d["status"], d["mapName"]), flush=True)
        print(
            "Kills: %s | Pickups: %s | EXP: %s"
            % (
                d["kills"],
                d["pickups"],
                d["expGained"] if d["expGained"] is not None else "unknown",
            ),
            flush=True,
        )
        print(
            "Elapsed: %s | Recovery: %s | Reconnects: %s"
            % (duration(d["seconds"]), duration(d["recoverySeconds"]), d["reconnects"]),
            flush=True,
        )
        print("Waiting for spawns: %s" % duration(d["waitingSeconds"]), flush=True)
        if d["note"]:
            print(d["note"], flush=True)

    def close(self):
        self.finish_terminal()


class Display(SharedDisplay):
    """Farming page adapter over the common dashboard transport."""
    def __init__(self, port, stop, snapshot=None, *, notify=None, clock=time.monotonic, page=None):
        super().__init__(port, stop, snapshot, notify=notify, clock=clock,
                         page=PAGE if page is None else page)


PAGE = """<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Endless Online · Farming</title>
<style>SHARED_DASHBOARD_STYLE</style>
<header><b>ENDLESS ONLINE <span> / FARMING</span></b><span>Close this window or Terminal to stop</span></header>
<main><section class="stage"><div id="ended" hidden><h2 id="endTitle"></h2><p id="endReason"></p><small>The game session has ended. Close this window when finished.</small></div><iframe id="game" src="http://127.0.0.1:PORT/" title="Live game display"></iframe></section><aside>
<div id="status" role="status">Connecting</div><h1 id="mapName">Waiting for map</h1><small>Hunting <span id="target">—</span></small>
<details open><summary>Materials</summary><dl id="materials"></dl><small id="materialsEmpty">No confirmed materials yet.</small></details>
<section class="level" aria-label="Next level progress"><div class="level-heading"><span id="levelLabel">Next level</span><span id="levelPercent">—</span></div><progress id="levelBar" value="0" max="100" aria-label="Progress to next level" hidden></progress><p id="expRemaining">EXP remaining: —</p><p id="levelEta">Estimated time: —</p><small id="levelHint">Waiting for experience data.</small></section>
<dl><div><dt>Kills</dt><dd id="kills">0</dd></div><div><dt>Pickups</dt><dd id="pickups">0</dd></div><div><dt>Kills without EXP</dt><dd id="killsWithoutExp">0</dd></div></dl><dl id="killsByEnemy" aria-label="Kills by enemy"></dl><dl><div><dt>EXP gained</dt><dd id="expGained">—</dd></div><div><dt>EXP / hour · overall</dt><dd id="expPerHour">—</dd></div><div><dt>EXP / hour · last 5 min</dt><dd id="recentExpPerHour">—</dd></div><div><dt>Elapsed</dt><dd id="seconds">00:00:00</dd></div><div><dt>Recovery</dt><dd id="recoverySeconds">00:00:00</dd></div><div><dt>Waiting for spawns</dt><dd id="waitingSeconds">00:00:00</dd></div><div><dt>Health</dt><dd id="health">—</dd></div><div><dt>Bag weight</dt><dd id="bag">—</dd></div><div><dt>Reconnects</dt><dd id="reconnects">0</dd></div></dl>
<p id="note" role="status"></p><details open><summary>Time spent</summary><dl id="activities"></dl><small>Exclusive action time. Fight commands include their built-in pursuit; login and reconnect delays are outside these totals.</small></details><p class="label">Inactivity reassessments: <span id="inactivityRechecks">0</span></p><footer>Kills without EXP count explicit server-confirmed own killing blows without an EXP gain. Collected quantities count confirmed pickups in this run. In-bag totals come from the latest inventory observation. EXP is the observed change since this run began. Recent EXP/hour uses up to five minutes of fresh observations after a one-minute warm-up. EXP loss remains visible. Unknown values appear as —.</footer>
</aside></main><script>/*DASHBOARD_RUNTIME*/
const endpoint='/TOKEN/';
const set=(id,value)=>document.getElementById(id).textContent=value??'—';
const activityLabels={fighting:'Fighting',moving:'Moving',healing:'Healing',waiting:'Waiting',looting:'Looting',checking:'Checking',paused:'Reconciling'};
for(const [key,label] of Object.entries(activityLabels)){const row=document.createElement('div'),dt=document.createElement('dt'),dd=document.createElement('dd');dt.textContent=label;dd.id='activity-'+key;dd.textContent='—';row.append(dt,dd);document.getElementById('activities').append(row);}
const time=s=>[Math.floor(s/3600),Math.floor(s/60)%60,Math.floor(s)%60].map(x=>String(x).padStart(2,'0')).join(':');
function render(d){
for(const key of ['status','mapName','target','note'])set(key,d[key]);
for(const key of ['kills','pickups','killsWithoutExp','expGained','expPerHour','recentExpPerHour','reconnects','inactivityRechecks'])set(key,d[key]==null?'—':d[key].toLocaleString());
document.getElementById('killsByEnemy').replaceChildren(...(d.killsByEnemy??[]).map(enemy=>{
  const row=document.createElement('div'), label=document.createElement('dt'), value=document.createElement('dd');
  label.textContent=enemy.name;
  value.textContent=enemy.kills.toLocaleString();
  row.append(label,value);
  return row;
}));
const materialList=document.getElementById('materials');
const materials=d.materials??[];
document.getElementById('materialsEmpty').hidden=materials.length>0;
materialList.replaceChildren(...materials.map(item=>{
  const row=document.createElement('div'), label=document.createElement('dt'), value=document.createElement('dd');
  label.textContent=item.name;
  value.textContent=item.collected.toLocaleString()+' collected · '+(item.inBag?.toLocaleString()??'—')+' in bag';
  row.append(label,value);
  return row;
}));
for(const key of ['seconds','recoverySeconds','waitingSeconds'])set(key,time(d[key]||0));
for(const key of Object.keys(activityLabels))set('activity-'+key,d.activitySeconds?.[key]==null?'—':time(d.activitySeconds[key])+' · '+(d.activityPercent?.[key]??0).toFixed(1)+'%');
set('levelLabel',d.level==null?'Next level':'Level '+d.level+' → '+(d.level+1));
set('levelPercent',d.levelPercent==null?'—':d.levelPercent.toFixed(1)+'%');
const bar=document.getElementById('levelBar');bar.hidden=d.levelPercent==null;bar.value=d.levelPercent??0;
set('expRemaining','EXP remaining: '+(d.expRemaining==null?'—':d.expRemaining.toLocaleString()));
set('levelEta','Estimated time: '+(d.levelEtaSeconds==null?'—':time(d.levelEtaSeconds)));
set('levelHint',d.level==null?'Waiting for experience data.':d.finished?'EXP-derived level. Run ended.':d.levelEtaSeconds==null?'EXP-derived level. Estimating after 1 minute and positive EXP gain.':'EXP-derived level. Estimate uses this run’s average, including rest and waiting.');
set('health',d.hp==null?'—':d.hp+' / '+d.maxHp);set('bag',d.weight==null?'—':d.weight+' / '+d.capacity);
}
const dashboard=createDashboard({endpoint,render,initialPort:PORT});
</script></html>""".replace("SHARED_DASHBOARD_STYLE", STYLE)

PAGE = dashboard_page(PAGE)
