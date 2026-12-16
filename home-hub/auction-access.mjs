import {fileURLToPath} from 'node:url';
import {execFile,spawn} from 'node:child_process';
import {promisify} from 'node:util';
import path from 'node:path';
import {existsSync} from 'node:fs';
import {auctionOwner,requestAuction} from './telemetry.mjs';
const run=promisify(execFile);
const processList=async()=>(await run('/bin/ps',['-axo','pid=,ppid=,args='],{maxBuffer:4*1024*1024})).stdout;
function marketPython(){
 return process.env.EO_PYTHON||
  ['/opt/homebrew/bin/python3','/usr/local/bin/python3'].find(candidate=>existsSync(candidate))||
  'python3';
}
export class AuctionAccess{
 constructor(project=process.env.EO_PROJECT||path.resolve(fileURLToPath(new URL('..',import.meta.url))),deps={}){this.project=project;this.processes=deps.processes||processList;this.owner=deps.owner||auctionOwner;this.requestOwner=deps.requestOwner||requestAuction;this.launch=deps.launch||(()=>spawn(marketPython(),['-u',path.join(project,'playthrough/automation/market/session.py'),'--persistent'],{cwd:project,stdio:['ignore','pipe','ignore'],detached:true}));this.sleep=deps.sleep||(ms=>new Promise(r=>setTimeout(r,ms)));this.starting=null;this.startupIssue=null;}
 active(rows){return rows.split('\n').some(row=>row.includes(this.project+'/')&&(/Endless\.Probe\.dll/.test(row)||/playthrough\/(?:scripts|automation)\/.*(?:launch|farm|collect_resources|market\/session|quests\/run|dailies\/run).*\.py/.test(row)));}
 async connection(){const rows=await this.processes();return{rows,owner:await this.owner(this.project,rows)};}
 async ready(){
  if(this.starting)return this.starting;
  this.starting=(async()=>{
   const before=await this.connection();if(before.owner)return true;if(this.active(before.rows))return false;
   // The Python owner rechecks the shared launch/session locks before any login.
   this.startupIssue=null;
   const child=this.launch();
   let output='',exited=false;
   child.stdout?.on('data',chunk=>{output=(output+chunk).slice(-2048);});
   child.stdout?.on('end',()=>{
    try{if(JSON.parse(output).reason==='account-in-use')this.startupIssue='account-in-use';}catch{}
   });
child.once('error',()=>{exited=true});child.once('exit',()=>{exited=true});child.unref?.();
   for(let n=0;n<60&&!exited;n++){await this.sleep(1000);const current=await this.connection();if(current.owner)return true;}
   return false;
  })();try{return await this.starting}finally{this.starting=null;}
 }
 startupFailure(){
  return this.startupIssue==='account-in-use'
   ? {status:'account-in-use',message:'EO says this account is already signed in. Sign out of the other game session, then refresh Auction Market.'}
   : {status:'unavailable',message:'Could not connect to Auction Market. Any existing playtest was left running. Refresh to retry.'};
 }
 async request(data){
  if(data!==undefined&&(!data||!['browse','sell','proceeds','gifts','confirm','collect-proceeds'].includes(data.mode)))return{status:'rejected',message:'Choose a market view.'};
  if(data?.mode==='browse'&&(!Number.isInteger(data.item)||data.item<2||data.item>64008))return{status:'rejected',message:'Choose a valid item.'};
  let current=await this.connection();
  if(!current.owner){
   if(['confirm','collect-proceeds'].includes(data?.mode))return{status:'rejected',message:'The market session changed. Refresh and review again.'};
   if(this.active(current.rows)&&!this.starting)return{status:'unavailable',message:'The current playtest is connecting or does not expose market access. It has been left running. Refresh to retry.'};
   if(data===undefined)return{status:'available',connection:'idle'};
   if(!await this.ready())return this.startupFailure();
   current=await this.connection();
  }
  if(data===undefined)return{status:'available',connection:'connected'};
  return this.requestOwner(this.project,null,current.rows,data);
 }
}
