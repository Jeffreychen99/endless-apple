import unittest
from playthrough.automation.routing.transport import TransportMixin
from playthrough.automation.routing.errors import RouteError


class TransportIdentityTests(unittest.TestCase):
    def setUp(self):
        self.step = dict(npc=33, npcDefinitionId=94)
        self.npc = dict(Id=69, DefinitionId=94, X=62, Y=14, dead=False)
        self.state = dict(player=dict(X=61, Y=14), nearby=dict(npcs=[self.npc]))

    def test_live_instance_replaces_historical_instance(self):
        self.assertEqual(69, TransportMixin.transport_npc(self.step, self.state))
        self.npc['Id'] = 106
        self.assertEqual(106, TransportMixin.transport_npc(self.step, self.state))

    def test_reused_old_id_with_wrong_definition_is_ignored(self):
        self.state['nearby']['npcs'].append(dict(self.npc, Id=33, DefinitionId=2))
        self.assertEqual(69, TransportMixin.transport_npc(self.step, self.state))

    def test_ambiguous_absent_dead_or_distant_service_is_rejected(self):
        for npcs in ([], [dict(self.npc, dead=True)], [dict(self.npc, X=80)],
                     [self.npc, dict(self.npc, Id=70)]):
            with self.subTest(npcs=npcs), self.assertRaises(RouteError):
                TransportMixin.transport_npc(self.step, dict(self.state, nearby=dict(npcs=npcs)))

    def test_legacy_binding_and_invalid_definition(self):
        self.assertEqual(33, TransportMixin.transport_npc(dict(npc=33), {}))
        with self.assertRaises(RouteError):
            TransportMixin.transport_npc(dict(npc=33, npcDefinitionId=True), self.state)

    def test_ferry_uses_fresh_instance_and_retains_exact_offer_check(self):
        from unittest.mock import Mock
        host = TransportMixin()
        state = dict(self.state, transport=dict(key='fresh-offer', listing=dict(
            Options=[dict(Name='Josand Port', Cost=0)])))
        host.state = Mock(return_value=state)
        host.request = Mock(return_value=dict(status='received'))
        step = dict(self.step, mapId=19, name='Josand Port')
        self.assertEqual(dict(op='travel', mapId=19, index=0, key='fresh-offer'), host.ferry_command(step))
        host.request.assert_called_once_with(dict(op='transport', mapId=19, target=69))
        with self.assertRaises(RouteError):
            host.ferry_command(dict(step, name='Unverified destination'))

    def test_definition_is_validated_before_launch(self):
        from playthrough.automation.routing.planning import validate
        step = dict(op='ferry', mapId=19, arrivalMap=101, npc=33, name='Josand Port')
        validate([dict(step, npcDefinitionId=94)])
        for invalid in (True, 0, -1, '94'):
            with self.subTest(value=invalid), self.assertRaises(RouteError):
                validate([dict(step, npcDefinitionId=invalid)])


if __name__ == '__main__':
    unittest.main()
