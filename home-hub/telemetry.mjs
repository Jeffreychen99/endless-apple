import {readFile,readdir} from 'node:fs/promises';
import path from 'node:path';
const number=x=>typeof x==='number'&&Number.isFinite(x)&&x>=0?x:null;
export function telemetrySnapshot(d){
 const result={kills:number(d.kills),deaths:number(d.deaths),reconnects:number(d.reconnects),pickups:number(d.pickups??d.collectedCount),xpGained:number(d.expGained??d.xpGained),xpRemaining:number(d.expRemaining),seconds:number(d.seconds),xpPerHour:number(d.expPerHour),activity:typeof d.activity==='string'?d.activity.slice(0,80):null,activities:[],materials:[]};
 for(const [name,seconds] of Object.entries(d.activitySeconds||{}).slice(0,30))if(number(seconds)!==null)result.activities.push({name:name.slice(0,80),seconds});
 for(const m of (Array.isArray(d.materials)?d.materials:[]).slice(0,60))result.materials.push({name:String(m.name??m.itemName??m.itemId??'Item').slice(0,100),count:number(m.collected??m.count??m.have),inBag:number(m.inBag)});
 if(!result.materials.length&&d.resourceName&&number(d.mined)!==null)result.materials.push({name:String(d.resourceName).slice(0,100),count:d.mined,inBag:number(d.have)});
 return result;
}
export function dashboardAddress(d,port){
 if(d.spectatorPort!==port||!Number.isInteger(d.pid)||d.pid<=0||!Number.isInteger(d.port)||d.port<1||d.port>65535||typeof d.token!=='string'||!/^[-\w]{32,80}$/.test(d.token))return null;
 try{process.kill(d.pid,0);}catch{return null;}
 return `http://127.0.0.1:${d.port}/${d.token}/stats`;
}
function ownsSpectator(processes, project, port, ownerPid) {
 const rows=new Map();
 for(const line of processes.split('\n')){
  const row=line.match(/^\s*(\d+)\s+(\d+)\s+(.+)$/);
  if(row)rows.set(Number(row[1]),{parent:Number(row[2]),args:row[3]});
 }
 const hostRoot=path.join(project,'tools/playtest/host')+path.sep;
 for(const row of rows.values()){
  if(!row.args.includes(hostRoot)||!row.args.includes('Endless.Probe.dll'))continue;
  if(Number(row.args.match(/(?:^|\s)--spectator\s+(\d+)(?:\s|$)/)?.[1])!==port)continue;
  let ancestor=row.parent;
  for(let depth=0;ancestor>1&&depth<16;depth++){
   if(ancestor===ownerPid)return rows.has(ancestor);
   ancestor=rows.get(ancestor)?.parent;
  }
 }
 return false;
}

async function readRunnerCounters(directory, project, port, processes) {
 for(const kind of ['farm','gathering','quest']){
  try{
   const state=JSON.parse(await readFile(path.join(directory,kind+'.json'),'utf8'));
   const now=Date.now()/1000;
   const age=now-state.updatedAt;
   if(state.ownerActive!==true||!Number.isFinite(age)||age<0||age>30||
      !Number.isFinite(state.startedAt)||state.startedAt>state.updatedAt||
      !ownsSpectator(processes,project,port,state.ownerPid))continue;
   const {kills,pickups,expGained,deaths,reconnects}=state.progress||{};
   const seconds=now-state.startedAt;
   return telemetrySnapshot({kills,pickups,expGained,deaths,reconnects,seconds,
     expPerHour:number(expGained)!==null&&seconds>0?expGained*3600/seconds:null});
  }catch{
   // Missing or replaced state is normal while a runner changes sessions.
  }
 }
 return null;
}

export async function readTelemetry(project,port,processes=''){
 if(!port)return null;
 const directory=path.join(project,'playthrough/state/automation');
 // Reconnects replace the spectator host, while the long-lived dashboard retains
 // its original registry filename. Verify process ancestry and its live port.
 let names=[`dashboard-${port}.json`];
 try{names.push(...(await readdir(directory)).filter(n=>/^dashboard-\d+\.json$/.test(n)&&!names.includes(n)).slice(0,20));}catch{}
 const snapshots=await Promise.all(names.map(async name=>{
  try{
   const record=JSON.parse(await readFile(path.join(directory,name),'utf8'));
   const direct=record.spectatorPort===port;
   if(!direct&&!ownsSpectator(processes,project,port,record.pid))return null;
   const url=dashboardAddress(record,record.spectatorPort);
   if(!url)return null;
   const response=await fetch(url,{signal:AbortSignal.timeout(4000),redirect:'error'});
   if(!response.ok)return null;
   const data=await response.json();
   if(data.finished||data.spectatorPort!==port)return null;
   return telemetrySnapshot(data);
  }catch{return null;}
 }));
 const snapshot=snapshots.find(Boolean);if(snapshot)return snapshot;
 return readRunnerCounters(directory,project,port,processes);
}

// Market ownership is independent of the viewer's cached spectator port and job label.
export async function auctionOwner(project,processes){
 const directory=path.join(project,'playthrough/state/automation'),names=await readdir(directory).catch(()=>[]),owners=[];
 for(const name of names.filter(n=>/^dashboard-\d+\.json$/.test(n)).slice(0,24)){
  try{const record=JSON.parse(await readFile(path.join(directory,name),'utf8'));if(!record.auction)continue;
   const stats=dashboardAddress(record,record.spectatorPort);if(!stats)continue;
   const response=await fetch(stats,{signal:AbortSignal.timeout(1500),redirect:'error'});if(!response.ok)continue;
   const live=await response.json();if(live.finished||!ownsSpectator(processes,project,live.spectatorPort,record.pid))continue;
   owners.push({url:new URL('auction',stats),pid:record.pid});
  }catch{}
 }
 return owners.length===1?owners[0]:null;
}
export async function requestAuction(project,port,processes,data){
 const owner=await auctionOwner(project,processes);
 if(!owner)return {status:'unavailable',message:'No market connection is available yet.'};
 if(data===undefined)return {status:'available'};
 try{const response=await fetch(owner.url,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(data),signal:AbortSignal.timeout(data.mode==='collect-proceeds'?180000:32000),redirect:'error'});if(response.ok)return await response.json();}catch{}
 return {status:'unconfirmed',message:'The session did not return a result. Check the market before retrying.'};
}

// Read-only bridge for an already-running API with an older telemetry schema.
export async function readActiveTelemetry(project,processes){
 const directory=path.join(project,'playthrough/state/automation');
 const names=await readdir(directory).catch(()=>[]);
 for(const name of names.filter(n=>/^dashboard-\d+\.json$/.test(n)).slice(0,20)){
  try{
   const record=JSON.parse(await readFile(path.join(directory,name),'utf8'));
   const address=dashboardAddress(record,record.spectatorPort);if(!address)continue;
   const response=await fetch(address,{signal:AbortSignal.timeout(1500),redirect:'error'});
   if(!response.ok)continue;
   const data=await response.json();
   if(data.finished||!ownsSpectator(processes,project,data.spectatorPort,record.pid))continue;
   return telemetrySnapshot(data);
  }catch{}
 }
 return null;
}
