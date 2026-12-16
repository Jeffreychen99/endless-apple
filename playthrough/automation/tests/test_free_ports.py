"""Free-port selection and job wiring, without creating a game session."""
from playthrough.automation.gathering import session as gather_session
import io
import json
import shutil
import socket
import subprocess
import tempfile
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import Mock,patch



from playthrough.automation.common.ports import available_spectator_port
from playthrough.automation.gathering import launch_mining
from playthrough.automation.gathering import runner
from playthrough.automation.gathering.dashboard import PAGE, GatherStatus
from playthrough.automation.farming import session


class FreePortTests(unittest.TestCase):
    def test_busy_preferred_port_is_left_alone_and_other_port_is_free(self):
        with socket.socket() as service:
            service.bind(('127.0.0.1',0));service.listen()
            preferred=service.getsockname()[1]
            port=available_spectator_port(preferred)
            self.assertNotEqual(port,preferred)
            with socket.socket() as probe:probe.bind(('127.0.0.1',port))
            self.assertEqual(service.getsockname()[1],preferred)

    def test_automatic_selection_returns_bindable_port(self):
        port=available_spectator_port()
        self.assertGreater(port,0)
        with socket.socket() as probe:probe.bind(('127.0.0.1',port))
        self.assertIs(session.available_spectator_port,available_spectator_port)

    def test_miner_uses_fresh_port_and_publishes_it_before_starting_each_host(self):
        args=SimpleNamespace(login_file=Path('unused'))
        status=GatherStatus(0)
        with patch.object(gather_session,'available_spectator_port',side_effect=[50101,50102]),patch.object(runner.router,'Host',side_effect=RuntimeError('synthetic-no-login')) as host:
            for expected in (50101,50102):
                with self.assertRaisesRegex(RuntimeError,'synthetic-no-login'):gather_session.run_attempt(args,status)
                argv=host.call_args.args[0]
                self.assertEqual(argv[argv.index('--spectator')+1],str(expected))
                self.assertEqual(status.snapshot()['spectatorPort'],expected)

    def test_farmer_uses_shared_selector_with_automatic_preference(self):
        runner=object.__new__(session.SessionRunner)
        runner.options=SimpleNamespace(port=0,minutes=0,login_file=Path('unused'),assets=Path('assets'))
        runner.run_log=None;runner.profile={}
        with patch.object(session,'available_spectator_port',return_value=50103) as choose,patch.object(session.route,'Host') as host:
            runner.start_host()
        choose.assert_called_once_with(0)
        argv=host.call_args.args[0]
        self.assertEqual(argv[argv.index('--spectator')+1],'50103')

    def test_launcher_checks_own_dashboard_not_any_fixed_listener(self):
        path=Mock();path.read_text.return_value='http://127.0.0.1:50100/owned'
        response=Mock();response.__enter__=Mock(return_value=response);response.__exit__=Mock(return_value=False)
        for ready in (False,True):
            response.read.return_value=json.dumps(dict(ready=ready,spectatorPort=50101)).encode()
            with patch.object(launch_mining.urllib.request,'urlopen',return_value=response) as fetch:
                self.assertEqual(launch_mining.spectator_ready(path),ready)
                self.assertEqual(fetch.call_args.args[0],'http://127.0.0.1:50100/owned/stats')

    def test_dashboard_changes_iframe_when_port_changes_even_with_same_session(self):
        node=shutil.which('node')
        if not node:self.skipTest('Node unavailable')
        script=PAGE.split('<script>',1)[1].split('</script>',1)[0].replace('TOKEN','test')
        harness='''const vm=require('node:vm');
const elements={};function element(){return {children:[],append(...c){this.children.push(...c);for(const el of c)if(el.id)elements[el.id]=el},replaceChildren(){},addEventListener(){}}}
let state={ready:true,finished:false,session:1,spectatorPort:50101,seconds:1,activitySeconds:{},activityPercent:{}};
const context={document:{getElementById(id){if(id.startsWith('stat-'))return elements[id]??null;return elements[id]??=element()},createElement:element},fetch:async()=>({json:async()=>state}),setInterval(){},addEventListener(){},navigator:{sendBeacon(){}}};
vm.createContext(context);vm.runInContext(SCRIPT,context);
setImmediate(async()=>{await vm.runInContext('dashboard.update()',context);if(elements.game.src!=='http://127.0.0.1:50101/')throw Error('First port missing');state={...state,spectatorPort:50102};await vm.runInContext('dashboard.update()',context);if(elements.game.src!=='http://127.0.0.1:50102/')throw Error('Reconnect port stale');});'''.replace('SCRIPT',json.dumps(script))
        result=subprocess.run([node,'-e',harness],capture_output=True,text=True,timeout=10)
        self.assertEqual(result.returncode,0,result.stderr)
