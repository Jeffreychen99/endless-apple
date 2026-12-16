import test from 'node:test';
import assert from 'node:assert/strict';
import {ChatBridge} from '../../home-hub/chat.mjs';
import {EO_PLAYTEST_INSTRUCTIONS} from './eo-scope.mjs';
import {dashboardAddress,telemetrySnapshot} from './telemetry.mjs';
import {viewportDimension} from './projects.mjs';
test('EO instructions apply to new and resumed threads; other workspaces and chats are blocked',async()=>{
 const b=new ChatBridge('/tmp',{workspace:'/eo',developerInstructions:EO_PLAYTEST_INSTRUCTIONS});const calls=[];b.connect=async()=>{};b.publish=()=>{};b.rpc=async(method,params)=>{calls.push({method,params});return {thread:{id:'eo',cwd:'/eo'},cwd:'/eo'};};
 await b.resumeSelected();assert.equal(calls[0].method,'thread/start');assert.equal(calls[0].params.developerInstructions,EO_PLAYTEST_INSTRUCTIONS);assert.equal(calls.length,1);
 // A restarted connection must receive the current policy even for an existing phone chat.
 b.resumedThread=null;await b.resumeSelected();assert.equal(calls[1].method,'thread/resume');assert.equal(calls[1].params.developerInstructions,EO_PLAYTEST_INSTRUCTIONS);assert.equal(calls[1].params.cwd,'/eo');
 await assert.rejects(()=>b.select('other'),/reserved/);await assert.rejects(()=>b.newChat('/other'),/stays/);await assert.rejects(()=>b.threads(),/general Codex/);
 await b.newChat('/eo');assert.equal(calls.findLast(c=>c.method==='thread/start').params.developerInstructions,EO_PLAYTEST_INSTRUCTIONS);
});
test('telemetry preserves unknown vs zero and strips private snapshot fields',()=>{
 assert.deepEqual(telemetrySnapshot({kills:0,expGained:42,token:'secret',activitySeconds:{walking:60},materials:[{name:'Bone',collected:2,inBag:5}]}),{kills:0,deaths:null,reconnects:null,pickups:null,xpGained:42,xpRemaining:null,seconds:null,xpPerHour:null,activity:null,activities:[{name:'walking',seconds:60}],materials:[{name:'Bone',count:2,inBag:5}]});
 assert.equal(telemetrySnapshot({expGained:NaN}).xpGained,null);
});
test('dashboard discovery accepts only a live owner and matching spectator with a fixed loopback target',()=>{
 const d={pid:process.pid,port:2345,spectatorPort:4321,token:'x'.repeat(43)};
 assert.equal(dashboardAddress(d,4321),`http://127.0.0.1:2345/${d.token}/stats`);
 for(const invalid of [{...d,port:99999},{...d,pid:-1},{...d,token:'../secret'},{...d,spectatorPort:6}])assert.equal(dashboardAddress(invalid,4321),null);
});
test('frame dimensions are bounded and malformed values use defaults',()=>{
 assert.equal(viewportDimension('999999',800,320,2048),2048);assert.equal(viewportDimension('10',800,320,2048),320);assert.equal(viewportDimension('oops',800,320,2048),800);assert.equal(viewportDimension(null,800,320,2048),800);
});

test('session counters retain zero and reject invalid values',()=>{
 assert.equal(telemetrySnapshot({deaths:0,reconnects:3}).deaths,0);
 assert.equal(telemetrySnapshot({deaths:0,reconnects:3}).reconnects,3);
 assert.equal(telemetrySnapshot({deaths:-1,reconnects:'2'}).deaths,null);
 assert.equal(telemetrySnapshot({deaths:-1,reconnects:'2'}).reconnects,null);
});
