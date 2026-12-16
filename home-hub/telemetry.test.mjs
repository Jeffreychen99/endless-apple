import test from 'node:test';
import assert from 'node:assert/strict';
import http from 'node:http';
import {mkdtemp,mkdir,writeFile,rm} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import path from 'node:path';
import {readTelemetry,requestAuction} from './telemetry.mjs';
test('reconnected spectator keeps dashboard XP/items, rejects unrelated and stale sessions',async()=>{
 const project=await mkdtemp(path.join(tmpdir(),'hub-telemetry-'));const dir=path.join(project,'playthrough/state/automation');await mkdir(dir,{recursive:true});let live=59908;
 const server=http.createServer((req,res)=>{res.setHeader('Content-Type','application/json');res.end(JSON.stringify({spectatorPort:live,expGained:346350,materials:[{name:'Rough Fibers',collected:41,inBag:1537}]}));});
 await new Promise(r=>server.listen(0,'127.0.0.1',r));
 try{
  await writeFile(path.join(dir,'dashboard-58413.json'),JSON.stringify({pid:process.pid,spectatorPort:58413,port:server.address().port,token:'a'.repeat(40)}));
  const rows=`${process.pid} 1 farmer\n${process.pid+1} ${process.pid} dotnet ${project}/tools/playtest/host/bin/Endless.Probe.dll --spectator 59908`;
  const d=await readTelemetry(project,59908,rows);assert.equal(d.xpGained,346350);assert.deepEqual(d.materials,[{name:'Rough Fibers',count:41,inBag:1537}]);
  assert.equal(await readTelemetry(project,59908,''),null);
  live=58413;assert.equal(await readTelemetry(project,59908,rows),null);
 }finally{await new Promise(r=>server.close(r));await rm(project,{recursive:true,force:true});}
});


test('auction requests only reach the registered owner of the active spectator',async()=>{
 const project=await mkdtemp(path.join(tmpdir(),'hub-auction-'));
 const directory=path.join(project,'playthrough/state/automation');
 await mkdir(directory,{recursive:true});
 let received=0;
 const token='f'.repeat(40);
 const server=http.createServer(async(req,res)=>{
  if(req.method==='GET'&&req.url==='/'+token+'/stats'){res.writeHead(200,{'Content-Type':'application/json'});res.end(JSON.stringify({spectatorPort:54813,finished:false}));return;}
  assert.equal(req.url,'/'+token+'/auction');
  assert.equal(req.method,'POST');
  let input='';for await(const part of req)input+=part;
  assert.deepEqual(JSON.parse(input),{mode:'browse',item:37});
  received++;
  res.writeHead(200,{'Content-Type':'application/json'});
  res.end(JSON.stringify({status:'ready',rows:[]}));
 });
 await new Promise(resolve=>server.listen(0,'127.0.0.1',resolve));
 try{
  await writeFile(path.join(directory,'dashboard-54812.json'),JSON.stringify({pid:process.pid,spectatorPort:54812,port:server.address().port,token,auction:true}));
  const rows=`${process.pid} 1 farmer\n${process.pid+1} ${process.pid} dotnet ${project}/tools/playtest/host/bin/Endless.Probe.dll --spectator 54813`;
  assert.equal((await requestAuction(project,54812,rows)).status,'available','cached spectator port does not gate the verified market owner');
  assert.equal((await requestAuction(project,54813,'')).status,'unavailable','unrelated owner remains rejected');
  assert.equal((await requestAuction(project,54813,rows)).status,'available');
  assert.equal(received,0);
  assert.equal((await requestAuction(project,54813,rows,{mode:'browse',item:37})).status,'ready');
  assert.equal(received,1);
 }finally{
  await new Promise(resolve=>server.close(resolve));
  await rm(project,{recursive:true,force:true});
 }
});
