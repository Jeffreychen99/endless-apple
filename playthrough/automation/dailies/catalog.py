"""Explicit daily tasks; validation is offline and never touches a session."""
import json
from pathlib import Path

from playthrough.automation.common.paths import ROOT, DAILIES

DEFAULT=DAILIES


def load(path=DEFAULT):
    data=json.loads(Path(path).read_text())
    if data.get('version')!=1 or not isinstance(data.get('tasks'),list) or not data['tasks']:
        raise ValueError('Daily catalog requires version1 and a nonempty tasks list.')
    seen=set()
    for task in data['tasks']:
        key=task.get('id')
        if not isinstance(key,str) or not key or key in seen:raise ValueError('Daily task IDs must be unique nonempty names.')
        seen.add(key)
        if task.get('handler') not in ('pearl-exchange','quest-route'):raise ValueError('Unsupported daily handler: '+str(task.get('handler')))
        if not isinstance(task.get('name'),str) or not task['name'].strip():raise ValueError('Daily task name required.')
        for field in ('questId','dailyLimit','minimumLevel'):
            if type(task.get(field)) is not int or task[field]<=0:raise ValueError('Positive daily '+field+' required.')
        if task.get('reset')!='server':raise ValueError('Daily reset must remain server-authoritative.')
        if task['handler']=='quest-route':
            for field in ('npcMap','huntMap','monsterId','rewardItem','rewardAmount','quota','prerequisite'):
                if type(task.get(field)) is not int or task[field]<=0:raise ValueError('Positive quest-route '+field+' required.')
            if not isinstance(task.get('acceptChoices'),list) or any(not isinstance(x,str) or not x for x in task['acceptChoices']):raise ValueError('Explicit acceptance choice text required.')
            if not isinstance(task.get('npcPosition'),list) or len(task['npcPosition'])!=2 or any(type(n)is not int or n<0 for n in task['npcPosition']):raise ValueError('NPC approach position required.')
        if task['handler']=='pearl-exchange' and (task['questId']!=3208 or task['dailyLimit']!=2):raise ValueError('Pearl exchange handler supports the verified Ancient Exchange contract only.')
    return data['tasks']
