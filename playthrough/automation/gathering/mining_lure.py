"""Mining maneuver execution; the job retains FSM and session ownership."""
import math
from playthrough.automation.routing import router
from playthrough.automation.gathering.activities import GatherState, BaitManeuver, BaitPhase
from playthrough.automation.gathering.mining_planner import plan_mining
from playthrough.automation.gathering.mining_policy import entry_hp, MIN_BAIT_RETURN_STEPS

def guardian_followed(previous, current, player):
    """Observed identity-preserving progress toward the player's last position."""
    distance=lambda guard:abs(guard['X']-player['X'])+abs(guard['Y']-player['Y'])
    return previous['Id']==current['Id'] and distance(current)<distance(previous)


def approaching_guard(work, guardians, player, now):
    """Acquire observed pursuit before walking all the way into melee range."""
    previous=work.get('approach_observations',{})
    origin=work.get('approach_player')
    if origin and abs(origin[0]-player['X'])+abs(origin[1]-player['Y'])>2:
        previous={}
    current={}
    candidates=[]
    distance=lambda npc:abs(npc['X']-player['X'])+abs(npc['Y']-player['Y'])
    for guard in guardians:
        before=previous.get(guard['Id'])
        count=0;last_closing=now
        if before and now-before['last_closing']<=4:
            count=before['count'];last_closing=before['last_closing']
            old=before['guard']
            moved=abs(guard['X']-old['X'])+abs(guard['Y']-old['Y'])
            if moved>2:count=0
            elif moved:
                if distance(guard)<distance(old):count+=1;last_closing=now
                else:count=0
        current[guard['Id']]=dict(guard=guard,count=min(count,2),last_closing=last_closing)
        if count>=2 and distance(guard)<=6:candidates.append(guard)
    work['approach_observations']=current
    work['approach_player']=(player['X'],player['Y'])
    # Include an imp/other pursuer closing on us, even if the originally pinned
    # node guardian has not followed. Stable identity breaks equal-distance ties.
    return min(candidates,key=lambda g:(distance(g),g['Id']!=work.get('guardian'),g['Id'])) if candidates else None


def adopt_focus(work, info):
    selected=info.get('focusGuardianId')
    if selected is not None and selected!=work.get('guardian'):
        if isinstance(work,BaitManeuver): work.select_guardian(selected)
        else:
            work['guardian']=selected
            work['followed']=False
            for key in ('awaiting_follow','last_guardian','last_player','last_destination','reacquire'):
                work.pop(key,None)
    if info.get('evade'):
        if isinstance(work,BaitManeuver):work.set_phase(BaitPhase.DRAW)
        else:work['stage']='draw'
    guard=next((g for g in info.get('guardians',[]) if g['Id']==work.get('guardian')),None)
    if guard is not None:work['guardian_definition']=guard.get('DefinitionId')
    return guard


def _lure_request(job, work):
    """Use one request shape for bait feasibility and execution observations."""
    stage='pace' if work.get('awaiting_follow') is not None and work['stage']=='draw' else work['stage']
    avoid=work.get('failed_draws',[])+job.history.pursuit_avoid(job.map_id,work.get('guardian_definition'))
    if stage=='pace' and work.get('last_player'):avoid=avoid+[[work['last_player']['X'],work['last_player']['Y']]]
    command=dict(op='observe',section='mining-lure-'+stage,target=work['node'],
        x=work['x'],y=work['y'],preferredTarget=work.get('guardian'),lureAvoidTiles=avoid)
    info=job.host.request(command).get('changes') or {}
    if stage=='pace' and info.get('available') is False and not info.get('evade'):
        # A wall can prevent a one-step pace without invalidating the node.
        # Reacquire through real terrain before abandoning the retained target.
        command=dict(command,section='mining-lure-approach',lureAvoidTiles=work.get('failed_draws',[])+job.history.pursuit_avoid(job.map_id,work.get('guardian_definition')))
        info=job.host.request(command).get('changes') or {}
    return info


def observe_lure(job, work):
    """Resolve the selected threat and its learned exclusions before judging feasibility."""
    info=_lure_request(job,work)
    previous_definition=work.get('guardian_definition')
    guard=adopt_focus(work,info)
    if guard is not None:
        known_avoid=job.history.pursuit_avoid(job.map_id,work['guardian_definition'])
        if previous_definition!=work['guardian_definition'] and known_avoid:
            info=_lure_request(job,work)
            guard=adopt_focus(work,info)
        if guard is not None and job.focus and job.focus['node']==work['node']:
            job.focus.update(guardian=guard['Id'],guardian_definition=guard.get('DefinitionId'))
    return info


def evade_before_wait(job, work, state, info, guard):
    """A close pursuer takes precedence over waiting or switching objectives."""
    reach=info.get('playerGuardianAttackSteps')
    point=info.get('point')
    if reach is None or reach>2 or not info.get('available') or not point:return False
    work.pop('awaiting_follow',None)
    player=state['player']
    job.dashboard.activity('baiting',status='Evading pursuer',note='Creating separation before waiting for pursuit.')
    job.stand(state)
    result=job.request('walk',x=point['X'],y=point['Y'],miningLure=True,
        minFightHp=entry_hp(player,job.largest_hit),combatReserveHp=math.ceil(.25*player['MaxHp']))
    job.report(status='lure-evasion',node=work.node,reach=reach,x=player['X'],y=player['Y'],targetX=point['X'],targetY=point['Y'])
    if result.get('status')!='arrived':job.transition(GatherState.CHECK)
    elif work.stage==BaitPhase.DRAW and guard is not None:
        work.update(awaiting_follow=job.clock(),last_guardian=guard,last_player=dict(X=player['X'],Y=player['Y']),last_destination=dict(X=point['X'],Y=point['Y']))
    return True


def lure_step(job, state):
    work=job.work
    player=state['player']
    if player['Hp']<(entry_hp(player,job.largest_hit) or player['MaxHp']+1):
        job.transition(GatherState.CHECK)
        return
    rock=next((r for r in job.section('resources') or [] if r['Id']==work.node),None)
    hand=job.profile.get('collectionMode')=='hand'
    if rock is None or rock.get('depleted') or rock.get('amount')==0 and not (hand and rock.get('depleted') is False):
        job.transition(GatherState.CHECK)
        return
    info=observe_lure(job,work)
    guard=adopt_focus(work,info)
    if info.get('evade') and not info.get('available'):
        # Do not stand beside an attacker while repeatedly trying to acquire a
        # different node guardian. Native recovery owns the necessary escape.
        result=job.host.request(dict(op='recover',mapId=job.map_id,recoveryIntent='work',
            miningResumeHp=entry_hp(player,job.largest_hit)))
        if result.get('status')!='recovering':raise router.RouteError('Immediate lure escape was not accepted.')
        job.recovery.begin()
        return
    if evade_before_wait(job,work,state,info,guard):return
    width,height=info.get('width'),info.get('height')
    if isinstance(width,int) and isinstance(height,int):
        for npc in info.get('guardians',[]):
            job.history.pursuit_tile(job.map_id,npc.get('DefinitionId'),width,height,npc['X'],npc['Y'],False)
    job.dashboard.activity('baiting',status='Baiting guardians')
    job.report(status='lure-observation',node=work.node,stage=work.stage,guardians=info.get('guardians'),
                guardianDistance=info.get('guardianDistance'),guardianAttackSteps=info.get('guardianAttackSteps'),focusNodeAttackSteps=info.get('focusNodeAttackSteps'),nodeDistance=info.get('nodeDistance'),available=info.get('available'),point=info.get('point'),
                x=player['X'],y=player['Y'],hp=player['Hp'],focusGuardianId=work.get('guardian'),playerGuardianAttackSteps=info.get('playerGuardianAttackSteps'),evade=info.get('evade',False))
    if work.stage=='approach':
        follower=approaching_guard(work,info.get('guardians',[]),player,job.clock())
        if follower is not None:
            work.select_guardian(follower['Id'])
            work.guardian_definition=follower.get('DefinitionId')
            work.set_phase(BaitPhase.DRAW)
            work.followed=True
            if job.focus and job.focus['node']==work.node:job.focus.update(guardian=follower['Id'],guardian_definition=follower.get('DefinitionId'))
            job.report(status='lure-follow-acquired',node=work.node,guardian=follower['Id'],x=player['X'],y=player['Y'],
                       distance=abs(follower['X']-player['X'])+abs(follower['Y']-player['Y']))
            return
    if work.get('guardian') is not None and guard is None:
        if job.focus:
            job.focus.pop('guardian',None);job.focus.pop('guardian_definition',None)
        job.transition(GatherState.CHECK)
        return
    attack_steps=info.get('guardianAttackSteps')
    clear=attack_steps is not None and attack_steps>=(max(MIN_BAIT_RETURN_STEPS,job.profile['threatRadius']+1) if hand else MIN_BAIT_RETURN_STEPS)
    if clear and info.get('nodeDistance',999)<=7 and (attack_steps>=8 or work.stage in ('circle','verify')):
        approach=next((a for a in job.section('mining-approaches') or [] if
            (a['node'],a['x'],a['y'],a['direction'])==(work.node,work.x,work.y,work.direction)),{})
        risk=approach.get('routeRisk')
        required=entry_hp(player,job.largest_hit)
        if required is not None and player['Hp']>=required and (not hand or approach.get('valid')):
            job.history.set_guarded(work.node, False)
            if hand:job.schedule('hand',node=work.node,x=work.x,y=work.y,direction=work.direction)
            else:job.schedule('mine',node=work.node,x=work.x,y=work.y,direction=work.direction,route_risk=risk)
            return
        if attack_steps>=8 or work.stage in ('circle','verify'):
            if job.focus:job.focus['mode']='retry'
            job.transition(GatherState.CHECK)
            return
    if 'awaiting_follow' in work:
        anchor=work.last_destination or work.last_player
        if guard is not None and guardian_followed(work.last_guardian,guard,anchor):
            work.followed=True
        else:
            # Keep moving within chase range rather than sleeping or declaring
            # a movement boundary from one unchanged NPC snapshot.
            job.report(status='lure-pacing',node=work.node,guardian=work.guardian)
        work.pop('awaiting_follow',None)
    if work.get('reacquire'):
        point=work.pop('reacquire')
        if (player['X'],player['Y'])!=(point['X'],point['Y']):
            job.stand(state)
            result=job.request('walk',x=point['X'],y=point['Y'],miningLure=True,
                minFightHp=entry_hp(player,job.largest_hit),combatReserveHp=math.ceil(.25*player['MaxHp']))
            if result.get('status')!='arrived':
                job.transition(GatherState.CHECK)
        return
    if work.stage=='approach' and info.get('playerGuardianAttackSteps') is not None and info['playerGuardianAttackSteps']<=1:
        work.set_phase(BaitPhase.DRAW)
        return
    focus_steps=info.get('focusNodeAttackSteps',attack_steps)
    if work.stage=='draw' and work.get('followed') and focus_steps is not None and focus_steps>=8:
        work.set_phase(BaitPhase.CIRCLE)
        return
    point=info.get('point')
    if not info.get('available') or not point or work.stage=='verify':
        if work.stage!='verify' and job.focus and job.focus['node']==work.node:
            job.report(status='mining-focus-ended',node=work.node,reason='bait-route-unavailable')
            job.focus=None
        job.transition(GatherState.CHECK)
        return
    job.stand(state)
    result=job.request('walk',x=point['X'],y=point['Y'],miningLure=True,
        minFightHp=entry_hp(player,job.largest_hit),combatReserveHp=math.ceil(.25*player['MaxHp']))
    if result.get('status')!='arrived':
        job.transition(GatherState.CHECK)
        return
    if work.stage=='draw' and guard is not None:
        work.update(awaiting_follow=job.clock(),last_guardian=guard,last_player=dict(X=player['X'],Y=player['Y']),last_destination=dict(X=point['X'],Y=point['Y']))
