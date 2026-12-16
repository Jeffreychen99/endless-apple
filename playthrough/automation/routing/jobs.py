"""Explicit route/gather/bank jobs with an exclusive no-replay journal."""
import json
from playthrough.automation.common.persistence import atomic_json
from playthrough.automation.common.limits import valid_duration
from playthrough.automation.routing.errors import (
    RouteError, RequestCancelled
)
from playthrough.automation.routing.planning import validate

def emit(value):
    print(json.dumps(value,separators=(",",":")),flush=True)

def validate_job(command):
    """Validate the entire macro before the first live action."""
    import re
    if not isinstance(command.get('jobId'), str) or not re.fullmatch(r'[a-zA-Z0-9_-]{1,64}', command['jobId']):
        raise RouteError('jobId must be 1–64 letters, digits, underscores or hyphens.')
    steps = command.get('steps')
    if not isinstance(steps, list) or not steps:
        raise RouteError('Job requires a nonempty list of explicit route, farm or bank steps.')
    previous_map = None
    for step in steps:
        if not isinstance(step, dict):
            raise RouteError('Job step must be an object.')
        op = step.get('op')
        if op == 'route':
            validate(step.get('steps'))
            start, end = step['steps'][0]['mapId'], step['steps'][-1]['arrivalMap']
        elif op in ('farm', 'bank'):
            start = end = step.get('mapId')
            if type(start) is not int or start <= 0:
                raise RouteError('Job step requires a positive mapId.')
            if op == 'farm':
                if any(type(step.get(k)) is not int or step[k] <= 0 for k in ('item','tool','target')):
                    raise RouteError('Farm item, tool and target must be positive integers.')
                seconds = step.get('seconds', 600)
                if not valid_duration(seconds):
                    raise RouteError('Farm seconds must be positive and fit the platform timer.')
                nodes = step.get('nodes')
                if not isinstance(nodes, list) or not nodes:
                    raise RouteError('Farm requires a nonempty list of node approaches.')
                for n in nodes:
                    if not isinstance(n,dict) or any(type(n.get(k)) is not int or n[k] < 0 for k in ('id','x','y','direction')) or n['direction'] > 3:
                        raise RouteError('Invalid farm node approach.')
            else:
                if any(type(step.get(k)) is not int or step[k] < 0 for k in ('x','y')):
                    raise RouteError('Bank requires locker coordinates.')
                items = step.get('items')
                if not isinstance(items,list) or not items or any(type(i) is not int or i <= 0 for i in items) or len(items) != len(set(items)):
                    raise RouteError('Bank requires distinct positive item IDs.')
        else:
            raise RouteError('Jobs support only route, farm and bank; no raw mutations or nested jobs.')
        if previous_map is not None and previous_map != start:
            raise RouteError('Job map sequence is discontinuous.')
        previous_map = end
    return steps


def run_job(host, command, checkpoint_dir=None):
    """One dispatch runs known primitives. Any ambiguity blocks replay of this ID."""
    from pathlib import Path
    import hashlib
    import os
    steps = validate_job(command)
    root = Path(checkpoint_dir) if checkpoint_dir is not None else Path(__file__).resolve().parents[3] / 'playthrough/runs/jobs'
    root.mkdir(parents=True, exist_ok=True)
    path = root / (command['jobId'] + '.json')
    record = {'jobId': command['jobId'], 'planHash': hashlib.sha256(json.dumps(steps,sort_keys=True).encode()).hexdigest(),
              'status':'created', 'completedSteps':0, 'inFlightStep':None}
    # Exclusive creation prevents concurrent dispatch and replay after completion/crash.
    try:
        with path.open('x') as f:
            json.dump(record,f); f.flush(); os.fsync(f.fileno())
    except FileExistsError:
        raise RouteError('Job ID already exists; reconcile live state before creating a revised job. No replay.')
    def save():
        atomic_json(path,record,durable=True)
    try:
        for index, step in enumerate(steps):
            if host.cancelled.is_set():
                raise RequestCancelled('Stopped by user.')
            record.update(status='running',inFlightStep=index)
            save()  # Persist uncertainty before dispatching a potentially mutating step.
            if step['op'] == 'route':
                host.route(step['steps'])
            elif step['op'] == 'farm':
                host.farm(step)
            else:
                host.bank(step)
            record.update(completedSteps=index+1,inFlightStep=None)
            save()
        record['status']='complete';save()
        emit({'status':'job-complete','jobId':command['jobId'],'steps':len(steps)})
    except Exception as error:
        record['status']='blocked'
        save()
        # The journal is intentionally minimal; no arbitrary exception/host text persisted.
        detail = str(error) if isinstance(error, RouteError) else type(error).__name__
        raise RouteError(f'Job {command["jobId"]} blocked at step {record["inFlightStep"]}; no subsequent action or replay. {detail}') from error


