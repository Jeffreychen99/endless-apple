"""Bow range is independent of optional damage-avoidance kiting."""
import copy
import time
import unittest
from types import SimpleNamespace
from unittest.mock import Mock, patch
from playthrough.automation.farming.dispatch import apply_action_health
from playthrough.automation.farming import session
from playthrough.automation.common.preflight import inspect_target
from playthrough.automation.tests.test_farm_loadout import snapshot
from playthrough.automation.tests.test_farm import f, Host, profile

class RangedModeTests(unittest.TestCase):
    def test_bow_attacks_keep_two_tile_range_without_kite(self):
        farmer=SimpleNamespace(profile={"combatMode":"ranged"},kite=False,last_snapshot=snapshot(1117))
        command={"op":"fight"}
        apply_action_health(farmer,command)
        self.assertEqual(command,{"op":"fight","attackRange":2,"kite":False})

    def test_kiting_and_melee_remain_distinct(self):
        for mode,kite,wanted in (("kite",True,True),("melee",False,None)):
            command={"op":"fight"}
            apply_action_health(SimpleNamespace(profile={"combatMode":mode},kite=kite,last_snapshot=snapshot(1123)),command)
            self.assertEqual(command.get("kite"),wanted)
            self.assertEqual(command.get("attackRange"),3 if kite else None)

    def test_target_selection_does_not_require_safe_kite_positions(self):
        p=profile();p["combatMode"]="ranged"
        host=Host();farmer=f.Farmer(host,p,60);farmer.kite=False
        farmer.primary_target()
        self.assertFalse(host.sent[-1]["kite"])
        self.assertFalse(host.sent[-1]["nearestRangedTarget"])

    def test_ranged_startup_prepares_bow_but_disables_farmer_kiting(self):
        options=SimpleNamespace(minutes=0,profile=None,monster="Rooster",dashboard=None,
                                run_log=None,release_session_lock=None,port=0,kite=False)
        runner=session.SessionRunner(options,dict(status="selected",mapId=680,
                  monsterDefinitionId=309,combatMode="ranged",build={}))
        runner.host=Mock();runner.host.state.return_value=snapshot(1117)
        runner.manager=Mock();runner.manager.select_start.return_value=copy.deepcopy(runner.profile)
        with patch.object(session,"maps_match"),patch.object(session,"prepare_kite_weapon",return_value=snapshot(1117)) as prepare, \
             patch.object(session,"create_job") as create,patch.object(session,"restore_evidence"),patch.object(session.route,"emit"):
            runner.prepare_farmer(680)
        prepare.assert_called_once()
        self.assertFalse(create.return_value.kite)

    def test_ranged_preflight_requires_owned_bow(self):
        state=snapshot();state.update(authority="live",settled=True,observedAt=time.time())
        state["inventory"]["items"]=[]
        report,_=inspect_target("farm",lambda:dict(mapId=680,combatMode="ranged"),lambda _:None,
                                snapshot=state,route=lambda *_:[])
        self.assertTrue(report.blocked)
