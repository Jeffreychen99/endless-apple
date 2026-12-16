const fs=require('node:fs'),vm=require('node:vm'),assert=require('node:assert/strict'),path=require('node:path');
const source=fs.readFileSync(path.join(__dirname,'../common/dashboard.js'),'utf8');
const flush=()=>new Promise(resolve=>setImmediate(resolve));
let phase="start";const watchdog=setTimeout(()=>{throw Error("Unfinished dashboard test: "+phase)},3000);
(async()=>{
 let requests=[],intervals=[],timeouts=new Map(),events={},nextTimer=0,loads=[],renders=0,mode='held',release;
 let data={ready:true,finished:false,session:1,spectatorPort:50300,status:'Working'};
 const elements={status:{},ended:{},endReason:{},endTitle:{},game:{}};
 Object.defineProperty(elements.game,'src',{set(value){loads.push(value)}});
 const env={document:{hidden:false,getElementById:id=>elements[id]},AbortController,
 fetch:async(url,options={})=>{requests.push(url);if(url.endsWith('alive'))return {};
   if(mode==='held')return new Promise(resolve=>release=()=>resolve({ok:true,json:async()=>data}));
   if(mode==='hung')return new Promise((resolve,reject)=>options.signal.addEventListener('abort',()=>reject(Error('aborted'))));
   return {ok:true,json:async()=>data};},
 setInterval:fn=>intervals.push(fn),setTimeout:fn=>{timeouts.set(++nextTimer,fn);return nextTimer},clearTimeout:id=>timeouts.delete(id),
 addEventListener:(name,fn)=>events[name]=fn,navigator:{sendBeacon:url=>requests.push(url)},
 rendered:d=>{elements.status.textContent=d.status;renders++;}};
 vm.createContext(env);vm.runInContext(source+"\nconst dashboard=createDashboard({endpoint:'/owner/',render:rendered});",env);
 for(let i=0;i<20;i++)await vm.runInContext('dashboard.update()',env);
 assert.equal(requests.filter(u=>u.endsWith('stats')).length,1,'one in-flight refresh');
 release();await flush();assert.equal(loads.at(-1),'http://127.0.0.1:50300/');assert.equal(renders,1);
 phase='ready';mode='ready';await vm.runInContext('dashboard.update()',env);assert.equal(loads.length,1,'unchanged session does not reload iframe');
 data={...data,spectatorPort:50301};await vm.runInContext('dashboard.update()',env);assert.equal(loads.at(-1),'http://127.0.0.1:50301/');
 data={...data,session:2};await vm.runInContext('dashboard.update()',env);assert.equal(loads.length,3,'new session reloads even at same port');
 data={...data,ready:false,session:3,status:'Reconnecting',note:'Checking inventory before another harvest.'};
 await vm.runInContext('dashboard.update()',env);
 assert.equal(elements.game.hidden,true,'disconnected frame must not masquerade as live');
 assert.equal(elements.ended.hidden,false);assert.equal(elements.endTitle.textContent,'Reconnecting');
 assert.equal(elements.endReason.textContent,data.note);assert.equal(loads.length,3,'wait before loading a replacement spectator');
 data={...data,ready:true,status:'Working',note:''};await vm.runInContext('dashboard.update()',env);
 assert.equal(elements.game.hidden,false);assert.equal(elements.ended.hidden,true);
 assert.equal(loads.length,4,'confirmed new session replaces the stale frame even at the same port');
 env.document.hidden=true;const before=requests.length;for(let i=0;i<60;i++)for(const interval of intervals)await interval();
 assert.equal(requests.length,before+60);assert.ok(requests.slice(before).every(u=>u.endsWith('alive')),'hidden view retains only owner heartbeats');
 env.document.hidden=false;events.visibilitychange();await flush();assert.ok(renders>2,'visible view refreshes');
 phase='hung';mode='hung';const hung=vm.runInContext('dashboard.update()',env);await flush();assert.equal(timeouts.size,1);
 [...timeouts.values()][0]();await hung;assert.equal(timeouts.size,0);assert.equal(elements.status.textContent,'Connection to dashboard lost');
 phase='recovered';mode='ready';await vm.runInContext('dashboard.update()',env);assert.equal(elements.status.textContent,'Working','timeout releases in-flight gate');
 data={...data,finished:true,status:'Stopped',note:'Explicit stop'};await vm.runInContext('dashboard.update()',env);
 assert.equal(elements.game.hidden,true);assert.equal(elements.ended.hidden,false);assert.equal(elements.endReason.textContent,'Explicit stop');
 data={...data,finished:false,session:3,status:'Working'};await vm.runInContext('dashboard.update()',env);
 assert.equal(elements.game.hidden,false);assert.equal(elements.ended.hidden,true,'fresh session restores spectator');
 assert.ok(!requests.some(u=>u.endsWith('close')));events.pagehide();assert.ok(requests.at(-1).endsWith('close'),'only explicit page departure sends close');
 clearTimeout(watchdog);console.log('PASS: shared dashboard single-flight, timeout recovery, heartbeat separation, iframe handoff and explicit close');
})().catch(error=>{clearTimeout(watchdog);console.error(error);process.exitCode=1});
