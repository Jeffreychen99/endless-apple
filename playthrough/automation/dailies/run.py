#!/usr/bin/env python3
"""Run configured daily tasks once; the server determines daily eligibility."""
import argparse
import json
from pathlib import Path
import queue
import signal
import subprocess
import sys
import threading
import time

if __package__ in (None,''):
    sys.path.insert(0,str(Path(__file__).resolve().parents[3]))

from playthrough.automation.dailies.catalog import ROOT,DEFAULT,load
from playthrough.automation.dailies.ledger import Ledger
from playthrough.automation.dailies.context import Context
from playthrough.automation.dailies.handlers import HANDLERS
from playthrough.automation.common.paths import login_path, RUNNER_LOCK
from playthrough.automation.common.session_control import replacement_session, release_host
from playthrough.automation.common.processes import host_arguments
from playthrough.automation.common.ports import available_spectator_port
from playthrough.automation.common.dashboard import Display,STYLE
from playthrough.automation.common.persistence import atomic_json
from playthrough.automation.routing import router

PAGE='''<!doctype html><html><head><meta charset="utf-8"><title>Endless Online · Dailies</title><style>'''+STYLE+'''</style></head><body><header><b>ENDLESS ONLINE / DAILIES</b><span>Close this window to stop</span></header><main><section class="stage"><iframe title="Live daily tasks" src="http://127.0.0.1:PORT/"></iframe></section><aside><h1>Daily tasks</h1><p id="status"></p><dl id="tasks"></dl><p id="note"></p><small>Eligibility is checked with the server. Saved dates do not reset daily allowances.</small></aside></main><script>
async function refresh(){try{const r=await fetch('/TOKEN/stats',{cache:'no-store'}),s=await r.json();document.getElementById('status').textContent=s.status||'';document.getElementById('note').textContent=s.note||'';const list=document.getElementById('tasks');list.replaceChildren();for(const t of s.tasks||[]){const row=document.createElement('div'),label=document.createElement('dt'),v=document.createElement('dd');label.textContent=t.name;v.textContent=(t.status||'queued')+(t.confirmedUses?' · '+t.confirmedUses+' confirmed':'');row.append(label,v);list.append(row)}await fetch('/TOKEN/alive',{method:'POST'})}catch{}setTimeout(refresh,1000)}window.addEventListener('pagehide',()=>navigator.sendBeacon('/TOKEN/close',''));refresh();</script></body></html>'''


def execute(args,tasks):
    ledger=Ledger(ROOT/'playthrough/state/dailies.json')
    summary=dict(status='Connecting',tasks=[dict(id=t['id'],name=t['name'],status='queued') for t in tasks])
    lock=threading.RLock();display=None;host=None
    def publish(fields):
        with lock:
            summary.update({k:v for k,v in fields.items() if k in ('status','note','hp','maxHp','mapId','supplies')})
            summary['updatedAt']=time.time()
            atomic_json(ROOT/'playthrough/state/automation/dailies.json',summary)
    def snapshot():
        with lock:return json.loads(json.dumps(summary))
    try:
        port=available_spectator_port()
        display=Display(port,args.stop_event.set,snapshot,page=PAGE)
        print('Daily dashboard: '+display.url,flush=True)
        if args.dashboard_url_file:args.dashboard_url_file.write_text(display.url)
        if not args.no_browser:subprocess.Popen(['open',display.url],stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
        host=router.Host(host_arguments(ROOT,args.login_file,ROOT/'.local/official-0459',port,0))
        host.recover_retreats=True;host.recover_blocked_walks=True;host.cancelled=args.stop_event
        context=Context(host,args,ledger,publish)
        context.scene()
        for index,task in enumerate(tasks):
            context.check();context.task=task
            publish(dict(status='Checking '+task['name'],note=''))
            level=(context.scene().get('levelProgress') or {}).get('Level')
            if type(level)is not int or level<task['minimumLevel']:
                result=dict(status='prerequisite',note='Confirmed character level is below the task requirement.')
            else:
                ledger.update(task['id'],'running')
                try:result=HANDLERS[task['handler']](context,task,args.inspect)
                except router.RequestCancelled:raise
                except (router.RouteError,ValueError) as error:
                    result=dict(status='pending' if ledger.row(task['id']).get('pending') else 'waiting',note=str(error))
            ledger.update(task['id'],**result)
            with lock:summary['tasks'][index].update(result)
            context.report(status='task-result',name=task['name'],**dict(result=result))
        publish(dict(status='Daily pass finished',note='Results are saved. Tasks needing supplies or reconciliation remain visible.'))
        print(json.dumps(snapshot()),flush=True)
        return 0 if all(t['status'] in ('complete','server-limited','inspected','ready-for-player') for t in summary['tasks']) else 2
    finally:
        if host is not None:release_host(host)
        if display is not None:display.shutdown()


def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--catalog',type=Path,default=DEFAULT)
    p.add_argument('--task',default='all',help='Configured task ID, or all (default)')
    p.add_argument('--list',action='store_true');p.add_argument('--check',action='store_true')
    p.add_argument('--inspect',action='store_true',help='Travel/read the selected quest without replying or fighting')
    p.add_argument('--no-browser',action='store_true')
    p.add_argument('--dashboard-url-file',type=Path)
    p.add_argument('--login-file',type=Path,default=login_path())
    args=p.parse_args();args.stop_event=threading.Event()
    for sig in (signal.SIGINT,signal.SIGTERM,signal.SIGHUP):signal.signal(sig,lambda *_:args.stop_event.set())
    try:
        tasks=[t for t in load(args.catalog) if t.get('enabled',True)]
        if args.task!='all':tasks=[t for t in tasks if t['id']==args.task]
        if not tasks:raise ValueError('No enabled daily tasks match '+args.task)
        if args.list or args.check:
            for t in tasks:print(t['id']+' — '+t['name']+f" ({t['dailyLimit']}/day; server checked)")
            if args.check:print('Offline configuration valid; no login or session cancellation.')
            return 0
        if not args.inspect and any(t['handler']=='quest-route' and not t['acceptChoices'] for t in tasks):raise ValueError('Quest acceptance choices need live inspection before this task can run.')
        if not args.login_file.is_file():raise ValueError('Login file is unavailable.')
        with replacement_session(RUNNER_LOCK):
            build=subprocess.run([str(ROOT/'client/scripts/dotnet-local.sh'),'build','tools/playtest/host','--no-restore','--nologo','-v','quiet'],cwd=ROOT)
            if build.returncode:return build.returncode
            if args.stop_event.is_set():return 130
            return execute(args,tasks)
    except router.RequestCancelled:return 130
    except (ValueError,OSError,router.RouteError) as error:
        print('Daily tasks: '+str(error),flush=True);return 1


if __name__=='__main__':raise SystemExit(main())
