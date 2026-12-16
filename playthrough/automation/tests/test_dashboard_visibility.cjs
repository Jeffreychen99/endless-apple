const fs=require('node:fs'),vm=require('node:vm'),assert=require('node:assert/strict'),path=require('node:path');
const root=path.join(__dirname,'..');
(async()=>{
for(const file of ['gathering/dashboard.html','farming/watch_display.py']){
 const source=fs.readFileSync(path.join(root,file),'utf8'),script=source.split('<script>')[1].split('</script>')[0].replace('/*DASHBOARD_RUNTIME*/',fs.readFileSync(path.join(root,'common/dashboard.js'),'utf8')).replace(/\bPORT\b/g,'50100');
 let requests=[],timers=[];const env={document:{hidden:true,createElement:()=>({append(){}}),getElementById:()=>({addEventListener(){},append(){}})},fetch:async(url)=>{requests.push(url);return{}},setInterval:fn=>timers.push(fn),addEventListener(){},navigator:{sendBeacon(){}}};
 vm.createContext(env);await vm.runInContext(script,env);
 assert.equal(requests.length,1);assert.ok(requests[0].endsWith('alive'));
 for(let i=0;i<60;i++)for(const timer of timers)await timer();
 assert.equal(requests.length,61);assert.ok(requests.every(url=>url.endsWith('alive')));
}
console.log('PASS: hidden mining/farming dashboards skip 60 updates each, retain every owner heartbeat, never send close');
})().catch(e=>{console.error(e);process.exitCode=1});
