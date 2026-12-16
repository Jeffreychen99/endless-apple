"""Explicit kill-quest contracts, checked before replacing any game session."""
import hashlib
import json
from pathlib import Path

from playthrough.automation.common.paths import ROOT, QUESTS
from playthrough.automation.farming.profiles import prepare_profile


def load(path=QUESTS):
    document = json.loads(Path(path).read_text())
    if document.get('version') != 1 or not document.get('quests'):
        raise ValueError('Quest catalog requires version 1 and a nonempty quests list.')
    seen = set()
    for task in document['quests']:
        if not isinstance(task.get('id'), str) or not task['id'] or task['id'] in seen:
            raise ValueError('Quest IDs must be unique nonempty names.')
        seen.add(task['id'])
        for field in ('name', 'npcName'):
            if not isinstance(task.get(field), str) or not task[field].strip():
                raise ValueError('Quest '+field+' is required.')
        if type(task.get('npcMap')) is not int or task['npcMap'] <= 0:
            raise ValueError('Positive NPC map required.')
        position = task.get('npcPosition')
        if not isinstance(position, list) or len(position) != 2 or any(type(n) is not int or n < 0 for n in position):
            raise ValueError('NPC approach position required.')
        choices = task.get('acceptChoices')
        if not isinstance(choices, list) or not choices or any(not isinstance(v, str) or not v.strip() for v in choices):
            raise ValueError('Explicit accepted dialogue choices required.')
        variants = task.get('variants')
        if not isinstance(variants, list) or not variants:
            raise ValueError('Quest variants required.')
        ids = set()
        for variant in variants:
            if type(variant.get('oneTime')) is not bool:
                raise ValueError('Explicit oneTime flag required for every variant.')
            for field in ('questId', 'minimumLevel', 'rewardExperience'):
                if type(variant.get(field)) is not int or variant[field] <= 0:
                    raise ValueError('Positive variant '+field+' required.')
            for field in ('quota', 'rewardAmount'):
                minimum = 0 if field == 'rewardAmount' or task.get('kind') == 'route' else 1
                if type(variant.get(field)) is not int or variant[field] < minimum:
                    raise ValueError('Invalid variant '+field+'.')
            if variant['questId'] in ids:
                raise ValueError('Duplicate quest variant.')
            ids.add(variant['questId'])
            if type(variant.get('maximumLevel', 0)) is not int or variant.get('maximumLevel', 0) < 0:
                raise ValueError('Invalid maximum level.')
            if variant.get('maximumLevel') and variant['maximumLevel'] < variant['minimumLevel']:
                raise ValueError('Maximum level is below minimum level.')
            if type(variant.get('prerequisite', 0)) is not int or variant.get('prerequisite', 0) < 0:
                raise ValueError('Invalid prerequisite.')
            return_states = variant.get('returnStateIds', [])
            if not isinstance(return_states, list) or any(type(v) is not int or v < 0 for v in return_states):
                raise ValueError('Quest return states must be explicit nonnegative state IDs.')
        # Reuse the farmer's profile checks and effective map hashes, without
        # publishing an untested quest hunt as a validated farming recommendation.
        if task.get('kind') == 'route':
            from playthrough.automation.quests.route_flow import validate_flow
            validate_flow(task)
        else:
            task['huntProfile'] = prepare_profile(task['huntProfile'])
        for relative, digest in task.get('npcMapFiles', {}).items():
            source = (ROOT / relative).resolve()
            source.relative_to((ROOT / '.local').resolve())
            if source.suffix != '.emf' or hashlib.sha256(source.read_bytes()).hexdigest() != digest:
                raise ValueError('NPC map changed; review the quest approach.')
        if not task.get('npcMapFiles'):
            raise ValueError('NPC map evidence required.')
    return document['quests']


def entry(state, quest_id):
    journal = state.get('quests')
    if not isinstance(journal, dict) or not isinstance(journal.get('Entries'), list):
        raise ValueError('Quest journal is unavailable; absence is not completion.')
    return next((row for row in journal['Entries'] if row['QuestId'] == quest_id), None)


def ready_to_claim(contract, progress):
    """Recognize a full counter or an explicitly verified return-to-NPC stage."""
    if progress is None or progress.get('QuestId') != contract['questId']:
        return False
    return (progress.get('Target') == contract['quota']
            and progress.get('Current', 0) >= contract['quota']
            or progress.get('StateId') in contract.get('returnStateIds', []))


def select_variant(task, state, history):
    # An accepted quest may be finished after aging out of its start window.
    for variant in task['variants']:
        if entry(state, variant['questId']) is not None:
            return dict(task, **variant)
    level = (state.get('levelProgress') or {}).get('Level')
    if type(level) is not int:
        raise ValueError('Confirmed level required before accepting a quest.')
    for variant in task['variants']:
        if variant.get('oneTime') and variant['questId'] in history:
            continue
        if variant.get('prerequisite') and variant['prerequisite'] not in history:
            continue
        if level >= variant['minimumLevel'] and (not variant.get('maximumLevel') or level <= variant['maximumLevel']):
            return dict(task, **variant)
    return None


def ineligibility_reason(task, state, history):
    """Explain why each configured quest variant cannot be newly accepted."""
    level = (state.get('levelProgress') or {}).get('Level')
    reasons = []
    for variant in task['variants']:
        label = 'The one-time quest' if variant['oneTime'] else 'The repeatable quest'
        if variant['oneTime'] and variant['questId'] in history:
            reasons.append(label + ' is already completed.')
        elif variant.get('prerequisite') and variant['prerequisite'] not in history:
            reasons.append(label + f" requires quest {variant['prerequisite']} first.")
        elif level < variant['minimumLevel']:
            reasons.append(label + f" requires level {variant['minimumLevel']}.")
        elif variant.get('maximumLevel') and level > variant['maximumLevel']:
            reasons.append(label + f" accepts levels {variant['minimumLevel']}–{variant['maximumLevel']}.")
    return f"{task['name']} is unavailable at level {level}. " + ' '.join(reasons)
