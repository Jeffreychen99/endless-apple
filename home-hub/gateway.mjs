import {readActiveTelemetry} from './telemetry.mjs';
import {AuctionAccess} from './auction-access.mjs';
import {handleItemIcon} from './item-icons.mjs';
const auctionAccess=new AuctionAccess();
export async function gateway({req,res,url,hubPort}){
 if(req.method==='GET'&&url.pathname==='/api/endless/status'){
  if(req.headers['sec-fetch-site']==='cross-site'||req.headers.origin&&new URL(req.headers.origin).host!==req.headers.host){res.writeHead(403);res.end();return;}
  const source=await fetch('http://127.0.0.1:'+hubPort+url.pathname,{headers:{'x-hub-token':req.headers['x-hub-token']||''},signal:AbortSignal.timeout(10000)});
  if(!source.ok){res.writeHead(source.status);res.end();return;}
  const state=await source.json();
  if(state.viewer&&state.telemetry&&!Object.hasOwn(state.telemetry,'deaths')){
   try{const live=await readActiveTelemetry(auctionAccess.project,await auctionAccess.processes());
    if(live){state.telemetry.deaths=live.deaths;state.telemetry.reconnects=live.reconnects;}
   }catch{}
  }
  res.writeHead(200,{'Content-Type':'application/json','Cache-Control':'no-store'});res.end(JSON.stringify(state));return;
 }
 if(await handleItemIcon(req,res,url))return;
 if(url.pathname==='/api/endless/playtest/start'&&req.method==='POST'){
  if(req.headers['sec-fetch-site']==='cross-site'||req.headers.origin&&new URL(req.headers.origin).host!==req.headers.host){res.writeHead(403);res.end();return;}
  const auth=await fetch('http://127.0.0.1:'+hubPort+'/api/endless/catalog',{headers:{'x-hub-token':req.headers['x-hub-token']||''},signal:AbortSignal.timeout(8000)});
  if(!auth.ok){res.writeHead(auth.status);res.end();return;}
  let size=0;for await(const chunk of req){size+=chunk.length;if(size>32768)throw Error('Request too large');}
  const started=await auctionAccess.ready();
  res.writeHead(started?202:409,{'Content-Type':'application/json','Cache-Control':'no-store'});
  res.end(JSON.stringify(started?{started:true}:{error:'A playtest is already running or could not connect. Existing sessions were preserved.'}));return;
 }
 if(url.pathname==='/api/endless/auction'&&['GET','POST'].includes(req.method)){
  if(req.headers['sec-fetch-site']==='cross-site'||req.headers.origin&&new URL(req.headers.origin).host!==req.headers.host){res.writeHead(403);res.end();return;}
  // Keep the existing API's token authority; this frontend never invents an auth bypass.
  const auth=await fetch('http://127.0.0.1:'+hubPort+'/api/endless/catalog',{headers:{'x-hub-token':req.headers['x-hub-token']||''},signal:AbortSignal.timeout(8000)});
  if(!auth.ok){res.writeHead(auth.status,{'Content-Type':'application/json','Cache-Control':'no-store'});res.end(JSON.stringify({error:'Reload the hub to reconnect.'}));return;}
  let data;if(req.method==='POST'){let raw='';for await(const chunk of req){raw+=chunk;if(Buffer.byteLength(raw)>32768)throw Error('Request too large');}try{data=JSON.parse(raw);if(!data||typeof data!=='object')throw Error();}catch{res.writeHead(400);res.end();return;}}
  const result=await auctionAccess.request(data);res.writeHead(200,{'Content-Type':'application/json','Cache-Control':'no-store'});res.end(JSON.stringify(result));return;
 }
 return false;
}
