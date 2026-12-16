"""Verified transport offers, ticket supplies and quest access."""
import queue
import time
from playthrough.automation.common.quest_dialogue import matches_quest
from playthrough.automation.routing.errors import (
    RouteError, TransportDeferred, TravelSupplyError, InsufficientTravelFunds, RequestCancelled, SessionRefreshRequired
)

class TransportMixin:
    @staticmethod
    def transport_npc(step, state, *, maximum_distance=2):
        """Bind a configured service definition to its fresh nearby instance."""
        definition = step.get('npcDefinitionId')
        if definition is None:
            return step['npc']
        if type(definition) is not int or definition <= 0:
            raise RouteError('Transport NPC definition is invalid.')
        player = state.get('player') or {}
        if type(player.get('X')) is not int or type(player.get('Y')) is not int:
            raise RouteError('Transport approach position is unknown.')
        matches = [npc for npc in (state.get('nearby') or {}).get('npcs', [])
                   if npc.get('DefinitionId') == definition and not npc.get('dead')
                   and type(npc.get('Id')) is int and npc['Id'] > 0
                   and type(npc.get('X')) is int and type(npc.get('Y')) is int
                   and abs(npc['X']-player['X'])+abs(npc['Y']-player['Y']) <= maximum_distance]
        if len(matches) != 1:
            raise RouteError('A unique nearby transport NPC could not be verified.')
        return matches[0]['Id']

    @staticmethod
    def inventory_amount(state, item_id):
        inventory=state.get('inventory')
        if not isinstance(inventory,dict) or inventory.get('unsupported') or not isinstance(inventory.get('items'),list):
            raise TravelSupplyError('Ticket purchase requires a confirmed supported inventory.')
        entries=[item.get('Amount') for item in inventory['items'] if item.get('id')==item_id]
        if any(type(amount) is not int or amount<0 for amount in entries):
            raise TravelSupplyError('Ticket purchase inventory amounts are unverified.')
        return sum(entries)


    def buy_boat_tickets(self, required, boarding):
        if getattr(self,'ticket_purchase_uncertain',False):
            raise TravelSupplyError('Previous ticket purchase is unconfirmed; stopped without another purchase.')
        if boarding.get('map')!=19 or type(required) is not int or required<=0:
            raise TravelSupplyError('Automatic Boat Ticket purchase is supported only at Aeven Port.')
        if self.inventory_amount(boarding,747)>=required:return
        self.verify_maps({19,59})
        # These shop doorway, counter and exit coordinates were confirmed live.
        self.route([dict(op='walk',mapId=19,x=36,y=16,arrivalMap=59),
                    dict(op='walk',mapId=59,x=5,y=7,arrivalMap=59)])
        self.request(dict(op='close'))
        merchant=self.transport_npc(dict(npcDefinitionId=392),self.state(59),maximum_distance=12)
        if self.request(dict(op='shop',mapId=59,target=merchant)).get('status')!='received':
            raise TravelSupplyError('Port ticket shop was not confirmed; no ticket purchased.')
        self.buy_ticket_offer(required,747,59)
        self.request(dict(op='close'))
        self.route([dict(op='walk',mapId=59,x=5,y=12,arrivalMap=19),
                    dict(op='walk',mapId=19,x=boarding['player']['X'],y=boarding['player']['Y'],arrivalMap=19)])


    def buy_air_tickets(self, required, boarding):
        """Buy only the observed Airliner121 shortfall at the Aeven airport."""
        if getattr(self,'ticket_purchase_uncertain',False):
            raise TravelSupplyError('Previous ticket purchase is unconfirmed; stopped without another purchase.')
        if boarding.get('map')!=22 or type(required) is not int or required<=0:
            raise TravelSupplyError('Automatic Air Ticket purchase is supported only at Aeven Airport.')
        if self.inventory_amount(boarding,748)>=required:return
        self.verify_maps({22})
        self.route([dict(op='walk',mapId=22,x=28,y=20,arrivalMap=22)])
        self.request(dict(op='close'))
        merchant=self.transport_npc(dict(npcDefinitionId=383),self.state(22),maximum_distance=12)
        if self.request(dict(op='shop',mapId=22,target=merchant)).get('status')!='received':
            raise TravelSupplyError('Airport ticket shop was not confirmed; no ticket purchased.')
        self.buy_ticket_offer(required,748,22)
        self.request(dict(op='close'))
        self.route([dict(op='walk',mapId=22,x=boarding['player']['X'],
                         y=boarding['player']['Y'],arrivalMap=22)])


    def buy_ticket_offer(self, required, ticket_id, shop_map):
        """Shared exact-cash/inventory reconciliation; never replay a sent buy."""
        before=self.state(shop_map)
        shop=before.get('shop') or {}
        offers=[offer for offer in shop.get('purchases',[]) if offer.get('ItemId')==ticket_id]
        if len(offers)!=1:
            raise TravelSupplyError('A unique travel ticket purchase offer is required; no ticket purchased.')
        offer=offers[0]
        price,limit=offer.get('BuyPrice'),offer.get('Limit')
        missing=max(0,required-self.inventory_amount(before,ticket_id))
        if type(price) is not int or price<=0 or not offer.get('key') or type(limit) is not int or limit<0 or limit and missing>limit:
            raise TravelSupplyError('Travel ticket price, offer key or quantity limit is unverified; no ticket purchased.')
        total=price*missing
        cash=self.inventory_amount(before,1)
        if cash<total:
            raise InsufficientTravelFunds(f'Not enough Eons for {missing} travel ticket(s): need {total}, have {cash}. Travel stopped.')
        if missing:
            # Set before dispatch: an ambiguous write must never become a retry.
            self.ticket_purchase_uncertain=True
            try:
                result=self.request(dict(op='buy',mapId=shop_map,target=ticket_id,index=missing,key=offer['key']))
                after=self.state(shop_map)
            except (RouteError,OSError,queue.Empty) as error:
                raise TravelSupplyError('Travel ticket purchase outcome is unconfirmed; stopped without retrying.') from error
            if (result.get('status')!='confirmed'
                    or self.inventory_amount(after,ticket_id)!=self.inventory_amount(before,ticket_id)+missing
                    or self.inventory_amount(after,1)!=cash-total):
                raise TravelSupplyError('Travel ticket purchase did not reconcile ticket and Eon amounts; stopped without retrying.')
            self.ticket_purchase_uncertain=False
            self.report(dict(status='ticket-purchased',itemId=ticket_id,amount=missing,eonsSpent=total))


    def ferry_command(self, step, allow_supply=True):
        npc = (self.transport_npc(step, self.state(step['mapId']))
               if 'npcDefinitionId' in step else step['npc'])
        result=self.request(dict(op='transport',mapId=step['mapId'],target=npc))
        if result.get('status')!='received':raise RouteError('Transport listing was not received.')
        state=self.state(step['mapId'])
        transport=state.get('transport') or {}
        offered=transport.get('listing') or {}
        matches=[(i,o) for i,o in enumerate(offered.get('Options',[])) if o.get('Name')==step['name']]
        if len(matches)!=1 or not transport.get('key'):raise RouteError('Exact, unique destination was not offered.')
        index,option=matches[0]
        cost=option.get('Cost')
        if step.get('requireFree') and cost!=0:raise RouteError('Validated return requires a free destination; the offer changed.')
        if cost!=0:
            fields=option.get('Fields',[])
            service=fields[1] if len(fields)>1 else None
            ticket_id=(748 if offered.get('Mode')==2 and offered.get('Title')=='Aeven Airliner 121' and service==121 else
                       747 if offered.get('Mode')==1 and service in (101,104,106)
                       and offered.get('Title')==f'Aeven SeaLiner {service}' and offered.get('ServiceId')==service-100 else
                       749 if offered.get('Mode')==3 and service in (144,145,146)
                       and offered.get('Title')==f'Railroad {service}' and offered.get('ServiceId')==service-100 else None)
            if ticket_id is None or type(cost) is not int or cost<=0:
                raise RouteError('Ticketed destination requires a confirmed matching ticket; other paid travel is unsupported.')
            if self.inventory_amount(state,ticket_id)<cost:
                if ticket_id==747 and step['mapId']==19 and allow_supply:
                    self.buy_boat_tickets(cost,state)
                    # Shopping invalidates the old destination index and offer key.
                    return self.ferry_command(step,allow_supply=False)
                if ticket_id==748 and step['mapId']==22 and allow_supply:
                    self.buy_air_tickets(cost,state)
                    return self.ferry_command(step,allow_supply=False)
                raise TravelSupplyError('The required travel ticket is missing; no boarding attempted.')
        return dict(op='travel',mapId=step['mapId'],index=index,key=transport['key'])


    def approach_quest_npc(self, step):
        """Approach the observed NPC using shared terrain and native walking."""
        from .costs import CostModel, distance, ROOT
        state = self.state(step['mapId'])
        rows = self.request(dict(op='observe', section='landmarks')).get('changes')
        if not isinstance(rows, list):
            raise RouteError('Quest travel NPC observation is unavailable.')
        matches = [row for row in (rows or []) if row.get('Id') == step['npc']]
        if len(matches) != 1:
            raise RouteError('Quest travel NPC is not uniquely visible.')
        npc = matches[0]
        origin = (state['player']['X'], state['player']['Y'])
        if abs(origin[0]-npc['X']) + abs(origin[1]-npc['Y']) <= 1:
            return
        entry = CostModel(ROOT).metadata(step['mapId'])
        if entry is None:
            raise RouteError('Quest travel approach terrain is unavailable.')
        path, stat, metadata, _ = entry
        portals = {(p.x, p.y) for p in metadata.portals}
        candidates = []
        for dx, dy in ((0,1),(-1,0),(0,-1),(1,0)):
            point = (npc['X']+dx, npc['Y']+dy)
            if point in portals:
                continue
            cost = distance(str(path), stat.st_mtime_ns, stat.st_size, origin, point)
            if cost is not None:
                candidates.append((cost[0], point))
        if not candidates:
            raise RouteError('No reachable ordinary approach to the quest travel NPC.')
        _, point = min(candidates)
        result = self.request(dict(op='walk', mapId=step['mapId'], x=point[0], y=point[1]))
        if result.get('status') != 'arrived':
            raise RouteError('Quest travel NPC approach was not confirmed.')
        fresh = self.state(step['mapId'])['player']
        if abs(fresh['X']-npc['X']) + abs(fresh['Y']-npc['Y']) > 1:
            raise RouteError('Quest travel NPC remains out of reach.')

    def active_travel_refusals(self):
        now = time.monotonic()
        self.quest_travel_refusals = {key: value for key, value in
            getattr(self, 'quest_travel_refusals', {}).items() if value['retryAt'] > now}
        return self.quest_travel_refusals

    def quest_travel_command(self, step):
        """One fresh offered travel reply; never replay after an uncertain result."""
        source=step['mapId']
        refusal_key=(source,step['npc'],step['questId'])
        refusals=self.active_travel_refusals()
        if refusal_key in refusals:
            raise TransportDeferred(step, refusals[refusal_key]['message'])
        before=self.farm_state()
        before_limit=before.get('quest-limit')
        entries=(before.get('quests') or {}).get('Entries')
        if step.get('acceptChoices') and not isinstance(entries,list):
            raise RouteError('Quest travel acceptance requires a confirmed active journal; no reply sent.')
        if 'requiredActiveQuest' in step:
            if not any(q.get('QuestId')==step['requiredActiveQuest'] for q in (before.get('quests') or {}).get('Entries',[])):
                raise RouteError('Quest travel requires its configured active prerequisite.')
        else:
            if self.request(dict(op='quest-history',mapId=source)).get('status')!='received':
                raise RouteError('Completed travel prerequisite could not be checked.')
            history=self.request(dict(op='observe',section='quest-history')).get('changes') or {}
            if history.get('pending') or step['requiredQuest'] not in (history.get('questIds') or []):
                raise RouteError('Quest travel requires its configured completed prerequisite.')
        if 'npcDefinitionId' in step:
            step=dict(step,npc=self.transport_npc(step,self.state(source),maximum_distance=12))
        self.approach_quest_npc(step)
        self.request(dict(op='close'))
        opened=self.request(dict(op='talk',mapId=source,target=step['npc']))
        dialogue=(opened.get('changes') or {}).get('dialogue') or {}
        active=any(q.get('QuestId')==step['questId'] for q in (entries or []))
        sequence=list(step.get('acceptChoices',[])) if step.get('acceptChoices') and not active else [step['choiceText']]
        choices=[c for c in dialogue.get('Choices',[]) if c.get('Text')==sequence[0]]
        acknowledgement=step.get('acknowledge') and dialogue.get('Choices')==[] and bool(dialogue.get('Pages'))
        if opened.get('status')!='received' or not matches_quest(dialogue,step) or not (len(choices)==1 or acknowledgement) or not dialogue.get('key'):
            offered = [str(c.get('Text',''))[:90] for c in dialogue.get('Choices',[])[:8]]
            titles = [t.get('Id') for t in dialogue.get('Titles',[])[:8]]
            if dialogue.get('key'):
                self.request(dict(op='close', mapId=source))
            raise RouteError(f'The configured quest travel choice was not offered (quest {dialogue.get("QuestId")}, titles {titles}, choices {offered}).')
        command=dict(op='reply',mapId=source,key=dialogue['key'])
        if not acknowledgement:
            command['target']=choices[0]['Id']
            sequence.pop(0)
        else:sequence=[]
        result=self.request(command)
        if result.get('status') not in ('sent','stopped'):
            raise SessionRefreshRequired('Travel reply was not confirmed; reconcile the session without replay.')
        acknowledged={dialogue['key']}
        until=time.monotonic()+30
        while time.monotonic()<until:
            state=self.farm_state()
            limit=state.get('quest-limit')
            if limit and limit!=before_limit:
                message='Quest travel refused: '+str(limit.get('message') or limit.get('kind'))
                # Poll eligibility later; this is not a guessed server reset time.
                refusals[refusal_key]=dict(message=message,retryAt=time.monotonic()+900)
                self.quest_travel_refusals=refusals
                raise TransportDeferred(step, message)
            if state.get('ready'):
                if state['map']==step['arrivalMap']:
                    self.state(step['arrivalMap'])
                    if step.get('refreshAfterArrival'):
                        raise SessionRefreshRequired('Travel arrived, but its verified sleep scene still locks input; reconnect from the confirmed destination without replaying dialogue.')
                    return dict(status='stopped',detail='Map changed; observe before continuing.')
                if state['map']!=source:raise RouteError('Quest travel arrived on an unexpected map.')
                page=state.get('dialogue') or {}
                if page.get('key') and page['key'] not in acknowledged and matches_quest(page,step):
                    if sequence:
                        offered=[c for c in page.get('Choices',[]) if c.get('Text')==sequence[0]]
                        if len(offered)!=1:
                            raise RouteError('The next configured travel choice was not offered; no reply sent.')
                        command=dict(op='reply',mapId=source,key=page['key'],target=offered[0]['Id'])
                        sequence.pop(0)
                    elif step.get('acknowledge') and page.get('Pages') and page.get('Choices')==[]:
                        command=dict(op='reply',mapId=source,key=page['key'])
                    else:
                        raise RouteError('Unexpected travel dialogue; no reply sent.')
                    acknowledged.add(page['key'])
                    receipt=self.request(command)
                    if receipt.get('status') not in ('sent','stopped'):
                        raise SessionRefreshRequired('Travel acknowledgement is unconfirmed; reconcile without replay.')
            if self.cancelled.wait(.1):raise RequestCancelled('Stopped by user.')
        raise SessionRefreshRequired('Quest travel arrival was not confirmed; reconnect to reconcile location before further travel.')

    def seat_travel_command(self, step):
        """Use a published bed once; reconcile arrival without replaying the sit."""
        from .transition_intent import reconcile,record
        before=self.farm_state()
        reconcile(self,before)
        if not before.get('ready') or before.get('map')!=step['mapId']:
            raise RouteError('Travel seat requires its observed source map.')
        record(self,step,'pending')
        result=self.request(dict(op='sit',mapId=step['mapId'],x=step['x'],y=step['y']))
        if result.get('status') not in ('confirmed','stopped','unconfirmed'):
            if result.get('status')=='rejected':record(self,step,'rejected')
            raise RouteError('Travel seat was not accepted; no retry sent.')
        until=time.monotonic()+120
        while time.monotonic()<until:
            state=self.farm_state()
            if state.get('ready'):
                if state.get('map')==step['arrivalMap']:
                    self.state(step['arrivalMap'])
                    record(self,step,'confirmed')
                    return dict(status='stopped',detail='Map changed; observe before continuing.')
                if state.get('map')!=step['mapId']:
                    raise RouteError('Travel seat arrived on an unexpected map.')
            if self.cancelled.wait(.1):raise RequestCancelled('Stopped by user.')
        raise SessionRefreshRequired('Travel seat arrival is unconfirmed; reconnect to reconcile before further travel.')



    def use_travel_scroll(self, item_id):
        """Use one explicitly selected owned scroll; reconcile consumption and arrival."""
        state=self.farm_state()
        source=state['map']
        before=self.inventory_amount(state,item_id)
        rows=[i for i in state['inventory']['items'] if i.get('id')==item_id and i.get('Amount',0)>0 and i.get('key')]
        if len(rows)!=1:
            raise TravelSupplyError('One confirmed owned travel scroll stack is required.')
        self.request(dict(op='close'))
        result=self.request(dict(op='use-scroll',mapId=source,key=rows[0]['key']))
        fresh=self.farm_state()
        if result.get('status')=='rejected':
            raise TravelSupplyError(result.get('detail') or 'Travel scroll use was rejected; no replay.')
        if result.get('status')!='confirmed' or not fresh.get('ready') or fresh['map']==source or self.inventory_amount(fresh,item_id)!=before-1:
            raise SessionRefreshRequired('Travel scroll outcome is unconfirmed; reconcile inventory and location without replay.')
        self.state(fresh['map'])
        return fresh['map']
