"""Replan only settled refused walks, never an unsettled action or a ferry."""
import unittest
from pathlib import Path
from unittest.mock import Mock,patch


from playthrough.automation.routing import router


class RouteRefusalTests(unittest.TestCase):
    def host(self,settled=True,pending=False):
        h=object.__new__(router.Host);h.recover_blocked_walks=True;h.cancelled=Mock();h.cancelled.is_set.return_value=False
        origin=dict(ready=True,map=288,player=dict(X=14,Y=36,Hp=480),pending=dict(MovePending=pending))
        h.state=Mock(side_effect=[origin,origin,dict(map=288,player=dict(X=3,Y=20,Hp=480))])
        h.request=Mock(side_effect=[dict(status='blocked',reasonCode='position-refused',changes=dict(movement=dict(settled=settled,mapId=288,x=14,y=36))),dict(status='arrived')])
        return h

    def test_confirmed_refusal_replans_without_fixed_wait(self):
        h=self.host()
        with patch.object(router,'emit'):h.route([dict(op='walk',mapId=288,x=3,y=20,arrivalMap=288)])
        self.assertEqual(h.request.call_count,2);h.cancelled.wait.assert_not_called()

    def test_unsettled_or_pending_movement_is_not_replayed(self):
        for settled,pending in ((False,False),(True,True)):
            h=self.host(settled,pending)
            with self.subTest(settled=settled,pending=pending),self.assertRaises(router.RouteError):h.route([dict(op='walk',mapId=288,x=3,y=20,arrivalMap=288)])
            self.assertEqual(h.request.call_count,1)

    def test_transport_does_not_inherit_walk_retry(self):
        h=self.host();h.ferry_command=Mock(return_value=dict(op='travel'))
        with self.assertRaises(router.RouteError):h.route([dict(op='ferry',mapId=288,npc=1,name='Fixture',arrivalMap=391)])
        self.assertEqual(h.request.call_count,1)
