import json
import tempfile
import unittest
from pathlib import Path
from unittest.mock import Mock

from playthrough.automation.farming.hall_supplies import quantity, restock
from playthrough.automation.farming.potions import restore
from playthrough.automation.routing.errors import TravelSupplyError


class HallSuppliesTests(unittest.TestCase):
    offer = dict(ItemId=143, BuyPrice=250, Limit=0, unitWeight=0, key='offer')

    def state(self, count, cash):
        return dict(map=15, inventory=dict(Weight=20, WeightConfirmed=True, Capacity=30, items=[dict(id=143, Amount=count)]),
                    bank=dict(cash=cash), shop=dict(purchases=[self.offer]))

    def test_finish_delay_requires_progress_and_an_isolated_target_with_health_in_reserve(self):
        from types import SimpleNamespace
        from playthrough.automation.farming.combat import can_finish_before_potion
        farmer = SimpleNamespace(profile=dict(finishBeforePotionPercent=15,combatPosition=dict(x=4,y=4)),
            clock=lambda:100,health_limits=lambda:dict(start=460),observed_largest_hit=70,host=Mock())
        target=dict(Id=27,DefinitionId=838,X=4,Y=5,HealthPercent=14,aggressive=True)
        state=dict(map=1178,scene=1,player=dict(X=4,Y=4,Hp=711,MaxHp=920),nearby=dict(npcs=[target]))
        check=lambda:can_finish_before_potion(farmer,state,target)
        self.assertTrue(check())
        self.assertFalse(check())
        target["HealthPercent"]=6
        state["nearby"]["npcs"].append(dict(Id=28,X=6,Y=4,aggressive=True))
        self.assertFalse(check())
        state["nearby"]["npcs"].pop()
        state["player"]["Hp"]=650
        self.assertFalse(check())
        state["player"]["Hp"]=711
        self.assertTrue(check())
        farmer.clock=lambda:104
        target["HealthPercent"]=1
        self.assertFalse(check())

    def test_purchase_caps(self):
        state = self.state(250, 500000)
        self.assertEqual(quantity(state, 1000, self.offer), 750)
        self.assertEqual(quantity(state, 1000, dict(self.offer, unitWeight=2)), 4)
        self.assertEqual(quantity(state, 1000, dict(self.offer, Limit=5)), 5)
        self.assertEqual(quantity(self.state(0, 3850), 1000, self.offer), 1)

    def test_top_up_confirms_cash_and_quantity_then_stops_on_budget(self):
        with tempfile.TemporaryDirectory() as tmp:
            receipt = Path(tmp) / 'purchase.json'
            host = Mock()
            before, after = self.state(2, 4600), self.state(6, 3600)
            host.farm_state.return_value = before
            host.state.side_effect = [before, after, after]
            host.request.side_effect = [dict(changes=dict(npcs=[dict(DefinitionId=21, Id=9)])),
                                        dict(status='received'), dict(status='confirmed'), {}]
            restock(host, 1000, receipt)
            self.assertEqual(host.request.call_args_list[2].args[0]['index'], 4)
            self.assertEqual(json.loads(receipt.read_text())['status'], 'confirmed')

    def test_uncertain_purchase_blocks_repeat(self):
        with tempfile.TemporaryDirectory() as tmp:
            receipt = Path(tmp) / 'purchase.json'
            receipt.write_text(json.dumps(dict(status='pending', after=20, cashAfter=4500)))
            host = Mock()
            host.farm_state.return_value = self.state(15, 4500)
            with self.assertRaises(TravelSupplyError):
                restock(host, 1000, receipt)
            host.request.assert_not_called()

    def test_hall_recovery_never_uses_combat_stock(self):
        farmer = Mock(profile=dict(combatPotionStock=1000, healingPotion=dict(itemId=143, restoreHp=200)))
        self.assertIsNone(restore(farmer, dict(), 890))
        farmer.host.request.assert_not_called()

    def test_only_a_live_engaged_primary_can_trigger_a_between_batch_heal(self):
        from playthrough.automation.farming.combat import fight
        from unittest.mock import patch
        profile = dict(combatPotionStock=1000, monsterDefinitionId=886, mapId=666,
                       healingPotion=dict(itemId=143, restoreHp=200))
        farmer = Mock(profile=profile, primary_monsters={886: "Banshee"}, easy_monsters={}, blocked_targets={})
        farmer.state.return_value = {"map": 666, "player": {"MaxHp": 890}}
        target = dict(Id=7, DefinitionId=886)
        base = dict(attacks=3, targetId=7, definitionId=886, targetDead=False, hp=650, maxHp=890)
        for change, expected in [({}, True), ({"attacks": 0}, False), ({"targetId": 8}, False),
                                 ({"targetDead": True}, False), ({"hp": 850}, False)]:
            farmer.action.return_value = dict(status="approached", changes=dict(combat=dict(base, **change)))
            with patch("playthrough.automation.farming.potions.restore_owned") as heal:
                fight.__wrapped__(farmer, target)
                self.assertEqual(heal.called, expected)
                self.assertEqual(farmer.action.call_args.kwargs["attackBatchSize"], 3)

    def test_confirmed_empty_bag_uses_normal_stationary_batches(self):
        from playthrough.automation.farming.combat import fight
        from unittest.mock import patch
        target = dict(Id=9, DefinitionId=838)
        policy = dict(itemId=143, restoreHp=200)
        profile = dict(cornerMelee=True, useOwnedCombatPotions=True, monsterDefinitionId=838,
                       mapId=1178, healingPotion=policy)
        farmer = Mock(profile=profile, kite=False, primary_monsters={838:"Bogoman"}, easy_monsters={}, blocked_targets={})
        farmer.action.return_value = dict(status="approached", changes=dict(combat=dict(
            attacks=12, targetId=9, definitionId=838, targetDead=False, hp=700, maxHp=920)))
        farmer.state.return_value = dict(map=1178, player=dict(MaxHp=920))
        for bag,pending,check in ((dict(items=[]),False,False), (dict(items=[]),True,True),
                                  (dict(unsupported=True),False,True), (dict(items=[dict(id=143,Amount=1)]),False,True)):
            with self.subTest(bag=bag,pending=pending), patch("playthrough.automation.farming.corners.prepare",return_value=dict(holdPosition=True)), patch("playthrough.automation.farming.combat.potion_pending",return_value=pending), patch("playthrough.automation.farming.potions.restore_owned") as heal:
                fight.__wrapped__(farmer,target,snapshot=dict(map=1178,inventory=bag))
                self.assertEqual(farmer.action.call_args.kwargs['attackBatchSize'],12)
                self.assertEqual("healAtMissingHp" in farmer.action.call_args.kwargs,check)
                self.assertEqual(heal.called,check)

    def test_potion_free_melee_hold_ignores_owned_bottles_after_health_loss(self):
        from playthrough.automation.farming.combat import fight
        from unittest.mock import patch
        farmer=Mock(profile=dict(mapId=1178,monsterDefinitionId=838,fixedCornerPull=True,cornerMelee=True),
                    kite=False,primary_monsters={838:"Bogoman"},easy_monsters={},blocked_targets={})
        farmer.action.return_value=dict(status="approached",changes=dict(combat=dict(
            attacks=12,targetId=9,definitionId=838,targetDead=False,hp=600,maxHp=920)))
        with patch("playthrough.automation.farming.corners.prepare",return_value=dict(holdPosition=True)), patch(
                "playthrough.automation.farming.potions.restore_owned") as heal:
            fight.__wrapped__(farmer,dict(Id=9,DefinitionId=838),
                              snapshot=dict(map=1178,inventory=dict(items=[dict(id=143,Amount=12)])))
            self.assertEqual(farmer.action.call_args.kwargs["attackBatchSize"],12)
            self.assertNotIn("healAtMissingHp",farmer.action.call_args.kwargs)
            heal.assert_not_called()

    def test_owned_bogoman_potions_use_verified_combat_without_a_shopping_target(self):
        from playthrough.automation.farming.combat import fight
        from unittest.mock import patch
        target = dict(Id=9, DefinitionId=838)
        profile = dict(cornerMelee=True, useOwnedCombatPotions=True, monsterDefinitionId=838, mapId=1178,
                       healingPotion=dict(itemId=143, restoreHp=200))
        farmer = Mock(profile=profile, primary_monsters={838: "Bogoman"}, easy_monsters={}, blocked_targets={})
        farmer.action.return_value = dict(status="approached", changes=dict(combat=dict(
            attacks=3, targetId=9, definitionId=838, targetDead=False, hp=680, maxHp=920)))
        farmer.kite = False
        farmer.state.return_value = dict(map=1178, player=dict(MaxHp=920))
        with patch("playthrough.automation.farming.corners.prepare",return_value=dict(x=31,y=9,holdPosition=True)), patch("playthrough.automation.farming.potions.restore_owned") as heal:
            fight.__wrapped__(farmer, target)
            self.assertEqual(heal.call_args.kwargs["combat_target"], target)
            self.assertEqual(farmer.action.call_args.kwargs["attackBatchSize"],12)
            self.assertEqual(farmer.action.call_args.kwargs["healAtMissingHp"],200)
