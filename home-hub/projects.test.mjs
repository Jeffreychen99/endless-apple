import test from 'node:test';
import assert from 'node:assert/strict';
import http from 'node:http';
import {Endless,spectatorPort,sameOrigin} from './projects.mjs';
import {ChatBridge} from '../../home-hub/chat.mjs';

test('spectator is selected only from the named checkout and is ambiguous-safe',()=>{
 const root='/projects/endless-apple';const process=p=>`dotnet ${root}/tools/playtest/host/bin/Debug/net8.0/Endless.Probe.dll --spectator ${p} --session-minutes 0`;
 assert.equal(spectatorPort(process(8123),root),8123);
 assert.equal(spectatorPort(process(8123)+'\n'+process(8124),root),null);
 assert.equal(spectatorPort('other-app --spectator 8123',root),null);
 assert.equal(spectatorPort(process(8123),'/unrelated'),null);
});
test('launcher validates configured targets and maps before spawning',async()=>{
 const eo=new Endless('/projects/home-hub');eo.catalog=async()=>({farm:[{id:'53:123',name:'Test',maps:[{id:53}]}],mine:[]});
 let args;eo.launch=(kind,target,argv)=>{args=argv;return {started:true};};
 await assert.rejects(()=>eo.start('shell','anything',53));
 await assert.rejects(()=>eo.start('farm',';rm something',53));
 await assert.rejects(()=>eo.start('farm','53:123','53;echo test'));
 await eo.start('farm','53:123','53');assert.equal(args.at(-1),'53');assert.equal(args.at(-3),'53:123');
 eo.job={status:'running'};await assert.rejects(()=>eo.start('farm','53:123',53),/Stop/);
});
test('Hall hunts use owned Magician Hats by default without enabling purchases',async()=>{
 const eo=new Endless('/projects/home-hub');
 eo.catalog=async()=>({farm:[{id:'666:888',name:'Puppet Master',maps:[{id:666}]}],mine:[{id:'ore',maps:[{id:666}]}]});
 eo.launch=(kind,target,args)=>args;
 assert.equal((await eo.start('farm','666:888','666',false)).at(-1),'666');
 const args=await eo.start('farm','666:888','666');
 assert.deepEqual(args.slice(2),['--monster','666:888','--map','666','--use-hall-hats']);
 await assert.rejects(()=>eo.start('farm','666:888','666','true'),/Hall of Pain/);
 await assert.rejects(()=>eo.start('mine','ore','666',true),/Hall of Pain/);
});
test('game chat has isolated history and workspace',()=>{
 const chat=new ChatBridge('/projects/home-hub');const game=new ChatBridge('/projects/home-hub',{workspace:'/projects/endless-apple',fileName:'endless-chat.json'});
 assert.notEqual(chat.file,game.file);assert.equal(game.cwd,'/projects/endless-apple');
});
test('slow stats keep an existing playtest reconnecting, only absent process is inactive',async(t)=>{
 const eo=new Endless('/projects/home-hub');eo.port=async()=>8123;
 t.mock.method(globalThis,'fetch',async()=>{throw new Error('Stats timed out');});
 let status=await eo.status();assert.equal(status.viewer,true);assert.equal(status.state,'reconnecting');assert.equal(status.stats,null);
 eo.port=async()=>null;
 status=await eo.status();assert.equal(status.viewer,false);assert.equal(status.state,'inactive');
 eo.discoveryUncertain=true;
 status=await eo.status();assert.equal(status.state,'reconnecting');
});

test('a failed spectator frame body returns one error and the next frame succeeds',async(t)=>{
 const eo=new Endless('/projects/home-hub');eo.port=async()=>8123;
 const request={method:'GET',headers:{'x-hub-token':'test'}};
 const url=new URL('http://127.0.0.1/api/endless/frame');
 let fail=true;
 t.mock.method(globalThis,'fetch',async()=>({
  ok:true,headers:new Headers({'content-type':'image/png'}),
  async arrayBuffer(){if(fail)throw Error('Frame transfer interrupted');return Uint8Array.of(137,80,78,71).buffer;}
 }));
 for(const expected of [400,200]){
  let status,body;
  const response={writeHead(code){assert.equal(status,undefined);status=code;this.headersSent=true;},end(value){body=value;}};
  assert.equal(await eo.handle(request,response,url,'test'),true);
  assert.equal(status,expected);
  if(fail)assert.equal(JSON.parse(body).error,'Frame transfer interrupted');
  else assert.deepEqual(body,Buffer.from([137,80,78,71]));
  fail=false;
 }
});
