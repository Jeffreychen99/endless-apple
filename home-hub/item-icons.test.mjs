import test from 'node:test';import assert from 'node:assert/strict';
import http from 'node:http';import {mkdtemp,writeFile,rm} from 'node:fs/promises';import {tmpdir} from 'node:os';import {pathToFileURL} from 'node:url';
import {handleItemIcon} from './item-icons.mjs';
test('item artwork serves bounded numeric files, supports caching and rejects other paths',async()=>{
 const root=await mkdtemp(tmpdir()+'/eo-icons-');await writeFile(root+'/268.png',Buffer.from([137,80,78,71,13,10,26,10]));
 const server=http.createServer(async(req,res)=>{if(!await handleItemIcon(req,res,new URL(req.url,'http://local'),pathToFileURL(root+'/'))){res.writeHead(404);res.end();}});
 await new Promise(resolve=>server.listen(0,'127.0.0.1',resolve));const base='http://127.0.0.1:'+server.address().port;
 try{
  const image=await fetch(base+'/eo-item-icons/268.png');assert.equal(image.status,200);assert.equal(image.headers.get('content-type'),'image/png');assert.equal((await image.arrayBuffer()).byteLength,8);
  const cached=await fetch(base+'/eo-item-icons/268.png',{headers:{'If-None-Match':image.headers.get('etag')}});assert.equal(cached.status,304);
  for(const name of ['99999.png','268.svg','%2e%2e%2fserver.mjs','-1.png','missing.png','269.png'])assert.equal((await fetch(base+'/eo-item-icons/'+name)).status,404);
  assert.equal((await fetch(base+'/eo-item-icons/268.png',{method:'POST'})).status,404);
 }finally{await new Promise(resolve=>server.close(resolve));await rm(root,{recursive:true});}
});
