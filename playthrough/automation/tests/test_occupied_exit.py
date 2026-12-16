"""Resume on any portal by clearing it before requesting the crossing."""
from pathlib import Path
from types import SimpleNamespace
import unittest
from unittest.mock import Mock,patch
from playthrough.automation.routing.router import Host
from playthrough.automation.routing.topology import Metadata,Portal
from playthrough.automation.routing.errors import RouteError

class OccupiedExitTests(unittest.TestCase):
    def test_starting_on_exit_clears_then_crosses_once(self):
        h=Host.__new__(Host);h.report=Mock()
        def state(x,y,mid=1):return dict(map=mid,player=dict(X=x,Y=y,Hp=500))
        h.state=Mock(side_effect=[state(4,4),state(4,4),state(4,6),state(8,8,2)])
        h.request=Mock(side_effect=[dict(status='arrived'),dict(status='stopped',detail='Map changed; observe before continuing.')])
        metadata=Metadata(10,10,{},[Portal(4,4,9,0,0,2,8,8,0)],False)
        path=Mock();path.stat.return_value=SimpleNamespace(st_mtime_ns=1,st_size=1)
        with patch('playthrough.automation.routing.topology.effective_file',return_value=path),patch('playthrough.automation.routing.topology.load_metadata',return_value=(metadata,'fixture')):
            h.route([dict(op='walk',mapId=1,x=4,y=4,arrivalMap=2)])
        self.assertEqual([c.args[0] for c in h.request.call_args_list],[dict(op='walk',mapId=1,x=4,y=6),dict(op='walk',mapId=1,x=4,y=4)])

    def test_missing_metadata_never_attempts_a_blind_exit(self):
        h=Host.__new__(Host);h.request=Mock()
        h.state=Mock(return_value=dict(player=dict(X=4,Y=4)))
        with patch('playthrough.automation.routing.topology.effective_file',return_value=None),self.assertRaises(RouteError):
            h.route([dict(op='walk',mapId=1,x=4,y=4,arrivalMap=2)])
        h.request.assert_not_called()
