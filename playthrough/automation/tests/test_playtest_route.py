from pathlib import Path
import unittest
from unittest.mock import patch

from playthrough.automation.routing import router as r


class Fake(r.Host):
    def __init__(self, states, results):
        self.states = iter(states)
        self.results = iter(results)
        self.sent = []

    def state(self, expected):
        state = next(self.states)
        if state['map'] != expected:
            raise r.RouteError('Unexpected map')
        return state

    def request(self, command, timeout=150):
        self.sent.append(command)
        return next(self.results)


def state(map_id, transport=None, tickets=0, boat_tickets=0):
    return {'map': map_id, 'player': {'X': 2, 'Y': 3, 'Hp': 300}, 'transport': transport,
            'inventory': {'items': [{'id': 748, 'Amount': tickets}, {'id': 747, 'Amount': boat_tickets}]}}


class Tests(unittest.TestCase):
    def test_seated_departure_confirms_standing_before_moving(self):
        seated=state(1);seated['player']['Sitting']=True
        standing=state(1);standing['player']['Sitting']=False
        arrived=state(1);arrived['player'].update(X=4,Sitting=False)
        host=Fake([seated,standing,arrived],[dict(status='confirmed'),dict(status='arrived')])
        host.route([dict(op='walk',mapId=1,arrivalMap=1,x=4,y=3)])
        self.assertEqual(host.sent,[dict(op='stand',mapId=1),dict(op='walk',mapId=1,x=4,y=3)])

    def test_uncertain_stand_never_dispatches_or_replays_walk(self):
        seated=state(1);seated['player']['Sitting']=True
        host=Fake([seated],[dict(status='unconfirmed')])
        with self.assertRaisesRegex(r.RouteError,'no walk dispatched'):
            host.route([dict(op='walk',mapId=1,arrivalMap=1,x=4,y=3)])
        self.assertEqual(host.sent,[dict(op='stand',mapId=1)])

    def test_standing_reply_requires_fresh_posture_confirmation(self):
        seated=state(1);seated['player']['Sitting']=True
        host=Fake([seated,seated],[dict(status='confirmed')])
        with self.assertRaisesRegex(r.RouteError,'not observed'):
            host.route([dict(op='walk',mapId=1,arrivalMap=1,x=4,y=3)])
        self.assertEqual(host.sent,[dict(op='stand',mapId=1)])

    def test_discontinuous_route_rejected_before_actions(self):
        with self.assertRaises(r.RouteError):
            r.validate([{'op':'walk','mapId':1,'arrivalMap':2,'x':0,'y':0},
                        {'op':'walk','mapId':3,'arrivalMap':3,'x':0,'y':0}])

    def test_unexpected_transition_stops_next_step(self):
        host = Fake([state(1),state(99)], [{'status':'stopped','detail':'Map changed; observe before continuing.'}])
        with self.assertRaises(r.RouteError):
            host.route([{'op':'walk','mapId':1,'arrivalMap':2,'x':4,'y':3},
                        {'op':'walk','mapId':2,'arrivalMap':2,'x':2,'y':3}])
        self.assertEqual(len(host.sent), 1)

    def test_opt_in_blocked_walk_replans_after_fresh_settled_observation(self):
        from unittest.mock import Mock
        host=Fake([state(19),state(19),state(19)],
                  [dict(status='blocked',reasonCode='route-unreachable'),dict(status='arrived')])
        host.recover_blocked_walks=True
        host.cancelled=Mock()
        host.cancelled.wait.return_value=False
        host.route([dict(op='walk',mapId=19,arrivalMap=19,x=2,y=3)])
        self.assertEqual(len(host.sent),2)
        host.cancelled.wait.assert_called_once_with(2)

    def test_opt_in_never_replans_an_unsettled_walk(self):
        from unittest.mock import Mock
        blocked=state(19);blocked['pending']=dict(MovePending=True)
        host=Fake([state(19),blocked],[dict(status='blocked',reasonCode='route-unreachable')])
        host.recover_blocked_walks=True;host.cancelled=Mock()
        with self.assertRaises(r.RouteError):host.route([dict(op='walk',mapId=19,arrivalMap=19,x=2,y=3)])
        self.assertEqual(len(host.sent),1)
        host.cancelled.wait.assert_not_called()

    def test_failed_walk_not_retried(self):
        host = Fake([state(1)], [{'status':'unconfirmed','detail':'timeout'}])
        with self.assertRaises(r.RouteError):
            host.route([{'op':'walk','mapId':1,'arrivalMap':1,'x':2,'y':3}])
        self.assertEqual(len(host.sent), 1)

    def test_explicit_same_map_gate_confirms_scene_transition(self):
        host = Fake([state(165),state(165)],
                    [{'status':'stopped','detail':'Map changed; observe before continuing.'}])
        host.route([dict(op='walk',mapId=165,arrivalMap=165,x=49,y=34,expectTransition=True)])
        self.assertEqual(host.sent, [dict(op='walk',mapId=165,x=49,y=34)])

    def test_train_selects_only_observed_matching_ticket_service(self):
        listing={'key':'fresh','listing':dict(Mode=3,ServiceId=44,Title='Railroad 144',Options=[dict(Name='Hallodale Station',Fields=[14,144,3,16,701,13,36,1],Cost=1)])}
        current=state(44,listing);current['inventory']['items'].append(dict(id=749,Amount=1))
        host=Fake([current],[dict(status='received')])
        self.assertEqual(host.ferry_command(dict(mapId=44,npc=1,name='Hallodale Station')),dict(op='travel',mapId=44,index=0,key='fresh'))
        for changes in [dict(Title='Unknown Railroad'),dict(ServiceId=45),dict(Mode=2)]:
            bad=dict(listing,listing=dict(listing['listing'],**changes));current=state(44,bad);current['inventory']['items'].append(dict(id=749,Amount=1))
            with self.subTest(changes=changes),self.assertRaises(r.RouteError):
                Fake([current],[dict(status='received')]).ferry_command(dict(mapId=44,npc=1,name='Hallodale Station'))
        with self.assertRaises(r.TravelSupplyError):
            Fake([state(44,listing)],[dict(status='received')]).ferry_command(dict(mapId=44,npc=1,name='Hallodale Station'))

    def test_ferry_uses_fresh_name_index_and_key(self):
        listing = {'key':'fresh','listing':{'Options':[{'Name':'Other','Cost':0},{'Name':'Port Shadows','Cost':0}]}}
        host = Fake([state(19),state(19,listing),state(104)],
                    [{'status':'received'},{'status':'stopped','detail':'Map changed; observe before continuing.'}])
        host.route([{'op':'ferry','mapId':19,'arrivalMap':104,'npc':35,'name':'Port Shadows'}])
        self.assertEqual(host.sent[1], {'op':'travel','mapId':19,'index':1,'key':'fresh'})

    def test_paid_ferry_never_selected(self):
        listing = {'key':'fresh','listing':{'Options':[{'Name':'Port Shadows','Cost':1}]}}
        host = Fake([state(19),state(19,listing)], [{'status':'received'}])
        with self.assertRaises(r.RouteError):
            host.route([{'op':'ferry','mapId':19,'arrivalMap':104,'npc':35,'name':'Port Shadows'}])
        self.assertEqual(len(host.sent), 1)

    def test_free_only_itinerary_rejects_a_changed_ticket_price(self):
        listing={'key':'fresh','listing':{'Mode':2,'Title':'Aeven Airliner 121',
                 'Options':[{'Name':'Aeven Airdock','Cost':1,'Fields':[1,121]}]}}
        host=Fake([state(151),state(151,listing,1)],[{'status':'received'}])
        with self.assertRaisesRegex(r.RouteError,'requires a free destination'):
            host.route([dict(op='ferry',mapId=151,arrivalMap=121,npc=1,
                             name='Aeven Airdock',requireFree=True)])
        self.assertEqual([c['op'] for c in host.sent],['transport'])

    def test_verified_airliner_requires_observed_ticket(self):
        listing = {'key':'fresh','listing':{'Mode':2,'Title':'Aeven Airliner 121',
            'Options':[{'Name':'Snowlandia Airdock','Cost':1,'Fields':[8,121,19,15,250,42,24,1]}]}}
        for tickets in (0, 1):
            host = Fake([state(22),state(22,listing,tickets),state(121)] if tickets else
                        [state(22),state(22,listing,tickets)],
                        [{'status':'received'},{'status':'stopped','detail':'Map changed; observe before continuing.'}] if tickets else
                        [{'status':'received'}])
            step = {'op':'ferry','mapId':22,'arrivalMap':121,'npc':2,'name':'Snowlandia Airdock'}
            if tickets:
                host.route([step])
                self.assertEqual(host.sent[1], {'op':'travel','mapId':22,'index':0,'key':'fresh'})
            else:
                with patch.object(host,'buy_air_tickets',side_effect=r.InsufficientTravelFunds('fixture')) as supply:
                    with self.assertRaises(r.InsufficientTravelFunds):host.route([step])
                supply.assert_called_once()
                self.assertEqual(len(host.sent), 1)

    def test_verified_sealiner_requires_observed_boat_ticket(self):
        listing = {'key':'fresh','listing':{'ServiceId':6,'Mode':1,'Title':'Aeven SeaLiner 106',
            'Options':[{'Name':'Wacku Wilds Port','Cost':1,'Fields':[11,106,18,15,316,46,42,1]}]}}
        step = {'op':'ferry','mapId':19,'arrivalMap':106,'npc':34,'name':'Wacku Wilds Port'}
        for tickets in (0, 1):
            host = Fake([state(19),state(19,listing,boat_tickets=tickets),state(106)] if tickets else
                        [state(19),state(19,listing,boat_tickets=tickets)],
                        [{'status':'received'},{'status':'stopped','detail':'Map changed; observe before continuing.'}] if tickets else
                        [{'status':'received'}])
            if tickets:
                host.route([step])
                self.assertEqual(host.sent[1], {'op':'travel','mapId':19,'index':0,'key':'fresh'})
            else:
                with patch.object(host,'buy_boat_tickets',side_effect=r.InsufficientTravelFunds('fixture')) as supply:
                    with self.assertRaises(r.InsufficientTravelFunds):host.route([step])
                supply.assert_called_once()
                self.assertEqual(len(host.sent),1)

    def test_verified_josand_sealiner_requires_observed_boat_ticket(self):
        listing = {'key':'fresh','listing':{'ServiceId':1,'Mode':1,'Title':'Aeven SeaLiner 101',
            'Options':[{'Name':'Josand Port','Cost':1,'Fields':[10,101,22,15,287,28,41,1]}]}}
        host = Fake([state(19),state(19,listing,boat_tickets=1),state(101)],
                    [{'status':'received'},{'status':'stopped','detail':'Map changed; observe before continuing.'}])
        host.route([{'op':'ferry','mapId':19,'arrivalMap':101,'npc':33,'name':'Josand Port'}])
        self.assertEqual(host.sent[1], {'op':'travel','mapId':19,'index':0,'key':'fresh'})


class TicketHost(r.Host):
    """Execute nested shop walks and ferry commands against synthetic server state."""
    def __init__(self, cash=200, tickets=0, cost=1):
        self.map=19;self.x=42;self.y=52;self.cash=cash;self.tickets=tickets
        self.cost=cost;self.sent=[];self.listings=0
        self.price=120;self.limit=10;self.buy_status='confirmed';self.reconcile=True
        self.offer_key='shop-current';self.unsupported=False;self.fail_buy=False

    def state(self, expected):
        self.assert_map(expected)
        return dict(map=self.map,player=dict(X=self.x,Y=self.y,Hp=430,MaxHp=430),
                    nearby=dict(npcs=[dict(Id=12,DefinitionId=392,X=5,Y=4,dead=False)] if self.map==59 else []),
                    inventory=dict(unsupported=self.unsupported,items=[dict(id=1,Amount=self.cash),dict(id=747,Amount=self.tickets)]),
                    shop=dict(purchases=[dict(ItemId=747,BuyPrice=self.price,Limit=self.limit,key=self.offer_key)]),
                    transport=dict(key=f'listing-{self.listings}',listing=dict(Mode=1,Title='Aeven SeaLiner 104',ServiceId=4,
                        Options=[dict(Name='Port Of Shadows',Cost=self.cost,Fields=[1,104])])) )

    def assert_map(self, expected):
        if self.map!=expected:raise r.RouteError(f'Expected {expected}, actual {self.map}')

    def request(self, command, timeout=150):
        self.sent.append(dict(command));op=command['op']
        if op=='walk':
            self.assert_map(command['mapId']);self.x=command['x'];self.y=command['y']
            destination={ (19,36,16):59,(59,5,12):19 }.get((self.map,self.x,self.y),self.map)
            crossing=destination!=self.map;self.map=destination
            return dict(status='stopped',detail='Map changed; observe before continuing.') if crossing else dict(status='arrived')
        if op=='transport':self.listings+=1;return dict(status='received')
        if op=='shop':return dict(status='received')
        if op=='close':return dict(status='closed')
        if op=='buy':
            if self.fail_buy:raise r.ResponseTimeout('Synthetic connection loss')
            if self.reconcile:self.cash-=self.price*command['index'];self.tickets+=command['index']
            return dict(status=self.buy_status)
        if op=='travel':
            if command['key']!=f'listing-{self.listings}':raise AssertionError('Stale ferry key')
            self.tickets-=self.cost;self.map=104
            return dict(status='stopped',detail='Map changed; observe before continuing.')
        raise AssertionError(command)


class BoatTicketTests(unittest.TestCase):
    step=dict(op='ferry',mapId=19,arrivalMap=104,npc=35,name='Port Of Shadows')

    def setUp(self):
        self.maps=patch.object(r,'verify_travel_maps');self.verify=self.maps.start();self.addCleanup(self.maps.stop)
        self.quiet=patch.object(r,'emit');self.quiet.start();self.addCleanup(self.quiet.stop)

    def test_missing_ticket_bought_and_boarded_with_fresh_offer(self):
        host=TicketHost();host.route([self.step])
        self.assertEqual((host.map,host.cash,host.tickets),(104,80,0))
        buys=[c for c in host.sent if c['op']=='buy']
        self.assertEqual(buys,[dict(op='buy',mapId=59,target=747,index=1,key='shop-current')])
        self.assertEqual([c['target'] for c in host.sent if c['op']=='shop'],[12])
        self.assertEqual(host.listings,2)
        self.assertEqual([c for c in host.sent if c['op']=='travel'][0]['key'],'listing-2')
        self.verify.assert_called_once_with({19,59})

    def test_owned_ticket_does_not_visit_shop(self):
        host=TicketHost(tickets=2);host.route([self.step])
        self.assertEqual((host.cash,host.tickets),(200,1))
        self.assertEqual([c['op'] for c in host.sent],['transport','travel'])
        self.verify.assert_not_called()

    def test_only_shortfall_bought_and_exact_cash_is_enough(self):
        host=TicketHost(cash=120,tickets=1,cost=2);host.route([self.step])
        self.assertEqual((host.cash,host.tickets),(0,0))
        self.assertEqual([c['index'] for c in host.sent if c['op']=='buy'],[1])

    def test_insufficient_eons_stops_without_buy_or_boarding(self):
        host=TicketHost(cash=119)
        with self.assertRaisesRegex(r.InsufficientTravelFunds,'need 120, have 119'):host.route([self.step])
        self.assertEqual(host.map,59)
        self.assertFalse(any(c['op'] in ('buy','travel') for c in host.sent))

    def test_bad_offer_and_quantity_limit_do_not_spend(self):
        for changes in (dict(price=0),dict(price=None),dict(limit=1,cost=2,cash=500),dict(offer_key=None),dict(unsupported=True)):
            host=TicketHost()
            for key,value in changes.items():setattr(host,key,value)
            with self.subTest(changes=changes),self.assertRaises(r.TravelSupplyError):host.route([self.step])
            self.assertFalse(any(c['op'] in ('buy','travel') for c in host.sent))

    def test_purchase_must_confirm_and_reconcile_before_boarding(self):
        for changes in (dict(buy_status='unconfirmed'),dict(reconcile=False),dict(fail_buy=True)):
            host=TicketHost()
            for key,value in changes.items():setattr(host,key,value)
            boarding=host.state(19)
            with self.subTest(changes=changes),self.assertRaises(r.TravelSupplyError):host.route([self.step])
            self.assertFalse(any(c['op']=='travel' for c in host.sent))
            with self.assertRaisesRegex(r.TravelSupplyError,'Previous ticket purchase'):host.buy_boat_tickets(1,boarding)
            self.assertEqual(sum(c['op']=='buy' for c in host.sent),1)

    def test_changed_map_prevents_shop_detour(self):
        self.verify.side_effect=r.RouteError('Map changed')
        host=TicketHost()
        with self.assertRaisesRegex(r.RouteError,'Map changed'):host.route([self.step])
        self.assertEqual([c['op'] for c in host.sent],['transport'])

    def test_free_ferry_needs_no_ticket_or_purchase(self):
        host=TicketHost(cash=0,cost=0);host.route([self.step])
        self.assertEqual([c['op'] for c in host.sent],['transport','travel'])


class AirTicketHost(TicketHost):
    def __init__(self, **kwargs):
        super().__init__(**kwargs)
        self.map=22;self.x=38;self.y=14;self.price=140

    def state(self, expected):
        self.assert_map(expected)
        return dict(map=self.map,player=dict(X=self.x,Y=self.y,Hp=500,MaxHp=500),
                    nearby=dict(npcs=[dict(Id=8,DefinitionId=383,X=28,Y=17,dead=False)]),
                    inventory=dict(unsupported=self.unsupported,items=[dict(id=1,Amount=self.cash),dict(id=748,Amount=self.tickets)]),
                    shop=dict(purchases=[dict(ItemId=748,BuyPrice=self.price,Limit=self.limit,key=self.offer_key)]),
                    transport=dict(key=f'listing-{self.listings}',listing=dict(Mode=2,Title='Aeven Airliner 121',ServiceId=21,
                        Options=[dict(Name='Skyworld Airdock',Cost=self.cost,Fields=[3,121,19,15,151,39,15,1])])) )

    def request(self, command, timeout=150):
        if command['op']=='walk':
            self.sent.append(dict(command));self.assert_map(command['mapId'])
            self.x=command['x'];self.y=command['y'];return dict(status='arrived')
        if command['op']=='travel':
            self.sent.append(dict(command))
            if command['key']!=f'listing-{self.listings}':raise AssertionError('Stale airline key')
            self.tickets-=self.cost;self.map=121
            return dict(status='stopped',detail='Map changed; observe before continuing.')
        return super().request(command,timeout)


class AirTicketTests(unittest.TestCase):
    step=dict(op='ferry',mapId=22,arrivalMap=121,npc=2,name='Skyworld Airdock')

    def setUp(self):
        self.maps=patch.object(r,'verify_travel_maps');self.verify=self.maps.start();self.addCleanup(self.maps.stop)
        self.quiet=patch.object(r,'emit');self.quiet.start();self.addCleanup(self.quiet.stop)

    def test_missing_air_ticket_purchased_with_fresh_boarding_key(self):
        host=AirTicketHost(cash=140);host.route([self.step])
        self.assertEqual((host.map,host.cash,host.tickets),(121,0,0))
        self.assertEqual([c for c in host.sent if c['op']=='buy'],[dict(op='buy',mapId=22,target=748,index=1,key='shop-current')])
        self.assertEqual([c['target'] for c in host.sent if c['op']=='shop'],[8])
        self.assertEqual(host.listings,2)
        self.assertEqual([c['key'] for c in host.sent if c['op']=='travel'],['listing-2'])
        self.verify.assert_called_once_with({22})

    def test_owned_air_tickets_skip_shop_and_only_shortfall_is_bought(self):
        host=AirTicketHost(tickets=2);host.route([self.step])
        self.assertEqual((host.tickets,host.cash),(1,200))
        self.assertEqual([c['op'] for c in host.sent],['transport','travel'])
        host=AirTicketHost(cash=140,tickets=1,cost=2);host.route([self.step])
        self.assertEqual((host.tickets,host.cash),(0,0))
        self.assertEqual([c['index'] for c in host.sent if c['op']=='buy'],[1])

    def test_air_ticket_short_cash_or_invalid_offer_never_boards(self):
        for changes in [dict(cash=139),dict(price=0),dict(offer_key=None),dict(unsupported=True)]:
            host=AirTicketHost()
            for k,v in changes.items():setattr(host,k,v)
            with self.subTest(changes=changes),self.assertRaises(r.TravelSupplyError):host.route([self.step])
            self.assertFalse(any(c['op'] in ('buy','travel') for c in host.sent))

    def test_uncertain_air_purchase_blocks_replay(self):
        for changes in [dict(buy_status='unconfirmed'),dict(reconcile=False),dict(fail_buy=True)]:
            host=AirTicketHost()
            for k,v in changes.items():setattr(host,k,v)
            before=host.state(22)
            with self.subTest(changes=changes),self.assertRaises(r.TravelSupplyError):host.route([self.step])
            with self.assertRaisesRegex(r.TravelSupplyError,'Previous ticket purchase'):host.buy_air_tickets(1,before)
            self.assertEqual(sum(c['op']=='buy' for c in host.sent),1)
            self.assertFalse(any(c['op']=='travel' for c in host.sent))

    def test_air_purchase_not_supported_from_other_map(self):
        host=AirTicketHost()
        with self.assertRaises(r.TravelSupplyError):host.buy_air_tickets(1,dict(map=151))
        self.assertEqual(host.sent,[])


if __name__ == '__main__':
    unittest.main()
