import {fileURLToPath} from 'node:url';
import http from 'node:http';
import {readTelemetry} from './telemetry.mjs';
import {AuctionAccess} from './auction-access.mjs';
import {spawn,execFile} from 'node:child_process';
import {promisify} from 'node:util';
import {readFile} from 'node:fs/promises';
import path from 'node:path';
const run=promisify(execFile);
export function sameOrigin(req){try{return !req.headers.origin||new URL(req.headers.origin).host===req.headers.host;}catch{return false;}}
export async function body(req){let s='';for await(const chunk of req){s+=chunk;if(Buffer.byteLength(s)>32768)throw Error('Request too large');}return JSON.parse(s||'{}');}
export function json(res,status,value){res.writeHead(status,{'Content-Type':'application/json','Cache-Control':'no-store'});res.end(JSON.stringify(value));}
export function spectatorPort(processes,project){
 const matches=processes.split('\n').filter(line=>line.includes(path.join(project,'tools/playtest/host/'))&&line.includes('Endless.Probe.dll'));
 const ports=[...new Set(matches.map(line=>line.match(/(?:^|\s)--spectator\s+(\d+)(?:\s|$)/)?.[1]).filter(Boolean).map(Number))];
 return ports.length===1&&ports[0]>0&&ports[0]<65536?ports[0]:null;
}
export class Endless {
 constructor(root){this.root=root;this.project=process.env.EO_PROJECT||path.resolve(path.resolve(fileURLToPath(new URL('..',import.meta.url))));this.job=null;this.discoveredAt=0;this.auctionAccess=new AuctionAccess(this.project);}
 async catalog(){
  const dir=path.join(this.project,'playthrough/scripts');const hunts=JSON.parse(await readFile(path.join(dir,'hunts.json'),'utf8')).hunts;
  const resources=JSON.parse(await readFile(path.join(dir,'gathers.json'),'utf8')).resources;
  return {farm:hunts.map(h=>({id:String(h.mapId)+':'+(h.primaryMonsters||[{id:h.monsterDefinitionId}]).map(m=>m.id).sort((a,b)=>a-b).join(','),name:h.monsterName,maps:[h,...h.locations||[]].map(a=>({id:a.mapId,name:a.mapName})),status:h.status||'Configured'})),mine:resources.map(h=>({id:h.id,name:h.name,maps:(h.locations?h.locations.map(a=>({...h,...a})):[h]).map(a=>({id:a.mapId,name:a.mapName})),status:h.validationStatus||'Configured'}))};
 }
 async port(){
  if(this.discovery)return this.discovery;
  if(Date.now()-this.discoveredAt<2000)return this.spectator;
  this.discovery=(async()=>{
   try{const {stdout}=await run('/bin/ps',['-axo','pid=,ppid=,args='],{maxBuffer:4*1024*1024});
    this.processes=stdout;this.spectator=spectatorPort(stdout,this.project);
    this.discoveryUncertain=!this.spectator&&stdout.split('\n').some(line=>line.includes(path.join(this.project,'tools/playtest/host/'))&&line.includes('Endless.Probe.dll'));
   }catch{this.discoveryUncertain=true;}
   this.discoveredAt=Date.now();return this.spectator;
  })();
  try{return await this.discovery;}finally{this.discovery=null;}
 }
 async status(){
  const port=await this.port();let stats=null;
  if(port){try{const r=await fetch('http://127.0.0.1:'+port+'/stats',{signal:AbortSignal.timeout(1500)});if(r.ok){const value=await r.json();if(Number.isInteger(value.mapId))stats=value;}}catch{}}
  // A slow stats endpoint is not evidence that the game process stopped.
  const state=stats?'live':port||this.discoveryUncertain?'reconnecting':'inactive';
  return {viewer:!!port,state,stats,telemetry:port?await readTelemetry(this.project,port,this.processes):null,job:this.job?{kind:this.job.kind,target:this.job.target,status:this.job.status,exitCode:this.job.exitCode,output:this.job.output}:null};
 }
 async start(kind,target,map,useHallHats){
  if(this.starting||this.job?.status==='running'||this.job?.status==='stopping')throw Error('Stop the current hub task before starting another.');
  if(!['farm','mine'].includes(kind))throw Error('Choose farming or mining.');
  this.starting=true;try{
  const selected=(await this.catalog())[kind].find(x=>x.id===target);if(!selected)throw Error('Choose a configured target.');
  if(!selected.maps.some(x=>String(x.id)===String(map)))throw Error('Choose a configured map.');
  const hallHunt=kind==='farm'&&String(map)==='666';
  useHallHats??=hallHunt;
  if(useHallHats!==false&&(useHallHats!==true||!hallHunt))throw Error('Owned Magician Hats can only be used for a Hall of Pain hunt.');
  const script=kind==='farm'?'farming/launch.py':'gathering/launch_mining.py';
  return this.launch(kind,selected.name,['-u',path.join(this.project,'playthrough/automation',script),kind==='farm'?'--monster':'--resource',target,'--map',String(map),...(useHallHats?['--use-hall-hats']:[])]);
  }finally{this.starting=false;}
 }
 launch(kind,target,args){
  const proc=spawn(process.env.EO_PYTHON||'python3',args,{cwd:this.project,stdio:['ignore','pipe','pipe']});
  const job={kind,target,status:'running',output:'',proc};this.job=job;
  const append=chunk=>{job.output=(job.output+chunk.toString().replace(/http:\/\/127\.0\.0\.1:\d+\/[^\s]+/g,'[local spectator]')).slice(-12000);};
  proc.stdout.on('data',append);proc.stderr.on('data',append);proc.on('error',()=>{job.status='failed';job.output+='\nUnable to launch the configured Python runtime.';});
  proc.on('exit',code=>{job.exitCode=code;job.status=code===0?'finished':'stopped or failed';});
  return {started:true};
 }
 async stop(){if(this.starting)throw Error('Task launch is being prepared. Try Stop again in a moment.');if(this.job?.status==='stopping')return {stopping:true};if(this.job?.status==='running')this.job.status='stopping';
  if(this.beforeStop)await this.beforeStop();
  // The existing checkout-scoped owner performs cooperative shutdown and waits for release.
  const proc=spawn(process.env.EO_PYTHON||'python3',['-u',path.join(this.project,'playthrough/automation/common/session_control.py'),'stop'],{cwd:this.project,stdio:['ignore','pipe','pipe']});
  const job={kind:'stop',target:'Playtests in this checkout',status:'stopping',output:'',proc};this.job=job;
  const append=c=>job.output=(job.output+c).slice(-12000);proc.stdout.on('data',append);proc.stderr.on('data',append);proc.on('error',()=>{job.status='failed';job.output='Could not request shutdown.';});proc.on('exit',code=>{job.exitCode=code;job.status=code===0?'stopped':'shutdown failed';});return {stopping:true};
 }
 async handle(req,res,url,token){
  if(!url.pathname.startsWith('/api/endless/'))return false;
  if(req.headers['x-hub-token']!==token||!sameOrigin(req)){json(res,403,{error:'Reload the hub to reconnect.'});return true;}
  try{
   if(req.method==='GET'&&url.pathname==='/api/endless/catalog')json(res,200,await this.catalog());
   else if(req.method==='GET'&&url.pathname==='/api/endless/status')json(res,200,await this.status());
   else if(['GET','POST'].includes(req.method)&&url.pathname==='/api/endless/auction'){
    const data=req.method==='POST'?await body(req):undefined;
    if(req.method==='POST'&&!data)return json(res,400,{error:'Choose an auction action.'});
    json(res,200,await this.auctionAccess.request(data));
   }
   else if(req.method==='GET'&&url.pathname==='/api/endless/frame'){
    const port=await this.port();if(!port)throw Error('No active spectator.');
    const width=viewportDimension(url.searchParams.get('width'),800,320,2048),height=viewportDimension(url.searchParams.get('height'),600,240,1536);
    const r=await fetch('http://127.0.0.1:'+port+'/frame.png?width='+width+'&height='+height,{signal:AbortSignal.timeout(4000)});
    if(!r.ok||!r.headers.get('content-type')?.includes('image/png'))throw Error('Spectator frame is not ready.');
    const frame=Buffer.from(await r.arrayBuffer());
    res.writeHead(200,{'Content-Type':'image/png','Cache-Control':'no-store'});res.end(frame);
   }else if(req.method==='POST'&&url.pathname==='/api/endless/start'){const data=await body(req);json(res,202,await this.start(data.kind,data.target,data.map,data.useHallHats));}
   else if(req.method==='POST'&&url.pathname==='/api/endless/playtest/start'){await body(req);if(this.starting||this.job?.status==='stopping')throw Error('Wait for the current session change.');if(!await this.auctionAccess.ready())throw Error('A playtest is already running or could not connect. Existing sessions were preserved.');json(res,202,{started:true});}
   else if(req.method==='POST'&&url.pathname==='/api/endless/stop'){await body(req);json(res,202,await this.stop());}
   else json(res,404,{error:'Not found'});
  }catch(e){
   if(!res.destroyed&&!res.writableEnded){
    if(res.headersSent)res.destroy();
    else json(res,400,{error:e.message});
   }
  }return true;
 }
}

export function viewportDimension(value,fallback,min,max){const n=Number(value);return Number.isFinite(n)&&n>0?Math.max(min,Math.min(max,Math.round(n))):fallback;}
