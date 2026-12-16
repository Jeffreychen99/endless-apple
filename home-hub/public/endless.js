/* Shared Home Hub labels: preserve mounted control artwork and semantics. */
(()=>{
 if(globalThis.HubControlLabels)return;
 globalThis.HubControlLabels={set(control,value){
  if(!control)return;const text=String(value??'');
  const label=control.querySelector?.(':scope>.hub-control-label')||control;
  if(label.textContent!==text)label.textContent=text;
 }};
})();
/* End shared Home Hub labels */
(() => {
 const $=id=>document.getElementById(id);let token,catalog={},viewer=false,frameURL=null,busy=false,stopping=false,stopRequested=false,statusBusy=false,inactiveChecks=0,lastSnapshot=null,connecting=false;
 const number=x=>typeof x==='number'&&Number.isFinite(x)?Math.round(x).toLocaleString():'—';
 const duration=x=>typeof x==='number'?`${Math.floor(x/3600)}h ${Math.floor(x%3600/60)}m ${Math.floor(x%60)}s`:'—';
 let tokenRefresh;
 async function refreshToken(){
  if(!tokenRefresh)tokenRefresh=(async()=>{
   const r=await fetch('/api/status',{cache:'no-store',signal:AbortSignal.timeout(8000)});
   if(!r.ok)throw Error('Unable to reconnect to your Mac.');
   const state=await r.json();if(typeof state.token!=='string'||!state.token)throw Error('Unable to reconnect to your Mac.');
   token=state.token;return token;
  })().finally(()=>{tokenRefresh=null});
  return tokenRefresh;
 }
 async function authorizedFetch(url,options={}){
  if(!token)await refreshToken();
  const sentToken=token,request=()=>fetch(url,{...options,headers:{...options.headers,'X-Hub-Token':token}});
  const r=await request();if(r.status!==403)return r;
  // Coalesce status/frame recovery after the Mac's backend rotates its token.
  if(token===sentToken)await refreshToken();
  // Retry reads once. Never replay a gameplay or market action automatically.
  if((options.method||'GET')!=='GET')throw Error('Reconnected to your Mac. Try the action again.');
  return request();
 }
 async function api(route,data){const r=await authorizedFetch('/api/endless/'+route,{...(route==='status'?{signal:AbortSignal.timeout(8000)}:{}),...(data?{headers:{'Content-Type':'application/json'},method:'POST',body:JSON.stringify(data)}:{})});const result=await r.json();if(!r.ok)throw Error(result.error||'Request failed');return result;}
 function options(select,rows){
  const previous=select.value;
  select.replaceChildren(...rows.map(row=>{const o=document.createElement('option');o.value=row.id;o.textContent=row.name;return o;}));
  if(rows.some(row=>String(row.id)===previous))select.value=previous;
  select.disabled=!rows.length;
 }
 function maps(){const target=(catalog[$('eo-kind').value]||[]).find(x=>x.id===$('eo-target').value);options($('eo-map'),target?.maps||[]);$('eo-target-label').textContent=$('eo-kind').value==='farm'?'Hunt':'Resource';
  const membership=$('eo-hunt-membership');membership.replaceChildren();
  if(target&&$('eo-kind').value==='farm'){
   const groups=window.HubHuntMembership?.[target.id];
   const line=(label,value)=>{const p=document.createElement('p'),b=document.createElement('strong');b.textContent=label+': ';p.append(b,document.createTextNode(value));membership.append(p);};
   if(groups?.primary.length>1)line('Primary',groups.primary.join(', '));
   line('Secondary',groups?groups.secondary.join(', ')||'None configured':'Not available for this hunt');
  }
  syncHuntPicker();
  $('eo-profile').textContent=target?'':'No configured hunts.';$('eo-start').disabled=!target||busy||stopping||connecting;}
 // Levels from endless-apple/playthrough/guide/data/monsters.csv; Puppet Master from hunts.json.
 // Missing levels remain explicit and sort after known enemies; IDs and launch names stay unchanged.
 const huntLevels={"Angry Vine": 29, "Kelp Fish": 30, "Sky Fox": 23, "Red Imp": 35, "Scorpion": 35, "Shadow Golem": 20, "Rooster": 9, "Blobsie": 17, "Frog": 25, "Small Bat": 3, "Bird Commander": 40, "Moon Frog": 27, "Bigfoot": 40, "Shard Spider": 30, "Dragon": 70, "Bird Warchief": 45, "Pupil Optica": 35, "Bird Overlord": 55, "Puppet Master": 45, "Bogoman": 40, "Proto": 35, "Banshee": 45};
 function targets(){
  const farming=$('eo-kind').value==='farm';
  let rows=catalog[$('eo-kind').value]||[];
  if(farming)rows=rows.map(row=>({...row,level:huntLevels[row.name]??null})).sort((a,b)=>(b.level??-1)-(a.level??-1)||a.name.localeCompare(b.name)).map(row=>({...row,name:`${row.name} · ${row.level===null?'Level unknown':'Lv. '+row.level}`}));
  options($('eo-target'),rows);
  maps();
 }
 const huntPicker=$('eo-hunt-picker'),huntDialog=$('eo-hunt-dialog'),huntChoices=$('eo-hunt-choices');
 function huntChoiceContent(button,option){
  button.replaceChildren();const npc=window.HubHuntMembership?.[option.value]?.iconNpcId;
  if(Number.isInteger(npc)&&npc>0){const icon=document.createElement('img');icon.src='/eo-npc-icons/'+npc+'.png';icon.alt='';icon.width=44;icon.height=44;icon.loading='lazy';icon.decoding='async';icon.className='eo-hunt-icon';icon.onerror=()=>{icon.hidden=true;};button.append(icon);}
  const name=document.createElement('span');name.textContent=option.textContent;button.append(name);
 }
 function syncHuntPicker(){
  const select=$('eo-target'),enabled=$('eo-kind').value==='farm'&&typeof huntDialog.showModal==='function';
  select.hidden=enabled;huntPicker.hidden=!enabled;
  if(!enabled){if(huntDialog.open)huntDialog.close();return;}
  const selected=[...select.options].find(option=>option.value===select.value);
  huntPicker.disabled=select.disabled||!selected;
  if(selected)huntChoiceContent(huntPicker,selected);else huntPicker.textContent='No configured hunts';
 }
 function huntChoiceButtons(){return [...huntChoices.querySelectorAll('button')];}
 huntPicker.onclick=async()=>{
  await loadCatalog(true);
  const select=$('eo-target');huntChoices.replaceChildren();
  for(const option of select.options){
   const li=document.createElement('li'),button=document.createElement('button');button.type='button';button.className='hub-utility-tool eo-hunt-option';
   button.dataset.huntId=option.value;button.setAttribute('aria-pressed',String(option.value===select.value));huntChoiceContent(button,option);
   button.onclick=()=>{select.value=option.value;maps();huntDialog.close();};li.append(button);huntChoices.append(li);
  }
  huntDialog.showModal();huntPicker.setAttribute('aria-expanded','true');
  (huntChoiceButtons().find(button=>button.dataset.huntId===select.value)||$('eo-hunt-close')).focus();
 };
 $('eo-hunt-close').onclick=()=>huntDialog.close();
 huntDialog.addEventListener('close',()=>{huntPicker.setAttribute('aria-expanded','false');if(!huntPicker.hidden)huntPicker.focus();});
 huntDialog.addEventListener('click',event=>{if(event.target===huntDialog)huntDialog.close();});
 huntChoices.addEventListener('keydown',event=>{
  const buttons=huntChoiceButtons(),index=buttons.indexOf(document.activeElement);
  const next=event.key==='Home'?0:event.key==='End'?buttons.length-1:event.key==='ArrowDown'?(index+1)%buttons.length:event.key==='ArrowUp'?(index+buttons.length-1)%buttons.length:null;
  if(next!==null&&buttons.length){event.preventDefault();buttons[next].focus();}
 });
 function activityDuration(value){
  if(!Number.isFinite(value)||value<0)return '—';
  const seconds=Math.floor(value),hours=Math.floor(seconds/3600),minutes=Math.floor(seconds%3600/60);
  return (hours?hours+'h':'')+(hours||minutes?minutes+'m':'')+(seconds%60)+'s';
 }
 function activityLabel(name){
  const labels={fighting:'Hunting',hunt:'Hunting',hunting:'Hunting',healing:'Recovering',recovering:'Recovering',retreating:'Retreating',moving:'Moving',waiting:'Waiting',checking:'Checking health & targets',looting:'Collecting drops',paused:'Reconciling',mining:'Mining',gathering:'Gathering'};
  return labels[name]||String(name||'').replaceAll('_',' ').replace(/^./,c=>c.toUpperCase());
 }
 function renderActivity(telemetry,state,waitingLabel){
  const current=$('eo-activity-current'),summary=$('eo-activity-summary'),rows=$('eo-activity-times');if(!current)return;
  const fresh=state==='live';
  current.textContent=waitingLabel||(fresh?(telemetry?.activity?activityLabel(telemetry.activity):'Activity unavailable'):state==='inactive'?'No active playtest':'Reconnecting…');
  const entries=(telemetry?.activities||[]).filter(row=>Number.isFinite(row.seconds)&&row.seconds>=0);
  summary.hidden=true;
  $('eo-activity-timing-note').textContent=fresh?'':'Last reported times';
  const mainActivities=entries.filter(row=>['fighting','hunt','hunting','healing','recovering','retreating','waiting','mining','gathering'].includes(row.name));
  if(!mainActivities.some(row=>row.name==='retreating')){const waiting=mainActivities.findIndex(row=>row.name==='waiting');mainActivities.splice(waiting<0?mainActivities.length:waiting,0,{name:'retreating',seconds:null});}
  const fragment=document.createDocumentFragment();
  for(const entry of mainActivities){const group=document.createElement('div'),label=document.createElement('dt'),value=document.createElement('dd');label.textContent=activityLabel(entry.name);value.textContent=activityDuration(entry.seconds);group.append(label,value);fragment.append(group);}
  rows.replaceChildren(fragment);
 }
 function metrics(s){const t=s.telemetry;
  const stats=s.stats||{};
  for(const [id,value,max] of [['hp',stats.hp,stats.maxHp],['mana',stats.mana,stats.maxMana]]){
   const known=Number.isFinite(value)&&Number.isFinite(max)&&max>0;
   $('eo-'+id+'-value').textContent=known?`${number(value)}/${number(max)}`:'—';
   $('eo-'+id+'-bar').value=known?Math.max(0,Math.min(1,value/max)):0;
   $('eo-'+id+'-bar').classList.toggle('unknown',!known);
  }
  $('eo-tnl-value').textContent=number(stats.xpRemaining);
  $('eo-tnl-bar').value=Number.isFinite(stats.xpFraction)?Math.max(0,Math.min(1,stats.xpFraction)):0;
  $('eo-tnl-bar').classList.toggle('unknown',!Number.isFinite(stats.xpFraction));
  for(const [id,value] of Object.entries({kills:t?.kills,pickups:t?.pickups,deaths:t?.deaths,reconnects:t?.reconnects,xp:t?.xpGained,rate:t?.xpPerHour}))$('eo-'+id).textContent=number(value);
  $('eo-elapsed').textContent=duration(t?.seconds);
  const remaining=s.stats?.xpRemaining??t?.xpRemaining;
  $('eo-eta').textContent=Number.isFinite(remaining)&&t?.xpPerHour>0?duration(remaining/t.xpPerHour*3600):'—';
  const loot=$('eo-loot');loot.replaceChildren();
  const head=document.createElement('thead'),heading=document.createElement('tr');
  for(const title of ['Item','Collected','In bag']){const cell=document.createElement('th');cell.scope='col';cell.textContent=title;heading.append(cell);}
  head.append(heading);const rows=document.createElement('tbody');
  for(const m of t?.materials||[]){const row=document.createElement('tr');
   const name=document.createElement('th');name.scope='row';name.textContent=m.name;
   const collected=document.createElement('td');collected.textContent=number(m.count);
   const bag=document.createElement('td');bag.textContent=number(m.inBag);
   row.append(name,collected,bag);rows.append(row);
  }
  if(!rows.children.length){const row=document.createElement('tr'),cell=document.createElement('td');cell.colSpan=3;cell.textContent=t?.pickups===0?'No confirmed pickups yet.':t?.pickups>0?'Pickups recorded. Item details are unavailable for this session.':'Waiting for item details…';row.append(cell);rows.append(row);}
  loot.append(head,rows);
 }
 function setStopping(value){
  stopping=value;
  const button=$('eo-stop');
  button.disabled=value||connecting;
  button.setAttribute('aria-busy',String(value));
 }
 // Process discovery can be briefly empty during a launcher's native-host handoff.
 // A running owner or fresh presented frame outweighs that transient absence.
 function playtestPresentation(s,{starting=false,checks=0,hasFrame=false,freshFrame=false}={}){
  const running=starting||s.job?.status==='running',ending=s.job?.status==='stopping';
  if(!running&&s.state==='inactive'&&!s.viewer&&['failed','stopped or failed'].includes(s.job?.status)){
   const output=s.job.output||'';
   const hallGate=output.includes('Gate closed. Two Magician Hats');
   const needsAttention=hallGate||output.includes('Stopped — needs attention');
   return {checks:2,inactive:true,text:needsAttention?'Run blocked':'Run failed',
    blocker:hallGate?'The Hall of Pain gate is closed. Opening it can cost up to two Magician Hats.':
     'See Run status & output in Actions for details.'};
  }
  if(s.job?.status==='running'){
   const latest=(s.job.output||'').split('\n').findLast(line=>line.startsWith('{"status":"hall-gate-wait'));
   if(latest?.startsWith('{"status":"hall-gate-waiting",')){
    try{
     const {reason}=JSON.parse(latest);
     return {checks:0,inactive:false,text:'Waiting at Hall gate',blocker:reason,waiting:true};
    }catch{}
   }
  }
  const evidence=running||ending||freshFrame||s.viewer||s.state==='live'||s.state==='reconnecting';
  const nextChecks=s.state==='inactive'&&!evidence?checks+1:0,inactive=nextChecks>=2;
  const text=ending?'Stopping playtest…':s.state==='live'||freshFrame?'Playtest running'
   :hasFrame||s.state==='reconnecting'?'Reconnecting to playtest…'
   :running?'Starting playtest…':inactive?'No active playtest':'Checking for running playtest…';
  return {checks:nextChecks,inactive,text};
 }
 function updateSoldListings(count,pending=false){
  if(!Number.isInteger(count)&&!pending)return;
  const label=Number.isInteger(count)?(count>0?String(count):''):'!';
  for(const [id,title] of [['eo-actions-tab','Actions'],['eo-task-market','Auction Market']]){
   const button=$(id);if(!button)continue;
   let badge=button.querySelector('.eo-market-badge');
   if(!badge&&label){
    badge=document.createElement('span');badge.className='eo-market-badge';badge.setAttribute('aria-hidden','true');button.append(badge);
   }
   if(badge&&badge.textContent!==label){badge.textContent=label;badge.hidden=!label;}
   const accessible=label?title+', '+(label==='!'?'sale proceeds available':label+' sold '+(count===1?'listing':'listings')+' to collect'):null;
   if(accessible===null)button.removeAttribute('aria-label');
   else if(button.getAttribute('aria-label')!==accessible)button.setAttribute('aria-label',accessible);
  }
 }
 async function status(onStats){if(document.hidden||statusBusy)return;statusBusy=true;
  try{const s=await api('status');const hadViewer=viewer;
   $('eo-auction-gold').textContent=number(s.stats?.gold);
   updateSoldListings(s.stats?.soldListings,s.stats?.soldListingsPending);
   if(typeof onStats==='function')onStats(s.stats);
   $('eo-connect').disabled=connecting||busy||s.state!=='inactive'||!!s.viewer||['running','stopping'].includes(s.job?.status);setStopping(stopRequested||s.job?.status==='stopping');
   const presentation=playtestPresentation(s,{starting:busy||connecting,checks:inactiveChecks,hasFrame:!!frameURL,freshFrame:!!frameURL&&performance.now()-lastFrameAt<5000});
   inactiveChecks=presentation.checks;const inactive=presentation.inactive;
   if(inactive||['stopped','failed','finished','stopped or failed'].includes(s.job?.status))startCue?.cancel();
   viewer=!inactive&&(s.viewer||s.state==='reconnecting'||viewer);
   if(viewer&&!hadViewer)scheduleFrame();
   $('eo-status').textContent=s.state==='reconnecting'?'Reconnecting to playtest…':'';
   if(inactive){$('eo-empty').textContent=presentation.blocker?presentation.text:'No active playtest. Start playtest or choose a hunt in Actions.';if(frameURL){URL.revokeObjectURL(frameURL);frameURL=null;$('eo-frame').removeAttribute('src');}lastSnapshot=null;}
   else if(!frameURL)$('eo-empty').textContent=presentation.text;
   $('eo-empty').hidden=!!frameURL;$('eo-frame').hidden=!frameURL;
   if(s.stats||s.telemetry){lastSnapshot={...s,stats:s.stats||lastSnapshot?.stats,telemetry:s.telemetry||lastSnapshot?.telemetry};metrics(lastSnapshot);}
   else if(inactive)metrics(s);
   renderActivity(inactive?null:s.telemetry,inactive?'inactive':s.state==='inactive'?'reconnecting':s.state,presentation.waiting?presentation.text:null);
   const sessionStatus=presentation.text;
   const jobStatus=s.job
    ? `${sessionStatus} · ${s.job.target} · ${s.job.status==='running'?'runner active':s.job.status}`
    : sessionStatus;
   if($('eo-job').textContent!==jobStatus)$('eo-job').textContent=jobStatus;
   const output=s.job?.output||(s.job?'Waiting for run output.':'No output from a Home Hub task.');
   const log=$('eo-output');
   if(log.textContent!==output){
    const atEnd=log.scrollHeight-log.clientHeight-log.scrollTop<16;
    log.textContent=output;
    if(atEnd)log.scrollTop=log.scrollHeight;
   }
   $('eo-handoff').textContent=stopping?'Stopping playtest…'
    :s.job?.status==='stopped'&&!viewer?'Stopped. Phone can connect.'
    :s.job?.status==='shutdown failed'?'Stop failed. See Actions.'
    :presentation.blocker||sessionStatus;
   $('eo-start').disabled=busy||stopping||connecting||$('eo-target').disabled;
   loadCatalog();
   void retryMarketOnLive(s,inactive);
  }catch{$('eo-connect').disabled=true;renderActivity(null,'reconnecting');inactiveChecks=0;$('eo-empty').textContent='Unable to connect. Retrying…';$('eo-empty').hidden=!!frameURL;$('eo-status').textContent='Unable to reach your Mac';$('eo-job').textContent='Connection lost. Playtest status unknown.';$('eo-handoff').textContent='Connection lost. Status unknown.';}finally{statusBusy=false;}
 }
 let frameTimer,frameBusy=false,probeFrame=true,catalogPending,catalogCheckedAt=0;
 const gameImage=$('eo-frame'),gameFrame=gameImage.parentElement;
 let startGeneration=0,startCue,lastFrameAt=0;
 const cue=()=>startCue||(startCue=window.HubPlaytestStart?.create(gameFrame));
 // Watch is a fixed, viewport-filling pane. Its retained workspace/screen
 // visibility is authoritative; intersection callbacks can remain false after mounting.
 const watchVisible=()=>!document.hidden&&!gameImage.closest('.app-screen')?.hidden;
 function scheduleFrame(delay=0){
  gameFrame.dataset.streamVisibility=[!document.hidden,!gameImage.closest('.app-screen')?.hidden,!!viewer,!!token].join(',');
  clearTimeout(frameTimer);
  if(token&&!frameBusy&&watchVisible()&&(viewer||probeFrame))frameTimer=setTimeout(frame,delay);
 }
 async function frame(){
  if(!watchVisible()||(!viewer&&!probeFrame))return;
  gameFrame.dataset.streamPhase='requesting';frameBusy=true;const requestedGeneration=startGeneration;const probing=probeFrame;probeFrame=false;
  try{
   const bounds=gameFrame.getBoundingClientRect();
   const query=new URLSearchParams({width:Math.round(bounds.width),height:Math.round(bounds.height)});
   const r=await authorizedFetch('/api/endless/frame?'+query,{signal:AbortSignal.timeout(8000)});
   if(!r.ok)throw Error('Spectator frame is not ready');
   const next=URL.createObjectURL(await r.blob());
   const image=new Image();image.src=next;
   try{await image.decode();}catch(error){URL.revokeObjectURL(next);throw error;}
   if(!watchVisible()||(!viewer&&!probing)){URL.revokeObjectURL(next);return;}
   gameFrame.dataset.streamPhase='live';viewer=true;gameImage.src=next;
   if(frameURL)URL.revokeObjectURL(frameURL);
   frameURL=next;lastFrameAt=performance.now();$('eo-empty').hidden=true;gameImage.hidden=false;$('eo-status').textContent='';
   // Present the decoded game image first. Never run READY over a loading/empty state.
   requestAnimationFrame(()=>requestAnimationFrame(()=>{
    if(watchVisible()&&frameURL&&!gameImage.hidden)startCue?.frameReady(requestedGeneration);
   }));
  }catch(error){
   gameFrame.dataset.streamPhase='retry: '+error.message;
   if(watchVisible()&&viewer){
    if(!frameURL){$('eo-empty').textContent='Connecting to playtest…';$('eo-empty').hidden=false;}
    else $('eo-status').textContent='Reconnecting…';
   }
  }finally{frameBusy=false;scheduleFrame(500);}
 }
 async function loadCatalog(force=false){
  if(!token||document.hidden||$('eo-form').closest('.app-screen')?.hidden)return;
  if(catalogPending)return catalogPending;
  if(!force&&Date.now()-catalogCheckedAt<30000)return;
  catalogPending=(async()=>{
   try{const latest=await api('catalog');catalogCheckedAt=Date.now();if(JSON.stringify(latest)!==JSON.stringify(catalog)){catalog=latest;targets();}}
   catch(e){$('eo-error').textContent=e.message;}
  })();
  try{await catalogPending;}finally{catalogPending=null;}
 }
 function updateScreen(){if(!watchVisible())startCue?.cancel();scheduleFrame();loadCatalog(true);}
 window.addEventListener('hub:playtest-screen',updateScreen);
 document.addEventListener('visibilitychange',()=>{
  scheduleFrame();
  if(document.hidden)startCue?.cancel();else {status();loadCatalog(true);}
 });

 const market=$('eo-auction'),mode=$('eo-auction-mode'),item=$('eo-auction-item'),price=$('eo-auction-price');
 const results=$('eo-auction-results'),review=$('eo-auction-review'),marketStatus=$('eo-auction-status');
 const marketActions={browse:'Buy',sell:'List for sale',proceeds:'Collect proceeds',gifts:'Claim item'};
 const marketLabels={browse:'Refresh',sell:'Refresh'};
 let collectionBusy=false,collectionRows=[],collectionKind=null,collectionBlocked=true,collectionBatchReview=null;
 let marketBusy=false,marketChecking=false,marketLoading=false,marketAvailable=false,selectedOffer=null;
 let marketRetryAt=0,marketRetryDelay=2000;
 function resetMarketRetry(){marketRetryAt=0;marketRetryDelay=2000;}
 function planMarketRetry(){
  marketRetryAt=Date.now()+marketRetryDelay;
  marketRetryDelay=Math.min(marketRetryDelay*2,15000);
 }
 let activeMarketRun=null,waitingForMarket=false;
 function showMarketSync(){
  waitingForMarket=true;
  marketStatus.textContent=lastOwnedResponse&&mode.value==='sell'?'Updating market… Showing last checked listings.':'Updating market…';
  syncMarketControls();
 }
 function retryMarketOnLive(state,inactive=false){
  activeMarketRun=inactive?false:!!(state.viewer||state.state==='live'||state.state==='reconnecting'||state.job?.status==='running');
  if(inactive&&waitingForMarket){
   waitingForMarket=false;marketAvailable=false;
   marketStatus.textContent='No active playtest.';
   syncMarketControls();
  }
  if(!marketRetryAt||Date.now()<marketRetryAt||state.state!=='live'||!state.viewer
   ||document.hidden||market.hidden||market.closest('.app-screen')?.hidden
   ||marketBusy||marketChecking||marketLoading||collectionBusy)return;
  marketRetryAt=0;
  return loadMarketView();
 }
 let itemCatalog,selectedItem,itemNames;
 let loadedOffers=[],loadedType=null,loadedBlocked=false,loadedEmptyText='';
 let listingCount=null,listingLimit=10,catalogPage=0,lastOwnedResponse=null;
 const collections=$('eo-auction-collections'),collectionList=$('eo-auction-collection-rows'),collectAll=$('eo-auction-collect-all');
 const collectionSwitch=$('eo-auction-collection-switch');
 const buyCatalog=$('eo-auction-buy-catalog'),owned=$('eo-auction-owned'),ownedRows=$('eo-auction-owned-rows');
 function sellFull(){return Number.isInteger(listingCount)&&listingCount>=listingLimit;}
 function renderOwned(response){
  if(response.status!=='ready'||!Array.isArray(response.listings)){
   const reason=response.message||'The playtest returned no verified listing data.';
   if(lastOwnedResponse){renderOwned(lastOwnedResponse);$('eo-auction-owned-status').textContent='Refresh failed: '+reason+' Showing the last loaded listings.';return;}
   listingCount=null;$('eo-auction-slots').textContent='Listing count unavailable';
   $('eo-auction-owned-status').textContent=reason;
   ownedRows.replaceChildren();const empty=document.createElement('li');empty.textContent='Listings unavailable. Refresh to try again.';ownedRows.append(empty);return;
  }
  lastOwnedResponse=response;
  listingLimit=Number.isInteger(response.listingLimit)&&response.listingLimit>0?response.listingLimit:10;
  const activeCount=Array.isArray(response.listings)?response.listings.length:null;
  const totalCount=Number.isInteger(response.listingCount)?response.listingCount:null;
  // Older owners expose active rows but omit sold rows from this response.
  // Show the confirmed active count; do not invent an exact occupied total.
  listingCount=totalCount??(activeCount!==null&&activeCount>=listingLimit?activeCount:null);
  $('eo-auction-slots').textContent=totalCount!==null?totalCount+' / '+listingLimit+' listings':activeCount!==null?activeCount+' / '+listingLimit+' active listings':'Slots unknown';
  $('eo-auction-owned-status').textContent=sellFull()?'All '+listingLimit+' slots are occupied.':totalCount===null&&activeCount!==null?'Sold listings awaiting collection may also occupy slots.':listingCount===null?'Current listings could not be checked yet.':activeCount?'':'No active listings.';
  ownedRows.replaceChildren();showOffers(response.listings||[],'listings',true,ownedRows);
  if(!response.listings?.length){const empty=document.createElement('li');empty.className='eo-market-empty';empty.textContent=marketEmptyText({...response,rows:response.listings},'listings');ownedRows.append(empty);}
 }
 const sellFilter=$('eo-auction-sell-filter'),sellSearch=$('eo-auction-sell-search'),filterStatus=$('eo-auction-filter-status');
 function catalogItems(){return itemCatalog??=JSON.parse($('eo-auction-catalog').content.textContent);}
 function itemIdentity(offer){
  if(Number.isInteger(offer.itemId)&&offer.itemId>1&&offer.itemId<=64008)return offer.itemId;
  itemNames??=catalogItems().reduce((names,[id,name])=>{names.set(name,names.has(name)?null:id);return names;},new Map());
  return itemNames.get(offer.name);
 }
 function itemIcon(id){
  if(!Number.isInteger(id)||id<2||id>64008)return null;
  const img=document.createElement('img');img.className='eo-item-icon';
  img.alt='';img.width=32;img.height=32;img.loading='lazy';img.decoding='async';
  img.src='/eo-item-icons/'+id+'.png';img.onerror=()=>{img.hidden=true;};return img;
 }
 function filteredOffers(offers,query){
  const text=query.trim().toLocaleLowerCase();return text?offers.filter(offer=>offer.name.toLocaleLowerCase().includes(text)):offers;
 }
 function resetOffers(){loadedOffers=[];loadedType=null;loadedEmptyText='';results.replaceChildren();filterStatus.textContent='';}
 function renderOffers(){
  const offers=loadedType==='sell'?filteredOffers(loadedOffers,sellSearch.value):loadedOffers;
  results.replaceChildren();showOffers(offers,loadedType,loadedBlocked);
  if(!offers.length&&loadedType){const empty=document.createElement('li');empty.className='eo-market-empty';empty.textContent=loadedType==='sell'&&sellSearch.value.trim()?'No matching sellable items.':loadedEmptyText;results.append(empty);}
  filterStatus.textContent=loadedType==='sell'&&sellSearch.value.trim()?(offers.length?offers.length+' of '+loadedOffers.length+' items':'No matching sellable items.') : '';
 }
 sellSearch.addEventListener('input',()=>{clearReview();renderOffers();});
 function matchingItems(query){
  const text=query.trim().toLocaleLowerCase();
  const rows=catalogItems().filter(entry=>!text||entry[1].toLocaleLowerCase().includes(text));
  return rows.sort((a,b)=>{
   const rank=entry=>entry[1].toLocaleLowerCase()===text?0:entry[1].toLocaleLowerCase().startsWith(text)?1:2;
   return rank(a)-rank(b)||a[1].localeCompare(b[1])||a[0]-b[0];
  });
 }
 const matches=$('eo-auction-matches'),searchStatus=$('eo-auction-search-status');
 function closeMatches(){buyCatalog.hidden=true;}
 function renderCatalogue(){
  const found=matchingItems(item.value),pages=Math.max(1,Math.ceil(found.length/24));
  catalogPage=Math.max(0,Math.min(catalogPage,pages-1));
  matches.replaceChildren();buyCatalog.hidden=false;results.hidden=true;
  $('eo-auction-catalog-count').textContent=found.length+' items';
  $('eo-auction-page').textContent=(catalogPage+1)+' / '+pages;
  $('eo-auction-prev').disabled=catalogPage===0;$('eo-auction-next').disabled=catalogPage>=pages-1;
  searchStatus.textContent=found.length?'Choose an item to see its listings.':'No matching items.';
  const counts=new Map();for(const entry of found)counts.set(entry[1],(counts.get(entry[1])||0)+1);
  for(const entry of found.slice(catalogPage*24,catalogPage*24+24)){
   const row=document.createElement('li'),button=document.createElement('button'),name=document.createElement('span');
   button.type='button';button.className='hub-utility-tool';name.textContent=entry[1]+(counts.get(entry[1])>1?' · #'+entry[0]:'');
   const icon=itemIcon(entry[0]);if(icon)button.append(icon);button.append(name);
   button.setAttribute('aria-label','View listings for '+entry[1]);button.onclick=()=>pickItem(entry);
   row.append(button);matches.append(row);
  }
 }
 $('eo-auction-prev').onclick=()=>{catalogPage--;renderCatalogue();};
 $('eo-auction-next').onclick=()=>{catalogPage++;renderCatalogue();};
 async function pickItem(entry){
  selectedItem=entry;item.value=entry[1];
  if(!marketAvailable&&!await checkMarket())return;
  closeMatches();results.hidden=false;
  searchStatus.textContent='';syncMarketControls();await loadMarketView();
 }
 item.addEventListener('input',()=>{
  selectedItem=null;resetOffers();clearReview();catalogPage=0;renderCatalogue();syncMarketControls();
 });
 item.addEventListener('keydown',event=>{
  if(event.key==='ArrowDown'&&!buyCatalog.hidden){event.preventDefault();matches.querySelector('button')?.focus();}
  if(event.key==='Escape'&&!buyCatalog.hidden){event.preventDefault();item.value='';catalogPage=0;renderCatalogue();}
 });
 matches.addEventListener('keydown',event=>{
  if(event.key==='Escape'){event.preventDefault();closeMatches();item.focus();return;}
  const offset={ArrowDown:1,ArrowUp:-1}[event.key];
  if(!offset)return;
  event.preventDefault();
  const keys=[...matches.querySelectorAll('button')],index=keys.indexOf(event.target)+offset;
  (keys[index]||item).focus();
 });

 function setMarketVisible(visible,tool=visible?'market':'run'){
  market.hidden=tool!=='market';$('eo-task-run-form').hidden=tool!=='run';
  if(market.hidden)resetMarketRetry();
  $('chat').hidden=tool!=='codex';
  $('eo-task-codex')?.setAttribute('aria-pressed',String(tool==='codex'));
  const panel=market.closest('.playtest-controls');panel.dataset.taskTool=tool;
  panel.querySelector('.eo-run-panel').hidden=tool!=='run';
  $('eo-task-market').setAttribute('aria-pressed',String(visible));
  $('eo-task-run').setAttribute('aria-pressed',String(tool==='run'));
 }
 async function checkMarket(){
  if(marketChecking)return false;
  marketChecking=true;syncMarketControls();marketStatus.textContent='Connecting to Auction Market…';
  try{const result=await api('auction');marketAvailable=result.status==='available';marketStatus.textContent=marketAvailable?'':result.message||'Market connection unavailable. Refresh to retry.';}
  catch(error){marketAvailable=false;marketStatus.textContent=error.message||'Could not connect. Refresh to retry.';}
  finally{marketChecking=false;if(!marketAvailable&&activeMarketRun)showMarketSync();syncMarketControls();}
  return marketAvailable;
 }
 $('eo-task-market').onclick=async()=>{
  setMarketVisible(true);if(marketBusy||marketChecking||marketLoading||collectionBusy)return;
  await checkMarket();await activateMarketView(false);
 };
 $('eo-task-run').onclick=()=>setMarketVisible(false);
 window.addEventListener('hub:action-tool',event=>setMarketVisible(false,event.detail));
 const reviewDialog=$('eo-review-dialog'),stackChoice=$('eo-stack');
 reviewDialog.oncancel=event=>{event.preventDefault();$('eo-auction-cancel').onclick();};
 function clearReview(){
  if(reviewDialog.open)reviewDialog.close();
  selectedOffer=null;review.hidden=true;price.value='';
 }
 function syncMode(){
  $('eo-auction-collections-title').textContent='Sale proceeds';
  globalThis.HubControlLabels.set(collectionSwitch,'Purchased items');
  collections.hidden=mode.value!=='sell';collectionRows=[];collectionKind=null;collectionBatchReview=null;collectionBlocked=true;collectionList.replaceChildren();$('eo-auction-collections-status').textContent='Loading collections…';collectAll.disabled=true;
  const buy=mode.value==='browse';
  $('eo-auction-item-field').hidden=!buy;item.disabled=!buy;
  sellFilter.hidden=mode.value!=='sell';owned.hidden=mode.value!=='sell';
  results.hidden=false;listingCount=null;ownedRows.replaceChildren();
  globalThis.HubControlLabels.set($('eo-auction-load'), marketLabels[mode.value]);
  closeMatches();resetOffers();clearReview();syncMarketControls();
 }
 async function activateMarketView(recheck=true){
  if(mode.value==='browse'){selectedItem=null;item.value='';catalogPage=0;renderCatalogue();syncMarketControls();return;}
  if(recheck&&!marketBusy&&!marketChecking)await checkMarket();
  if(marketAvailable&&!marketBusy&&!marketChecking)await loadMarketView();
  else if(!marketAvailable&&mode.value==='sell'){
   if(!waitingForMarket)$('eo-auction-collections-status').textContent=marketStatus.textContent||'Market connection unavailable. Refresh to retry.';
   planMarketRetry();
  }
 }
 mode.onchange=async()=>{resetMarketRetry();syncMode();await activateMarketView();};
 $('eo-auction-cancel').onclick=()=>{
  const trigger=selectedOffer?.button;
  clearReview();trigger?.focus({preventScroll:true});
 };
 function syncMarketControls(){
  const pending=marketBusy||marketChecking||marketLoading||collectionBusy;
  mode.disabled=pending;
  item.disabled=pending||mode.value!=='browse';
  const unavailable=pending||waitingForMarket||!marketAvailable;
  collectAll.disabled=unavailable||collectionBlocked||!collectionRows.length||
   (collectionKind==='proceeds'&&!collectionBatchReview);
  $('eo-auction-load').disabled=pending||(mode.value==='browse'&&!selectedItem);
  collectionSwitch.disabled=pending||!marketAvailable;
  for(const button of market.querySelectorAll('#eo-auction-results button,#eo-auction-collection-rows button'))button.disabled=unavailable;
  $('eo-auction-confirm').disabled=unavailable||(selectedOffer?.type==='sell'&&(sellFull()||!selectedOffer.offer.review));
 }
 function setMarketBusy(value){marketBusy=value;syncMarketControls();}
 async function marketRequest(payload,announce=true){

  setMarketBusy(true);
  if(announce&&!collectionBusy)marketStatus.textContent=payload.mode==='confirm'?'Submitting auction action…':'Loading market…';
  try{return await api('auction',payload);}
  catch{return {status:'unavailable',message:'Auction Market did not respond. Review the current market before trying again.'};}
  finally{setMarketBusy(false);}
 }
 function describe(offer,type){
  const parts=[type==='sell'&&offer.stock<offer.amount?offer.name:offer.amount.toLocaleString()+' × '+offer.name];
  if(offer.price!=null)parts.push(offer.price.toLocaleString()+(type==='proceeds'?' Eons listing price':' Eons total'));
  if(type==='sell'&&Number.isInteger(offer.stock))parts.push(offer.stock.toLocaleString()+' in bag');
  if(offer.seller)parts.push(offer.seller);
  return parts.join(' · ');
 }
 const quantity=$('eo-auction-quantity'),saleSummary=$('eo-auction-sale-summary');
 function supportsMultiListing(offer,snapshot){
  return Boolean(offer.stockId&&snapshot?.sessionId&&Number.isInteger(snapshot.listingCount)&&
    Number.isInteger(snapshot.listingLimit)&&Number.isInteger(offer.stock)&&Number.isInteger(offer.amount)&&offer.amount>0);
 }
 function maxListings(offer,snapshot){
  if(!supportsMultiListing(offer,snapshot))return 1;
  return Math.max(0,Math.min(snapshot.listingLimit-snapshot.listingCount,Math.floor(offer.stock/offer.amount)));
 }
 function updateSaleSummary(){
  if(selectedOffer?.type!=='sell')return;
  const {offer,multiListing}=selectedOffer,count=quantity.valueAsNumber,total=count*offer.amount;
  if(!multiListing){
   saleSummary.textContent='This market session supports one listing at a time. A new playtest enables batch listings and bag counts.';
   return;
  }
  if(!Number.isInteger(count)||count<1||count>Number(quantity.max)){saleSummary.textContent='';return;}
  const parts=[count+' '+(count===1?'listing':'listings')+' × '+offer.amount+' = '+total.toLocaleString()+(total===1?' item':' items')];
  if(Number.isInteger(offer.stock))parts.push(((selectedOffer.bag??offer.stock)-total).toLocaleString()+' left in bag');
  if(Number.isInteger(price.valueAsNumber)&&price.valueAsNumber>=10)parts.push((price.valueAsNumber*count).toLocaleString()+' Eons total asking price');
  saleSummary.textContent=parts.join(' · ');
 }
 quantity.addEventListener('input',updateSaleSummary);
 price.addEventListener('input',updateSaleSummary);
 function groupStock(rows){
  const groups=new Map(),out=[];
  for(const row of rows){
   if(!row.itemId||!row.stockId||!Number.isInteger(row.stock)){out.push(row);continue;}
   const key=row.itemId+':'+row.amount;
   let group=groups.get(key);
   if(!group){
    group={...row,stock:0,stacks:[]};groups.set(key,group);out.push(group);
   }
   group.stock+=row.stock;group.stacks.push(row);
  }
  return out;
 }
 function openReview(offer,type,button,snapshot,group=null){
  const max=type==='sell'?maxListings(offer,snapshot):0;
  const locked=type==='sell'&&(!offer.review||offer.stock<offer.amount||sellFull()||max<1);
  const stacks=group?.stacks||[];
  $('eo-stack-field').hidden=stacks.length<2||locked;
  stackChoice.replaceChildren();
  stacks.forEach((row,index)=>{
   const option=document.createElement('option');
   option.value=String(index);option.textContent='Stack '+(index+1)+' · '+row.stock+(row.stock===1?' item':' items');
   option.disabled=!row.review;option.selected=row===offer;stackChoice.append(option);
  });
  stackChoice.onchange=()=>openReview(stacks[Number(stackChoice.value)],type,button,snapshot,group);
  const multiListing=type==='sell'&&supportsMultiListing(offer,snapshot);
  const chooseCount=!locked&&multiListing&&max>1;
  selectedOffer={offer,type,button,multiListing,locked,bag:group?.stock,occupied:snapshot?.listingCount,sessionId:snapshot?.sessionId};
  quantity.value='1';quantity.max=String(max);quantity.disabled=!chooseCount;quantity.required=chooseCount;
  $('eo-auction-quantity-field').hidden=!chooseCount;
  saleSummary.hidden=type!=='sell';
  $('eo-auction-price-field').hidden=locked||type!=='sell';price.disabled=locked||type!=='sell';price.required=!price.disabled;price.value='';
  const text=$('eo-auction-review-text');text.replaceChildren();
  const icon=itemIcon(itemIdentity(offer));if(icon)text.append(icon);text.append(marketActions[type]+' · '+describe(group||offer,type));
  globalThis.HubControlLabels.set($('eo-auction-confirm'), type==='browse'?'Confirm buy':type==='sell'?'Confirm listing':'Confirm collection');
  globalThis.HubControlLabels.set($('eo-auction-cancel'),locked?'Close':'Cancel');
  $('eo-auction-confirm').hidden=locked;
  $('eo-auction-confirm').disabled=locked;
  if(locked){
   const reasons=[];
   if(offer.stock<offer.amount)reasons.push('Partial listings will be available on the next playtest launch.');
   if(sellFull())reasons.push('All '+listingLimit+' listing slots are occupied.');
   saleSummary.textContent=reasons.join(' ')||'This item is unavailable for listing.';
  }else updateSaleSummary();
  review.hidden=false;
  if(!reviewDialog.open)reviewDialog.showModal?.();
  (locked?$('eo-auction-cancel'):type==='sell'?(max>1?quantity:price):$('eo-auction-confirm')).focus({preventScroll:true});
 }
 function groupListings(offers){
  const groups=new Map();
  for(const offer of offers){
   const key=JSON.stringify([offer.itemId??offer.name,offer.amount,offer.price]);
   const group=groups.get(key);
   if(group){
    group.listings++;
    if(Number.isFinite(offer.remainingMinutes)){
     group.remainingMinutes=Number.isFinite(group.remainingMinutes)?Math.min(group.remainingMinutes,offer.remainingMinutes):offer.remainingMinutes;
    }
   }else groups.set(key,{...offer,listings:1});
  }
  return [...groups.values()];
 }
 function showOffers(offers,type,blocked,container=results){
  for(const offer of type==='listings'?groupListings(offers):offers){
   const li=document.createElement('li'),label=document.createElement('span'),name=document.createElement('span');
   const offerType=offer.kind||type;

   label.className='eo-item-label';name.textContent=describe(offer,offerType);
   if(type==='listings'){
    label.className+=' eo-listing-group';
    const title=document.createElement('strong'),details=document.createElement('small');
    title.textContent=offer.name;
    const detailsParts=[offer.listings+' '+(offer.listings===1?'listing':'listings'),offer.amount.toLocaleString()+' per listing'];
    if(Number.isFinite(offer.price))detailsParts.push(offer.price.toLocaleString()+' Eons each');
    if(Number.isFinite(offer.remainingMinutes)){
     const minutes=Math.max(0,Math.floor(offer.remainingMinutes)),days=Math.floor(minutes/1440),hours=Math.floor(minutes/60)%24;
     const remaining=days?days+'d '+hours+'h':hours?hours+'h '+minutes%60+'m':minutes+'m';
     detailsParts.push((offer.listings>1?'First expires in ':'Expires in ')+remaining);
    }
    details.textContent=detailsParts.join(' · ');
    name.replaceChildren(title,details);
   }
   if(['collectables','proceeds','gifts'].includes(type))name.textContent+=' · '+(offerType==='proceeds'?'Sale proceeds':'Purchased item');
   const icon=itemIcon(itemIdentity(offer));if(icon)label.append(icon);label.append(name);li.append(label);
   const short=type==='sell'&&offer.stock<offer.amount;
   if(type!=='listings'&&(offer.review||short||offer.stacks?.some(row=>row.review))&&!blocked&&marketAvailable){
    const button=document.createElement('button');
    button.type='button';button.className='hub-utility-tool';button.textContent='Review';
    button.dataset.auctionAction=offerType;button.disabled=false;
    button.setAttribute('aria-label','Review '+marketActions[offerType].toLowerCase()+' for '+offer.name);
    button.onclick=async()=>{
     if(button.disabled||marketBusy||marketLoading||collectionBusy)return;
     // A read-only explanation needs no new market token.
     if(offerType==='sell'&&(short||sellFull()||offer.stacks?.every(row=>!row.review))){
      openReview(offer.stacks?.[0]||offer,offerType,button,lastOwnedResponse,offer);
      return;
     }
     // Each market read/confirmation can expire previously rendered review tokens.
     // Refresh only the chosen source before opening a fresh explicit review.
     clearReview();const response=await marketRequest({mode:offerType,...(offerType==='browse'?{item:selectedItem[0]}:{})});
     if(response.status!=='ready'||response.unresolved){marketStatus.textContent=response.message||'Collection could not be verified. Reload collectables.';return;}
     if(offerType==='sell'&&offer.stacks){
      const group=groupStock(response.rows||[]).find(row=>row.stacks&&row.itemId===offer.itemId&&row.amount===offer.amount);
      if(!group){marketStatus.textContent='Inventory changed. Refresh the market.';return;}
      if(Array.isArray(response.listings))renderOwned(response);
      const stack=group.stacks.find(row=>row.review)||group.stacks[0];
      marketStatus.textContent='';openReview(stack,offerType,button,response,group);return;
     }
     const same=(response.rows||[]).filter(row=>offer.listingId!=null?row.listingId===offer.listingId:
      offerType==='sell'&&offer.stockId?row.stockId===offer.stockId&&row.itemId===offer.itemId&&row.amount===offer.amount:
      sameCollection(row,offer));
     if(same.length!==1||!same[0].review){marketStatus.textContent='This entry changed. Refresh the market before continuing.';return;}
     marketStatus.textContent='';openReview(same[0],offerType,button,response);
    };
    li.append(button);
   }
   container.append(li);
  }
 }
 function sameCollection(row,offer){
  return (offer.listingId==null||row.listingId===offer.listingId)&&row.name===offer.name&&row.amount===offer.amount&&row.price===offer.price&&row.itemId===offer.itemId;
 }
 async function readCollection(request,kind,onWait=()=>{}){
  for(const delay of [500,1500,3000,0]){
   const response=await request({mode:kind});
   if(!delay||response.unresolved||!['busy','unavailable'].includes(response.status))return response;
   onWait();
   await new Promise(resolve=>setTimeout(resolve,delay));
  }
 }
 async function collectBatch(request,kind,entries,onProgress=()=>{}){
  let confirmed=0,skipped=0;
  for(const entry of entries){
   const fresh=await readCollection(request,kind,()=>onProgress({confirmed,waiting:true}));
   if(fresh.status!=='ready'||fresh.unresolved||!Array.isArray(fresh.rows)){
    return {confirmed,message:fresh.message||'The remaining entries could not be checked.'};
   }
   const matches=fresh.rows.filter(row=>sameCollection(row,entry));
   if(matches.length!==1||!matches[0].review){
    skipped++;
    continue;
   }
   const result=await request({mode:'confirm',review:matches[0].review});
   if(result.status!=='confirmed'){
    return {confirmed,message:result.message||'Collection could not be confirmed.'};
   }
   confirmed++;
   onProgress({confirmed,entry});
  }
  return {confirmed,message:skipped?'Changed or ambiguous entries were left in the list.':''};
 }
 function renderCollections(response,kind,retainOnFailure=false){
  collectionKind=kind;
  if(kind==='proceeds'&&response.status==='ready'&&Array.isArray(response.rows))updateSoldListings(response.rows.length);
  collectionBatchReview=typeof response.batchReview==='string'?response.batchReview:null;
  if(!retainOnFailure||response.status==='ready'&&Array.isArray(response.rows)){
   collectionRows=Array.isArray(response.rows)?response.rows:[];
  }
  collectionBlocked=response.status!=='ready'||!Array.isArray(response.rows)||!!response.unresolved;collections.hidden=false;
  $('eo-auction-collections-title').textContent=kind==='proceeds'?'Sale proceeds':'Purchased items';
  globalThis.HubControlLabels.set(collectionSwitch,kind==='proceeds'?'Purchased items':'Sale proceeds');
  $('eo-auction-collections-status').textContent=collectionBlocked?(response.message||(response.unresolved?'Waiting for the game to verify an earlier collection.':'Collections could not be checked.')):collectionRows.length?(kind==='proceeds'&&!collectionBatchReview?'Bulk collection needs a playtest with the updated market support.':''):kind==='proceeds'?'No sale proceeds to collect.':'Nothing to collect.';
  collectionList.replaceChildren();showOffers(collectionRows,kind,collectionBlocked,collectionList);syncMarketControls();
 }
 collectionSwitch.onclick=async()=>{
  if(collectionSwitch.disabled||mode.value!=='sell')return;
  clearReview();
  const kind=collectionKind==='gifts'?'proceeds':'gifts';
  renderCollections({status:'busy',message:'Checking collections…'},kind);
  marketLoading=true;syncMarketControls();
  try{
   const response=await readCollection(payload=>marketRequest(payload,false),kind);
   if(kind==='proceeds'&&response.status==='ready')renderOwned(response);
   renderCollections(response,kind);
  }finally{marketLoading=false;syncMarketControls();}
 };
 collectAll.onclick=async()=>{
  if(collectAll.disabled||marketBusy||collectionBusy||!marketAvailable)return;
  const kind=collectionKind,entries=[...collectionRows];
  const collectionStatus=$('eo-auction-collections-status');
  const spinner=$('eo-auction-collection-spinner');
  clearReview();collectionBusy=true;spinner.hidden=false;syncMarketControls();
  let confirmed=0,summary,progressTimer;
  function progress(update){
   confirmed=update.confirmed;
   if(update.entry){
    const index=collectionRows.indexOf(update.entry);
    if(index>=0){
     collectionList.children[index]?.remove();
     collectionRows.splice(index,1);
    }
   }
   collectionStatus.textContent=(update.waiting?'Waiting for Auction Market… ':'Collecting… ')+confirmed+' of '+entries.length+' collected.';
  }
  try{
   if(kind==='proceeds'){
    collectionStatus.textContent='Collecting '+entries.length+' sold '+(entries.length===1?'listing…':'listings…');
    let displayedReceipts=0;
    progressTimer=setInterval(()=>{
     if(market.hidden||market.closest('.app-screen')?.hidden)return;
     void status(stats=>{
      if(!progressTimer)return;
      const progress=stats?.saleProceeds;
      if(progress?.total!==entries.length||!Number.isInteger(progress.received)||
         progress.received<=displayedReceipts||progress.received>entries.length)return;
      displayedReceipts=progress.received;
      const note=displayedReceipts===entries.length?' Checking listings…':'';
      collectionStatus.textContent=displayedReceipts+' of '+entries.length+' payments received.'+note;
     });
    },650);
    const result=await marketRequest({mode:'collect-proceeds',review:collectionBatchReview});
    clearInterval(progressTimer);
    progressTimer=null;
    if(result.status==='confirmed'&&result.snapshot){
     const snapshot=result.snapshot;
     renderOwned(snapshot);
     renderCollections({...snapshot,rows:snapshot.proceeds},'proceeds');
     renderMarketResults(snapshot,'sell');
     summary=result.confirmed+' of '+entries.length+' collected.';
    }else if(['rejected','busy'].includes(result.status)){
     await loadMarketView(true);
     summary=result.message||'Collection could not start. The list has been updated.';
    }else{
     const receipts=Number.isInteger(result.receipts)?result.receipts:0;
     summary=(receipts?receipts+' of '+entries.length+' payment receipts received. ':'')+
      (result.message||'Collection could not be verified. Check listings and your balance before collecting again.');
     renderCollections({status:'unconfirmed',message:summary},'proceeds',true);
    }
   }else{
    progress({confirmed:0});
    const result=await collectBatch(marketRequest,kind,entries,progress);
    summary=[result.confirmed+' of '+entries.length+' collected.',result.message].filter(Boolean).join(' ');
    await loadMarketView(true);
   }
  }catch{
   summary=confirmed+' of '+entries.length+' collected. The latest market state is unavailable.';
  }finally{
   const note=collectionStatus.textContent;
   collectionStatus.textContent=[summary,collectionBlocked&&note!==summary?note:''].filter(Boolean).join(' ');
   if(progressTimer)clearInterval(progressTimer);
   progressTimer=null;
   spinner.hidden=true;collectionBusy=false;
   syncMarketControls();
   void status();
  }
 };
 function marketEmptyText(response,type){
  if(response.status!=='ready'||!Array.isArray(response.rows))return response.message||'Listings could not be checked. Please try again.';
  if(response.unresolved)return 'An earlier action needs reconciliation. Listings are not yet confirmed.';
  return type==='collectables'?'Nothing to collect.':type==='sell'?'No sellable items available.':'No listings available.';
 }
 function renderMarketResults(response,type){
  const offers=Array.isArray(response.rows)?response.rows:[];
  loadedEmptyText=marketEmptyText(response,type);
  marketStatus.textContent=response.message||(response.unresolved?'An earlier action needs reconciliation. Results are read-only.':offers.length?(type==='browse'?'Review a result to continue.':''):loadedEmptyText);

  loadedOffers=type==='sell'?groupStock(offers):offers;loadedType=type;loadedBlocked=response.unresolved;renderOffers();
 }
 async function loadMarketView(afterCollection=false){
  if(marketBusy||marketLoading||collectionBusy&&!afterCollection)return;
  marketLoading=true;
  syncMarketControls();
  try{
   const read=kind=>marketRequest({mode:kind});
   if(!marketAvailable&&!await checkMarket()){planMarketRetry();return;}
   const type=mode.value;
   if(type==='browse'&&!selectedItem){searchStatus.textContent='Choose an item from the matches first.';return;}
   clearReview();closeMatches();results.hidden=false;
   const response=type==='sell'?await read('sell'):await marketRequest({mode:'browse',item:selectedItem[0]});
   if(!response.unresolved&&['busy','unavailable','unconfirmed'].includes(response.status)
      &&(activeMarketRun||activeMarketRun===null&&response.status==='busy')){
    showMarketSync();planMarketRetry();return;
   }
   waitingForMarket=false;
   if(type==='sell'){
    renderOwned(response);
    const kind=collectionKind==='gifts'?'gifts':'proceeds';
    // A Sell snapshot includes listings and proceeds. Keep the selected
    // collection source and only ask for a second snapshot when needed.
    const noSold=Array.isArray(response.listings)&&Number.isInteger(response.listingCount)&&response.listingCount===response.listings.length;
    const collection=response.status!=='ready'?response
      :kind==='gifts'?await read('gifts')
      :Array.isArray(response.proceeds)?{...response,rows:response.proceeds}
      :noSold?{...response,rows:[]}:await read('proceeds');
    renderCollections(collection,kind,true);
   }
   if(!response.unresolved&&['busy','unavailable','unconfirmed'].includes(response.status)){
    planMarketRetry();
    if(loadedType===type){
     loadedBlocked=true;
     marketStatus.textContent=response.message||'Waiting for Auction Market…';
     renderOffers();
    }else renderMarketResults(response,type);
   }else{
    resetMarketRetry();
    renderMarketResults(response,type);
   }
  }finally{
   marketLoading=false;
   syncMarketControls();
  }
 }
 $('eo-auction-form').onsubmit=async event=>{event.preventDefault();await loadMarketView();};
 let nextListingAt=0;
 async function submitListings(request,{offer,sessionId,count,pricePerListing,occupied},onProgress){
  let row=offer,confirmed=0,snapshot;
  function nextLot(fresh){
   if(fresh.status!=='ready'||fresh.unresolved||fresh.sessionId!==sessionId){
    return fresh.message||'The market session changed or the listings could not be verified.';
   }
   const matches=fresh.rows?.filter(candidate=>candidate.itemId===offer.itemId&&candidate.stockId===offer.stockId&&candidate.amount===offer.amount);
   row=matches?.length===1?matches[0]:null;
   if(!row?.review||maxListings(row,fresh)<count-confirmed)return 'The available inventory or listing slots changed.';
  }
  while(confirmed<count){
   const remaining=nextListingAt-Date.now();
   if(remaining>0){
    onProgress(confirmed,'market');
    await new Promise(resolve=>setTimeout(resolve,remaining));
   }
   let result;
   for(let attempt=0;attempt<4;attempt++){
    onProgress(confirmed);
    result=await request({mode:'confirm',review:row.review,price:pricePerListing},false);
    // Only definitive refusals get a fresh review. Unknown receipts stop the batch.
    const throttle=result.message==='Auction queries are too fast. Wait before requesting again.';
    const combat=result.message==='Combat is active. Confirm the transaction again after reaching safety.';
    if(result.status!=='rejected'||(!combat&&!throttle)||!offer.stockId||!sessionId||attempt===3)break;
    onProgress(confirmed,combat?'combat':'market');
    if(throttle)await new Promise(resolve=>setTimeout(resolve,12000));
    const before=row;
    const fresh=await readCollection(payload=>request(payload,false),'sell');
    const error=nextLot(fresh);
    if(throttle&&(!Number.isInteger(before.stock)||row?.stock!==before.stock||
        !Number.isInteger(occupied)||fresh.listingCount!==occupied+confirmed)){
     return {confirmed,message:'Inventory or listings changed during cooldown. Review the updated market.'};
    }
    if(error)return {confirmed,message:error};
    await new Promise(resolve=>setTimeout(resolve,12000));
   }
   nextListingAt=Date.now()+12000;
   if(result.status!=='confirmed')return {confirmed,message:result.message||'A listing could not be confirmed.'};
   confirmed++;
   snapshot=result.snapshot;
   if(confirmed===count)break;
   const fresh=snapshot??await request({mode:'sell'},false);
   const error=nextLot(fresh);
   if(error)return {confirmed,message:error};
  }
  return {confirmed,snapshot};
 }
 review.onsubmit=async event=>{
  event.preventDefault();if(marketBusy||marketLoading||collectionBusy||!marketAvailable||!selectedOffer||selectedOffer.locked)return;
  const {offer,type,sessionId,occupied:selectedSlots}=selectedOffer;
  if(type==='sell'){
   const count=quantity.valueAsNumber,pricePerListing=price.valueAsNumber;
   if(sellFull()||!Number.isInteger(count)||count<1||count>Number(quantity.max)||
      !Number.isInteger(pricePerListing)||pricePerListing<10||pricePerListing>2147483647)return;
   clearReview();resetMarketRetry();marketLoading=true;syncMarketControls();
   let outcome;
   try{
    outcome=await submitListings(marketRequest,{offer,sessionId,count,pricePerListing,occupied:selectedSlots},(confirmed,waiting)=>{
     marketStatus.textContent=waiting
      ?confirmed+' of '+count+' confirmed. '+(waiting==='combat'?'Waiting for a break in combat…':'Waiting for Auction Market…')
      :'Listing '+(confirmed+1)+' of '+count+'…';
    });
   }finally{marketLoading=false;syncMarketControls();}
   if(outcome.snapshot?.status==='ready'&&collectionKind!=='gifts'){
    const snapshot=outcome.snapshot;
    renderOwned(snapshot);
    renderCollections({...snapshot,rows:snapshot.proceeds},'proceeds');
    renderMarketResults(snapshot,'sell');
   }else await loadMarketView();
   const progress=outcome.confirmed+' of '+count+' '+(count===1?'listing':'listings')+' confirmed.';
   marketStatus.textContent=[progress,outcome.message].filter(Boolean).join(' ');
   await status();
   $('eo-auction-load').focus({preventScroll:true});
   return;
  }
  const payload={mode:'confirm',review:offer.review};
  clearReview();resetOffers();
  const response=await marketRequest(payload);
  marketStatus.textContent=response.message;await status();
  $('eo-auction-load').focus({preventScroll:true});
 };
 syncMode();setMarketVisible(false);
 $('eo-kind').onchange=targets;$('eo-target').onchange=maps;
 async function replaceRun(selection){
  const latest=await api('catalog');
  const selected=latest[selection.kind]?.find(row=>row.id===selection.target);
  if(!selected?.maps.some(row=>String(row.id)===String(selection.map)))throw Error('This selection changed. Refresh the hunt list and choose again.');
  const current=await api('status');
  if(current.state==='inactive'&&!current.viewer&&!['running','stopping'].includes(current.job?.status))return api('start',selection);
  $('eo-job').textContent='Stopping current playtest before starting the new selection…';
  await api('stop',{});
  const deadline=Date.now()+100000;
  while(Date.now()<deadline){
   const state=await api('status');
   if(state.job?.status==='stopped')return api('start',selection);
   if(['shutdown failed','failed','stopped or failed'].includes(state.job?.status))throw Error('The current playtest could not stop safely. The new selection was not started.');
   await new Promise(resolve=>setTimeout(resolve,750));
  }
  throw Error('Still waiting for the current playtest to stop. The new selection was not started.');
 }
 $('eo-form').onsubmit=async e=>{e.preventDefault();if(busy||stopping||connecting)return;busy=true;const generation=startGeneration+1;cue()?.cancel();window.HubPlaytestStart?.preload().catch(()=>{});maps();$('eo-error').textContent='';$('eo-job').textContent='Starting playtest…';const selection={kind:$('eo-kind').value,target:$('eo-target').value,map:$('eo-map').value};
  if(selection.kind==='farm'&&selection.map==='666')selection.useHallHats=true;
  try{await replaceRun(selection);startGeneration=generation;inactiveChecks=0;$('eo-empty').textContent='Starting playtest…';location.hash='watch';cue()?.begin(generation);await status();scheduleFrame();}catch(e){startCue?.cancel();$('eo-error').textContent=e.message;$('eo-job').textContent='Could not start playtest.';}finally{busy=false;maps();}};
 $('eo-connect').onclick=async()=>{
  if(connecting||busy||stopping||$('eo-connect').disabled)return;
  connecting=true;$('eo-stop').disabled=true;$('eo-connect').disabled=true;$('eo-start').disabled=true;
  $('eo-error').textContent='';$('eo-handoff').textContent='Starting playtest…';
  try{await api('playtest/start',{});inactiveChecks=0;await status();scheduleFrame();}
  catch(error){$('eo-error').textContent=error.message;$('eo-handoff').textContent=error.message;}
  finally{connecting=false;await status();}
 };
 $('eo-stop').onclick=async()=>{
  if(connecting)return;
  if(stopping)return;
  startCue?.cancel();stopRequested=true;
  setStopping(true);
  $('eo-start').disabled=true;
  $('eo-error').textContent='';
  $('eo-handoff').textContent='Stopping playtest…';
  try{
   await api('stop',{});
   stopRequested=false;
   await status();
  }catch(error){
   stopRequested=false;
   setStopping(false);
   $('eo-error').textContent=error.message;
   $('eo-handoff').textContent='Stop failed. See Actions.';
   $('eo-start').disabled=busy||$('eo-target').disabled;
  }
 };
 (async()=>{try{await refreshToken();updateScreen();status();setInterval(status,3000);}catch(e){$('eo-error').textContent=e.message;}})();
})();

/* Focused app screens */
(() => {
function createHubScreens(root,entries,{prefix='',initial=entries[0].id,navLabel='Sections',onSelect=()=>{},routing=true}={}){
 const nav=document.createElement('nav');nav.className='screen-nav';nav.setAttribute('aria-label',navLabel);
 const stack=document.createElement('div');stack.className='screen-stack';root.classList.add('screen-host');
 const panels=new Map(),buttons=new Map();let selected=null;
 for(const entry of entries){
  const panel=document.createElement('section');panel.className='app-screen';panel.id='screen-'+prefix.replaceAll('/','-')+entry.id;panel.setAttribute('aria-label',entry.label);panel.tabIndex=0;
  for(const node of entry.nodes.filter(Boolean))panel.append(node);
  const button=document.createElement('button');button.type='button';button.textContent=entry.label;button.setAttribute('aria-controls',panel.id);
  button.onclick=()=>select(entry.id,true);nav.append(button);stack.append(panel);panels.set(entry.id,panel);buttons.set(entry.id,button);
 }
 root.append(stack,nav);
 function current(){const hash=location.hash.slice(1);return hash.startsWith(prefix)?({tasks:'actions',codex:'actions'}[hash.split('/')[0]]||hash.slice(prefix.length).split('/')[0]):null;}
 function select(id,push=false,settled=false){if(!panels.has(id)||buttons.get(id)?.disabled)id=[...buttons].find(([,b])=>!b.disabled&&!b.hidden)?.[0]||initial;
  if(!settled&&selected!==null&&selected!==id&&window.HubTransitionSwap)return window.HubTransitionSwap(()=>select(id,push,true));
  selected=id;
  for(const [key,panel] of panels){panel.hidden=key!==id;buttons.get(key).setAttribute('aria-current',key===id?'page':'false');}
  if(push&&routing&&location.hash!=='#'+prefix+id)location.hash=prefix+id;
  onSelect(id);window.dispatchEvent(new Event('resize'));
 }
 const hash=()=>select(current());if(routing)window.addEventListener('hashchange',hash);
 select(current()||initial);
 return {select,panels,buttons,dispose(){window.removeEventListener('hashchange',hash)}};
}

 const $=id=>document.getElementById(id),main=document.querySelector('main');
 const layout=document.querySelector('.playtest-layout'),viewer=document.querySelector('.spectator-shell'),controls=document.querySelector('.playtest-controls'),stats=document.querySelector('.eo-telemetry'),chat=$('chat');
 const toolNav=controls.querySelector('.eo-task-switch');toolNav.setAttribute('aria-label','Action tools');
 const codexButton=document.createElement('button');codexButton.id='eo-task-codex';codexButton.type='button';codexButton.className='hub-utility-tool';codexButton.textContent='Codex';codexButton.setAttribute('aria-controls','chat');codexButton.setAttribute('aria-pressed','false');
 toolNav.append(codexButton);controls.querySelector('.eo-task-setup').append(chat);
 for(const tool of ['run','market','codex'])$('eo-task-'+tool).addEventListener('click',()=>{location.hash='actions/'+tool;});
 let chatScript;
 const screens=createHubScreens(main,[{id:'watch',label:'Watch',nodes:[viewer]},{id:'actions',label:'Actions',nodes:[controls]}],{
  navLabel:'Playtest screens',
  onSelect(id){
   window.dispatchEvent(new Event('hub:playtest-screen'));
   const tool=location.hash==='#codex'?'codex':location.hash.split('/')[1]||'run';
   if(id==='actions'){
    if(tool==='market'&&controls.dataset.taskTool!=='market')$('eo-task-market').click();
    else if(tool!=='market')window.dispatchEvent(new CustomEvent('hub:action-tool',{detail:tool==='codex'?'codex':'run'}));
   }
   if(id!=='actions'||tool!=='codex'||chatScript)return;
   chatScript=document.createElement('script');chatScript.src='/chat.js';
   chatScript.onerror=()=>{
    chatScript.remove();chatScript=null;
    $('chat-status').textContent='Could not load Codex. Reopen this tab to retry.';
   };
   document.head.append(chatScript);
  }
 });
 screens.buttons.get('actions').id='eo-actions-tab';
 layout.remove();
 viewer.querySelector('.eo-viewer').append($('eo-status'));
 const breakdowns=stats.querySelector('.eo-breakdowns'),metrics=stats.querySelector('.eo-metrics');
 const sidebar=document.createElement('aside');
 sidebar.className='eo-watch-sidebar';
 sidebar.setAttribute('aria-label','Live session stats');
 const sessionData=document.createElement('div');
 sessionData.id='eo-session-data';
 sessionData.append(metrics,breakdowns);
 const activity=document.createElement('section');activity.className='eo-activity';activity.setAttribute('aria-label','Current playtest activity');
 const activityCurrent=document.createElement('span');activityCurrent.id='eo-activity-current';activityCurrent.setAttribute('role','status');activityCurrent.textContent='Checking activity…';
 const activitySummary=document.createElement('p');activitySummary.id='eo-activity-summary';activitySummary.textContent='Waiting for activity times…';activity.append(activityCurrent,activitySummary);
 sidebar.append(activity,sessionData);
 const extra=document.createElement('section');extra.className='eo-extra-stats';extra.setAttribute('aria-label','Activity times');
 const content=document.createElement('div');content.className='eo-extra-content';
 const activityTimes=document.createElement('section'),activityNote=document.createElement('p'),activityRows=document.createElement('dl');
 activityTimes.setAttribute('aria-label','Activity times');activityNote.id='eo-activity-timing-note';activityNote.textContent='Reported time this session';activityRows.id='eo-activity-times';activityTimes.append(activityNote,activityRows);
 content.append(activityTimes);extra.append(content);sessionData.append(extra);
 stats.remove();
 viewer.append(sidebar);
 const stopRow=document.createElement('div');stopRow.className='eo-stop-row';
 stopRow.append($('eo-connect'),$('eo-stop'),$('eo-handoff'));sidebar.append(stopRow);

})();
;

/* Shared Home Hub motion: source-backed geometry, clocks and camera response. */
(() => {
 const clamp=(value,min=-1,max=1)=>Math.max(min,Math.min(max,value));
 function axisAngle(input){const x=clamp(input);return Math.abs(x)<=.4?0:30*(x-Math.sign(x)*.4)/.6;}
 function loopFrame(frame,{start,end,loop}){if(frame<start)return start;if(loop==null)return Math.min(frame,end);return frame<end?frame:loop+(frame-end)%(end-loop);}
 function geometry(width,height){const w=width/height*100,c=w-50;return {w,c,outer:`M42 8H${c}A42 42 0 0 1 ${c} 92H24L5 64Z`,hole:`M46 17H${c}A33 33 0 0 1 ${c+4} 82.8V94H${c-1}V68C${c+23} 64 ${c+23} 32 ${c-2} 31V83H28L14 63Z`,counter:`M${c+4} 43V55C${c+12} 53 ${c+12} 45 ${c+4} 43Z`};}
 function keyValue(keys,time){let k=keys[0];for(const next of keys){if(next.time>time)break;k=next;}if(!k)return 0;if(k.kind==='Constant')return k.p0;const t=clamp(k.duration?(time-k.time)/k.duration:1,0,1);if(k.kind==='Linear')return k.p0+(k.p1-k.p0)*t;return (2*t*t*t-3*t*t+1)*k.p0+(t*t*t-2*t*t+t)*k.d0+(-2*t*t*t+3*t*t)*k.p1+(t*t*t-t*t)*k.d1;}
 const api={axisAngle,loopFrame,geometry,keyValue,camera:{pitch:0,yaw:0},target:{pitch:0,yaw:0}};
 api.ringTracks=[[{"kind":"Linear","time":0,"duration":59,"p0":0.149993896484375,"p1":0},{"kind":"Linear","time":59,"duration":59,"p0":0,"p1":0},{"kind":"Linear","time":118,"duration":1,"p0":0,"p1":0.249969482421875},{"kind":"Linear","time":119,"duration":50,"p0":0.249969482421875,"p1":0},{"kind":"Linear","time":169,"duration":49,"p0":0,"p1":0},{"kind":"Linear","time":218,"duration":1,"p0":0,"p1":0.25},{"kind":"Linear","time":219,"duration":50,"p0":0.25,"p1":0},{"kind":"Constant","time":269,"p0":0}],[{"kind":"Linear","time":0,"duration":29,"p0":0.029998779296875,"p1":0},{"kind":"Constant","time":29,"p0":0},{"kind":"Linear","time":60,"duration":50,"p0":0.20831298828125,"p1":0},{"kind":"Linear","time":110,"duration":39,"p0":0,"p1":0},{"kind":"Linear","time":149,"duration":1,"p0":0,"p1":0.249969482421875},{"kind":"Linear","time":150,"duration":60,"p0":0.249969482421875,"p1":0},{"kind":"Linear","time":210,"duration":39,"p0":0,"p1":0},{"kind":"Linear","time":249,"duration":1,"p0":0,"p1":0.249969482421875},{"kind":"Linear","time":250,"duration":60,"p0":0.249969482421875,"p1":0},{"kind":"Constant","time":310,"p0":0}],[{"kind":"Linear","time":0,"duration":59,"p0":0.149993896484375,"p1":0},{"kind":"Constant","time":59,"p0":0},{"kind":"Linear","time":70,"duration":10,"p0":0.041656494140625,"p1":0},{"kind":"Linear","time":80,"duration":40,"p0":0,"p1":0},{"kind":"Linear","time":120,"duration":0,"p0":0,"p1":0.249969482421875},{"kind":"Linear","time":120,"duration":60,"p0":0.249969482421875,"p1":0},{"kind":"Linear","time":180,"duration":38,"p0":0,"p1":0},{"kind":"Linear","time":218,"duration":2,"p0":0,"p1":0.249969482421875},{"kind":"Linear","time":220,"duration":60,"p0":0.249969482421875,"p1":0},{"kind":"Constant","time":280,"p0":0}]];
 globalThis.HubMelee=api;
 if(typeof document==='undefined')return;
 const base=document.currentScript?.src||location.href;api.ringURL=new URL('melee-assets/ring.png',base).href;
 api.rings=(center,groupClass,waveClass)=>`<g class="${groupClass}" transform="translate(${center} 50)">${[0,1,2].map(i=>`<image class="${waveClass}" data-ring="${i}" x="-36" y="-36" width="72" height="72" href="${api.ringURL}"/>`).join('')}</g>`;
 api.setPointer=(x,y)=>{api.target.yaw=axisAngle(x?Math.sign(x)*(.4+.6*Math.abs(clamp(x))):0);api.target.pitch=axisAngle(y?Math.sign(y)*(.4+.6*Math.abs(clamp(y))):0);};
 const reduced=matchMedia('(prefers-reduced-motion: reduce)');let last=performance.now(),cameraFrame=0;
 const pointer=api.setPointer;api.setPointer=(x,y)=>{pointer(x,y);wakeCamera();};
 let previousStage=null,previousTransform='';
 function wakeCamera(){if(!cameraFrame&&!document.hidden){last=performance.now();cameraFrame=requestAnimationFrame(cameraStep);}}
 function cameraStep(now){cameraFrame=0;const dt=Math.min(Math.max((now-last)/1000,.001),.1);last=now;
  for(const axis of ['pitch','yaw']){const target=reduced.matches?0:api.target[axis];api.camera[axis]+=(target-api.camera[axis])*(1-Math.exp(-dt*12));if(Math.abs(api.camera[axis]-target)<.001)api.camera[axis]=target;}
  const stage=window.HubFeatures?.scene()?.root||(document.body.dataset.activeView==='codex'?document.querySelector('#chat'):null)||document.querySelector('#app-content')||document.querySelector('main');
  if(stage){if(!stage.classList.contains('melee-camera-stage'))stage.classList.add('melee-camera-stage');
   let transform='none';
   if(!reduced.matches&&(api.camera.pitch||api.camera.yaw)){const p=api.camera.pitch*Math.PI/180,y=api.camera.yaw*Math.PI/180,cp=Math.cos(p),sp=Math.sin(p),cy=Math.cos(y),sy=Math.sin(y);const matrix=[cy,sy*sp,sy*cp,0,0,cp,-sp,0,-sy,cy*sp,cy*cp,0,0,0,0,1];const distance=stage.clientHeight/(2*Math.tan(41.53899765*Math.PI/360));transform=`perspective(${distance}px) matrix3d(${matrix.join(',')})`;}
   if(stage!==previousStage||transform!==previousTransform){stage.style.setProperty('--menu-camera',transform);previousStage=stage;previousTransform=transform;}
  }
  if(!document.hidden&&['pitch','yaw'].some(axis=>api.camera[axis]!== (reduced.matches?0:api.target[axis])))cameraFrame=requestAnimationFrame(cameraStep);
 }
 window.addEventListener('resize',wakeCamera);window.addEventListener('hashchange',wakeCamera);document.addEventListener('visibilitychange',wakeCamera);reduced.addEventListener('change',wakeCamera);
 wakeCamera();document.body.classList.add('melee-motion-ready');
 const selected=e=>e.matches('.is-selected,[aria-current=page],[aria-current=true],[aria-selected=true],[aria-pressed=true]');
 const motionRoots=new Set([document]);
 api.watchRoot=root=>{motionRoots.add(root);const observer=new MutationObserver(()=>watch());observer.observe(root,{subtree:true,childList:true,attributes:true,attributeFilter:['class','aria-current','aria-selected','aria-pressed']});watch();return ()=>{observer.disconnect();motionRoots.delete(root);for(const a of timelines)if(a.effect?.target?.getRootNode()===root){a.cancel();timelines.delete(a)}}};api.refreshMotion=()=>watch();
 const ringAnimations=new WeakMap(),known=new WeakMap(),epoch=performance.now(),timelines=new Set();
 reduced.addEventListener('change',()=>{for(const a of timelines){if(!a.effect?.target?.isConnected){a.cancel();timelines.delete(a);}else if(reduced.matches)a.pause();else a.play();}});
 function watch(){for(const a of timelines)if(!a.effect?.target?.isConnected){a.cancel();timelines.delete(a);}
 [...motionRoots].flatMap(root=>[...root.querySelectorAll('.feature-card,.hub-control')]).forEach(control=>{
  const was=known.get(control),is=selected(control)&&control.getClientRects().length>0;if(was===undefined||was!==is){known.set(control,is);control.dataset.motionState=is?'selected':'idle';
   if(is&&was===false&&!reduced.matches){const rim=control.querySelector('.continuous-rim,.hc-rim');rim?.animate([{opacity:.65},{opacity:1}],{duration:10/60*1000,easing:'linear'});}
  }
  control.querySelectorAll('[data-ring]').forEach(ring=>{
   if(!is){const old=ringAnimations.get(ring);if(old){old.cancel();timelines.delete(old);ringAnimations.delete(ring);delete ring.dataset.motionBound;}return;}
   if(ring.dataset.motionBound)return;ring.dataset.motionBound='true';const keys=api.ringTracks[Number(ring.dataset.ring)];
   const frames=Array.from({length:201},(_,i)=>{const scale=keyValue(keys,50+i)/.25*2.15;return {offset:i/200,transform:`scale(${Math.max(0,scale)})`,opacity:scale>.005?1:0};});
   const animation=ring.animate(frames,{duration:200/60*1000,iterations:Infinity,easing:'linear'});animation.currentTime=performance.now()-epoch;timelines.add(animation);ringAnimations.set(ring,animation);if(reduced.matches)animation.pause();
  });
 });}
 let pending=false;new MutationObserver(records=>{if(records.every(r=>r.type==='attributes'&&r.attributeName==='data-motion-state'))return;if(!pending){pending=true;requestAnimationFrame(()=>{pending=false;watch();})}}).observe(document.body,{subtree:true,childList:true,attributes:true,attributeFilter:['class','aria-current','aria-selected','aria-pressed']});
 // A panel transition has an explicit exit, entrance, then idle phase.
 const panel=document.querySelector('.menu-preview'),pane=panel?.querySelector('.preview-pane');let transition=0;
 if(panel&&pane){new MutationObserver(()=>{const ticket=++transition;pane.getAnimations().forEach(a=>a.cancel());panel.dataset.motionState='exit';if(reduced.matches){panel.dataset.motionState='idle';return;}
  const exit=pane.animate([{opacity:1},{opacity:0}],{duration:5/60*1000,fill:'forwards'});
  exit.finished.then(()=>{if(ticket!==transition)return;panel.dataset.motionState='enter';exit.cancel();const enter=pane.animate([{opacity:0,translate:'12px 0'},{opacity:1,translate:'0 0'}],{duration:50/60*1000,easing:'cubic-bezier(.18,.8,.25,1)',fill:'both'});enter.finished.then(()=>{if(ticket===transition){panel.dataset.motionState='idle';enter.cancel();}}).catch(()=>{});}).catch(()=>{});
 }).observe(panel,{attributes:true,attributeFilter:['data-feature']});}
 watch();
})();

/* Shared Home Hub menu drag: pointer input, including mobile implicit capture. */
(() => {
 if(window.hubMenuDragInstalled)return;window.hubMenuDragInstalled=true;
 const capture=document.body;
 let drag=null,suppressClick=false;
 const home=()=>capture.dataset.activeView==='home';
 const clamp=value=>Math.max(-1,Math.min(1,value));
 const move=(x,y)=>HubMelee.setPointer(clamp(x),clamp(y));
 function reset(){
  const previous=drag;drag=null;
  capture.classList.remove('menu-dragging');move(0,0);
  if(previous&&capture.hasPointerCapture(previous.id))capture.releasePointerCapture(previous.id);
 }
 document.addEventListener('pointerdown',event=>{
  if(drag||event.isPrimary===false||
     (event.pointerType!=='touch'&&event.button!==0)||
     (event.composedPath?.()[0]||event.target).closest?.('input,textarea,select,button,summary,[contenteditable=true],[role=button],[role=slider],.portfolio-chart,.business-explorer,audio,video'))return;
  suppressClick=false;drag={id:event.pointerId,x:event.clientX,y:event.clientY,moved:false};
 });
 document.addEventListener('pointermove',event=>{
  if(!drag||drag.id!==event.pointerId)return;
  const dx=event.clientX-drag.x,dy=event.clientY-drag.y;
  if(!drag.moved&&Math.hypot(dx,dy)<7)return;
  // Feature pages reserve vertical touch gestures for their lists and forms.
  if(!drag.moved&&!home()&&event.pointerType==='touch'&&Math.abs(dy)>Math.abs(dx)){reset();return;}
  drag.moved=true;capture.classList.add('menu-dragging');
  // A touch starts with implicit capture on its original target. Transferring it
  // emits lostpointercapture there; only loss from our owner cancels the drag.
  if(!capture.hasPointerCapture(event.pointerId))capture.setPointerCapture(event.pointerId);
  if(event.pointerType==='touch'&&event.cancelable)event.preventDefault();
  move(dx/Math.min(230,innerWidth*.5),dy/Math.min(200,innerHeight*.35));
 },{passive:false});
 document.addEventListener('pointerup',event=>{
  if(!drag||drag.id!==event.pointerId)return;
  suppressClick=drag.moved;reset();
 });
 document.addEventListener('pointercancel',event=>{if(drag?.id===event.pointerId)reset();});
 document.addEventListener('lostpointercapture',event=>{
  if(event.target===capture&&drag?.id===event.pointerId)reset();
 });
 document.addEventListener('click',event=>{
  if(suppressClick&&event.detail!==0){event.preventDefault();event.stopImmediatePropagation();suppressClick=false;}
 },true);
 document.addEventListener('dragstart',event=>{if(drag)event.preventDefault();});
 window.addEventListener('blur',reset);window.addEventListener('hashchange',reset);
})();

/* Sibling pages retain their shell; only the changed content is transitioned. */
(()=>{
 if(window.HubFamilyNavigation)return;
 const reduced=matchMedia('(prefers-reduced-motion: reduce)');let active=null,animation=null,epoch=0;
 function swap(root,update){
  const ticket=++epoch;active?.skipTransition();animation?.cancel();
  const commit=()=>{if(ticket===epoch)return update();};
  if(reduced.matches){commit();return Promise.resolve();}
  if(document.startViewTransition){
   const transition=document.startViewTransition(commit);active=transition;
   transition.finished.catch(()=>{}).finally(()=>{if(active===transition)active=null;});
   return transition.updateCallbackDone;
  }
  commit();const body=root.querySelector(':scope > .finance-body');
  if(body?.animate){animation=body.animate([{opacity:.72},{opacity:1}],{duration:120,easing:'ease-out'});animation.finished.catch(()=>{});}
  return Promise.resolve();
 }
 reduced.addEventListener('change',()=>{if(reduced.matches){active?.skipTransition();animation?.cancel();}});
 window.HubFamilyNavigation={swap};
})();

/* One Finance page shell. Page content fills slots; it never owns the outer grid. */
(()=>{
 if(window.HubFinanceShell)return;
 document.querySelectorAll('.finance-tabs>a:not(.hub-return)').forEach(link=>link.classList.add('hub-nav-tab'));
 function mount(host,{refreshSlot,refreshFeedback,content}={}){
  const existing=host.querySelector(':scope > .finance-body');if(existing&&!content)return existing;
  const source=content||host;
  const body=source.querySelector(':scope > .w,:scope > .wrap')||document.createElement('div');
  if(!body.parentElement)body.append(...source.childNodes);
  body.classList.add('finance-body');
  const header=host.querySelector(':scope > .finance-shell-header')||document.createElement('div');header.className='finance-shell-header';
  const toolbar=header.querySelector(':scope > .finance-toolbar')||document.createElement('div');toolbar.replaceChildren();toolbar.className='finance-toolbar';toolbar.setAttribute('role','group');toolbar.setAttribute('aria-label','Page controls');
  const scope=body.querySelector('#spending-tools,.finance-lookup-controls');
  if(scope){scope.classList.add('finance-scope-controls');toolbar.append(scope);}
  if(refreshSlot){
   // Find this page's form before attaching the persistent slot from the old page.
   const form=body.querySelector('.finance-refresh-form');
   refreshSlot.replaceChildren();refreshFeedback?.replaceChildren();
   if(form){const button=form.querySelector('button');if(button){button.classList.remove('hub-compact','hub-utility-tool');button.classList.add('hub-control');globalThis.HubControlLabels?.set(button,'Refresh');}refreshSlot.append(form);const status=form.querySelector('[role=status]');if(status&&refreshFeedback)refreshFeedback.append(status);}
   toolbar.append(refreshSlot);
  }
  if(toolbar.parentElement!==header)header.append(toolbar);host.classList.add('finance-shell');
  if(existing)existing.replaceWith(body);else host.replaceChildren(header,body);
  return body;
 }
 window.HubFinanceShell={mount};
})();

/* Feature layouts follow their named game screens; business nodes stay in place. */
(()=>{
 if(window.HubScenes)return;
 const visible=e=>!e.closest('[hidden]');
 const active=()=>[...document.querySelectorAll('.app-screen:not([hidden])')].find(visible)||(document.body.dataset.activeView==='codex'?document.querySelector('#chat'):document.querySelector('#app-content')||document.querySelector('main'));
 function resolve(){
  if(document.body.dataset.activeView==='app'&&window.HubFeatures?.scene())return window.HubFeatures.scene();
  const panel=active(),id=panel?.id||'',label=panel?.getAttribute('aria-label')||'';
  if(document.body.dataset.activeView==='home')return {kind:'home',section:'Home Hub',title:'Home Hub',root:document.querySelector('main'),panel};
  if(document.body.classList.contains('endless-page'))return {kind:'character',section:'Endless Online',title:label||'Watch',root:document.querySelector('main'),panel};
  if(document.querySelector('#search-form'))return {kind:'stage',section:'Music',title:document.querySelector('#page-title')?.textContent||label||'Add',root:document.querySelector('main'),panel};
  if(document.querySelector('#app-content'))return {kind:/connections|settings|budget|rules|backups/.test(location.pathname)||/settings|rules/.test(id)?'options':'event',section:'Finances',title:label||panel?.querySelector('h1')?.textContent||(location.pathname.startsWith('/investments')?'Portfolio':location.pathname==='/'?'Progress':'Accounts'),root:document.querySelector('#app-content'),panel};
  if(document.body.dataset.activeView==='style')return {kind:'options',section:'Style',title:'',root:document.querySelector('#style-library'),panel};
  if(document.body.dataset.activeView==='codex')return {kind:'event',section:'Codex',title:'Chats',root:document.querySelector('#chat'),panel};
  return {kind:'options',section:'Home Hub',title:label||'Computer',root:document.querySelector('main'),panel};
 }
 let last='',queued=false,waveform=null,updatePreview=()=>{};const decorated=new WeakSet();
 function refresh(){
  queued=false;if(document.body.dataset.activeView==='app')return resolve();const scene=resolve();document.body.dataset.meleeScene=scene.kind;document.body.dataset.meleeSection=scene.section;
  for(const root of document.querySelectorAll('.melee-scene-root'))if(root!==scene.root||scene.kind==='home')root.classList.remove('melee-scene-root');
  if(scene.section==='Music'){const method=document.querySelector('label[for=search-mode]'),query=document.querySelector('#query-label');if(method&&method.textContent!=='Source')method.textContent='Source';if(query&&query.textContent!=='Search')query.textContent='Search';}
  if(scene.kind==='home'){document.querySelectorAll('.melee-scene-title').forEach(e=>e.hidden=true);return scene;}
  if(!scene.root)return scene;scene.root.classList.add('melee-scene-root');
  if(scene.root.id!=='chat'){
   const headingHost=scene.root.querySelector(':scope>.finance-shell-header')||scene.root;
   let title=headingHost.querySelector(':scope>.melee-scene-title');
   if(!title){title=document.createElement('div');title.className='melee-scene-title';title.setAttribute('aria-hidden','true');const section=document.createElement('span'),name=document.createElement('strong');title.append(section,name);headingHost.prepend(title);}
   title.hidden=false;if(title.firstChild.textContent!==scene.section)title.firstChild.textContent=scene.section;if(title.lastChild.textContent!==scene.title)title.lastChild.textContent=scene.title;
   for(const h of scene.root.querySelectorAll('.intro h1,.app-screen>header h1,.app-screen>h1'))h.classList.add('scene-caption-source');
  }
  for(const nav of document.querySelectorAll('.finance-screen-host>.screen-nav,#session-list'))for(const [index,button] of [...nav.querySelectorAll('button')].entries()){button.classList.add('melee-row');if(!button.hasAttribute('aria-label'))button.setAttribute('aria-label',button.textContent.trim());button.dataset.rowNumber=String(index+1).padStart(2,'0');}
  for(const row of document.querySelectorAll('.mover-row,.account-line,.session-row'))row.classList.add('melee-data-row');
  // Keep the source title/edit controls together; one large preview beside metadata.
  const details=document.querySelector('#screen-details>.details');
  if(details&&!decorated.has(details)){
   decorated.add(details);const figure=document.createElement('figure');figure.className='track-gallery';figure.setAttribute('aria-label','Selected audio');
   const wave=document.createElement('canvas');wave.width=720;wave.height=360;wave.setAttribute('aria-hidden','true');const caption=document.createElement('figcaption'),name=document.createElement('strong'),artist=document.createElement('span');caption.append(name,artist);figure.append(wave,caption);details.prepend(figure);
   const update=()=>{name.textContent=document.querySelector('#title')?.value||'Selected audio';artist.textContent=document.querySelector('#artist')?.value||'';if(waveform?.length){const ctx=wave.getContext('2d'),peak=Math.max(...waveform,.01);ctx.clearRect(0,0,720,360);ctx.fillStyle='#d9bd58';for(let x=0;x<720;x+=2){const start=Math.floor(x/720*waveform.length),end=Math.max(start+1,Math.ceil((x+2)/720*waveform.length));let v=0;for(let i=start;i<end;i++)v=Math.max(v,waveform[i]||0);const h=Math.max(1,v/peak*270);ctx.fillRect(x,180-h/2,1.5,h);}}};
   updatePreview=update;details.addEventListener('input',update);window.addEventListener('hashchange',update);window.addEventListener('music:prepared',update);update();
  }
  const key=scene.kind+':'+scene.title+':'+(scene.panel?.id||'');if(last!==key){last=key;window.dispatchEvent(new CustomEvent('hub:scene',{detail:scene}));}
  return scene;
 }
 const schedule=()=>{if(!queued){queued=true;requestAnimationFrame(refresh);}};
 window.HubScenes={resolve,active,refresh};
 new MutationObserver(records=>{if(records.some(r=>r.type==='attributes'||[...r.addedNodes].some(n=>n.nodeType===1&&(n.matches('.app-screen,.youtube-result,.discovery-column,.session-row')||n.querySelector('.app-screen,.youtube-result,.discovery-column,.session-row')))))schedule();}).observe(document.body,{subtree:true,childList:true,attributes:true,attributeFilter:['hidden']});
 window.addEventListener('hashchange',schedule);window.addEventListener('music:waveform',event=>{waveform=event.detail;updatePreview();});window.addEventListener('music:recommendations',schedule);refresh();
})();

/* Generated by background/build-scene-tracks.py; original HSD samples. */
;window.HubSceneTracks={};

/* Shared Home Hub controls: preserve the control itself, its listeners and text updates. */
(() => {
 if(window.hubControlsInstalled)return;window.hubControlsInstalled=true;
 // A click inside the already-focused panel does not reset :focus-visible
 // in Chrome. Track pointer input separately for the panel outline only.
 let pointerPanel;
 function clearPanelPointerFocus(){
  pointerPanel?.removeAttribute('data-pointer-focused');
  pointerPanel=undefined;
 }
 document.addEventListener('pointerdown',event=>{
  clearPanelPointerFocus();
  pointerPanel=event.target.closest?.('.app-screen');
  pointerPanel?.setAttribute('data-pointer-focused','');
 },true);
 document.addEventListener('keydown',clearPanelPointerFocus,true);
 const selector='button:not(.feature-card):not(.explain-number):not(.sort-column):not(.category-toggle),a.button,a.brand,.app-tabs>a,.codex-toolbar>a,.upload-label';
 let sequence=0;
 const ids=new WeakMap(),artwork=new WeakMap(),labels=new WeakMap();
 function draw(control){
  const height=control.clientHeight,width=control.clientWidth;
  if(!height||!width||control.classList.contains('hub-compact')||control.classList.contains('hub-utility-tool'))return;
  let art=control.querySelector(':scope>.hub-control-art')||artwork.get(control);
  const {w,c,outer,hole,counter}=HubMelee.geometry(width,height);if(w<150)return;
  if(!ids.has(control))ids.set(control,'hub-control-'+(++sequence));
  const id=ids.get(control);
  if(!art){art=document.createElementNS('http://www.w3.org/2000/svg','svg');art.setAttribute('class','hub-control-art');art.setAttribute('aria-hidden','true');art.setAttribute('focusable','false');artwork.set(control,art);}if(art.parentElement!==control)control.prepend(art);
  const key=`${width}:${height}`;if(art.dataset.size===key)return;art.dataset.size=key;
  art.setAttribute('viewBox',`0 0 ${w} 100`);
  art.innerHTML=`<defs><mask id="${id}" maskUnits="userSpaceOnUse" x="-20" y="-20" width="${w+40}" height="140"><rect x="-20" y="-20" width="${w+40}" height="140" fill="white"/><path d="${hole} ${counter}" fill="black"/></mask><linearGradient id="${id}-fade" x1="0" y1="8" x2="0" y2="92" gradientUnits="userSpaceOnUse"><stop stop-color="#99752b" stop-opacity=".1"/><stop offset=".12" stop-color="#99752b"/><stop offset=".88" stop-color="#99752b"/><stop offset="1" stop-color="#99752b" stop-opacity=".1"/></linearGradient></defs><path class="hc-surface" d="${outer}"/><path class="hc-fill" d="M46 17H${c-2}V83H28L14 63Z"/><g mask="url(#${id})"><path class="hc-aura" fill-rule="evenodd" d="${outer} ${hole} ${counter}"/></g><path class="hc-rim" fill="url(#${id}-fade)" fill-rule="evenodd" d="${outer} ${hole} ${counter}"/><circle class="hc-halo" cx="${c}" cy="50" r="35"/>${HubMelee.rings(c,"hc-waves","hc-wave-image")}<path class="hc-glint" d="M28 83L14 63L46 17H${c}"/>`;
  art.querySelector('.hc-rim').style.setProperty('--hc-idle',`url(#${id}-fade)`);
 }
 const resize=new ResizeObserver(entries=>entries.forEach(({target})=>draw(target)));
 function decorate(control){
   if(control.matches('.screen-nav>button,.finance-tabs>a:not(.hub-return)'))control.classList.add('hub-nav-tab');
   if(control.closest('.feature-menu')||control.matches('.account-name-editor>button,.melee-row,.hub-utility-tool,.melee-back'))return;
   if(!control.classList.contains('hub-control')){
    const compact=(control.textContent.trim().length<3||control.matches('.account-name-editor>button,.melee-row,.hub-utility-tool,.melee-back'));
    control.classList.add('hub-control');if(compact)control.classList.add('hub-compact');
    if(/^(kill playtest|stop|delete|remove|cancel)/i.test(control.textContent.trim()))control.classList.add('hub-danger');
    resize.observe(control);
   }
   if(!control.classList.contains('hub-compact')){for(const node of [...control.childNodes]){if(node.nodeType===Node.TEXT_NODE&&node.textContent.trim()){const label=labels.get(control)||document.createElement('span');label.className='hub-control-label';if(label.textContent!==node.textContent)label.textContent=node.textContent;labels.set(control,label);node.replaceWith(label);}}}
   draw(control);
 }
 function scan(){document.querySelectorAll(selector).forEach(decorate);}
 let pending=false;
 new MutationObserver(records=>{
  for(const record of records){
   // Repair legacy whole-control writes before the browser can present a blank frame.
   const control=record.target.closest?.('.hub-control');
   if(control?.isConnected&&!record.target.closest?.('.hub-control-art'))decorate(control);
   for(const node of record.removedNodes){if(node.nodeType===Node.ELEMENT_NODE&&!node.isConnected){if(node.classList.contains('hub-control'))resize.unobserve(node);node.querySelectorAll('.hub-control').forEach(e=>resize.unobserve(e));}}
  }
  if(records.every(r=>r.target.closest?.('.hub-control-art')))return;
  if(!pending){pending=true;requestAnimationFrame(()=>{pending=false;scan()});}
 }).observe(document.body,{childList:true,subtree:true});
 scan();
})();

// Optional local-asset renderer; CSS remains available if graphics initialization fails.
(() => {
 if(document.querySelector('script[data-melee-background]'))return;
 const current=document.currentScript;if(!current)return;
 const script=document.createElement('script');script.src=new URL('melee-background.js',current.src).href;script.dataset.meleeBackground='true';document.head.append(script);
})();

/* Original rigid-mesh sprite adapter. Text and controls remain accessible DOM. */
(()=>{
 let fontReady=0;
 const fitCache=new WeakMap();
 const fit=e=>{
  const title=e.querySelector('.feature-card h2');
  const label=title||e.querySelector(':scope>.hub-control-label');
  if(!label||!e.clientWidth)return;
  const computed=typeof getComputedStyle==='function'?getComputedStyle(e):null;
  const left=parseFloat(computed?.paddingLeft)||0,right=parseFloat(computed?.paddingRight)||0;
  const key=[e.clientWidth,e.clientHeight,label.textContent,fontReady,left,right].join(':');
  if(fitCache.get(e)===key)return;
  const available=Math.max(1,e.clientWidth-e.clientHeight*(title?1.2:1.65)-6);
  const width=label.scrollWidth;
  if(!width)return;
  const scale=Math.min(title ? .96 : 1,available/width);
  e.style.setProperty(title?'--native-label-fit':'--native-control-fit',scale);
  if(!title)e.style.setProperty('--native-control-shift',(-e.clientHeight*.175-(left-right)/2)+'px');
  fitCache.set(e,key);
 };

 const inView=new Set(),visibility=new IntersectionObserver(entries=>{for(const e of entries){if(e.isIntersecting)inView.add(e.target);else inView.delete(e.target);}}),cache=new Map();let cachePixels=0;
 const controls=new Map(),selected=e=>e.matches('.is-selected,[aria-selected=true],[aria-current=page],[aria-current=true],[aria-pressed=true],[aria-expanded=true],.hub-control:hover:not(:disabled),.hub-control:focus-visible');
 let interactionPending=false;
 const resize=new ResizeObserver(entries=>{for(const {target,contentRect}of entries){const s=controls.get(target);if(s){s.w=target.clientWidth;s.h=target.clientHeight;s.frame=-1;fit(target);}}});
 function scan(){for(const [e,s]of controls)if(!e.isConnected||e.matches('.melee-row,.hub-utility-tool,.melee-back')){s.canvas.remove();e.classList?.remove('native-art-ready');resize.unobserve(e);visibility.unobserve(e);inView.delete(e);controls.delete(e);}document.querySelectorAll('.feature-card,.hub-control:not(.hub-compact):not(.melee-row):not(.hub-utility-tool):not(.melee-back)').forEach(e=>{const old=controls.get(e);if(old){if(!old.canvas.isConnected)e.prepend(old.canvas);fit(e);return;}const art=document.createElement('canvas');art.className='native-button-art';art.width=art.height=0;art.setAttribute('aria-hidden','true');e.prepend(art);e.classList?.remove('native-art-ready');controls.set(e,{canvas:art,w:e.clientWidth,h:e.clientHeight,frame:-1});resize.observe(e);visibility.observe(e);fit(e);});}
 const interaction=event=>{const control=event.target?.closest?.('.hub-control,.feature-card');if(controls.has(control))interactionPending=true;};
 for(const type of ['pointerover','pointerout','focusin','focusout','click','keydown'])document.addEventListener?.(type,interaction,true);
 let pending=false;new MutationObserver(records=>{
  for(const record of records){
   if(record.type==='attributes'){if(controls.has(record.target))interactionPending=true;continue;}
   const control=record.target?.closest?.('.hub-control,.feature-card'),state=controls.get(control);
   if(state&&control.isConnected&&!state.canvas.isConnected)control.prepend(state.canvas);
  }
  if(records.length&&records.every(r=>r.type==='attributes'))return;
  if(!pending){pending=true;requestAnimationFrame(()=>{pending=false;scan();});}
 }).observe(document.body,{subtree:true,childList:true,attributes:true,attributeFilter:['aria-expanded','aria-selected','aria-current','aria-pressed','class','disabled']});scan();
 function commit(e,s,active){
  if(s.active!==active){e.setAttribute?.('data-native-selected',String(active));s.active=active;}
  if(!s.painted){e.classList?.add('native-art-ready');s.painted=true;globalThis.HubUIReady?.settle();}
 }
 let last=0;
 const epoch=performance.now(),reduced=matchMedia('(prefers-reduced-motion: reduce)');
 const phone=matchMedia('(max-width: 700px) and (pointer: coarse)');
 function paint(now){requestAnimationFrame(paint);if(!interactionPending&&now-last<1000/(phone.matches?20:30))return;interactionPending=false;last=now;const image=document.body?.dataset.meleePresentation==='fallback'?null:globalThis.HubMelee?.buttonSheet;if(!image||document.hidden)return;const phase=reduced.matches?0:Math.floor((now-epoch)*.06)%50;
  for(const [e,s]of controls){if(!inView.has(e)||!s.w||!s.h)continue;const count=globalThis.HubMelee.buttonFrames||50,active=selected(e),frame=(active?count:0)+(phone.matches&&!active?0:Math.floor(phase*count/50)),dpr=Math.min(devicePixelRatio||1,phone.matches?3:2),w=Math.round(s.w*dpr),h=Math.round(s.h*dpr);if(frame===s.frame&&s.canvas.width===w&&s.canvas.height===h)continue;s.frame=frame;if(s.canvas.width!==w||s.canvas.height!==h){s.canvas.width=w;s.canvas.height=h;}const ctx=s.canvas.getContext('2d',{colorSpace:globalThis.HubMelee.buttonColorSpace||'srgb'});if(!ctx)continue;const key=`${w}:${h}:${frame>=count}`;let cached=cache.get(key);
   if(!cached){const canvas=document.createElement('canvas');canvas.width=w;canvas.height=h;cached={canvas,frame:-1};while(cachePixels+w*h>3000000&&cache.size){const [oldKey,old]=cache.entries().next().value;cache.delete(oldKey);cachePixels-=old.canvas.width*old.canvas.height;old.canvas.width=old.canvas.height=0;}if(w*h<=3000000){cache.set(key,cached);cachePixels+=w*h;}}
   const rc=cached.canvas.getContext('2d',{colorSpace:globalThis.HubMelee.buttonColorSpace||'srgb'});
   if(cached.frame!==frame&&rc)rc.clearRect(0,0,w,h);
   if(cached.frame===frame||(rc&&globalThis.HubMelee.paintButton?.(rc,w,h,frame))){cached.frame=frame;ctx.clearRect(0,0,w,h);ctx.drawImage(cached.canvas,0,0);commit(e,s,active);continue;}
   ctx.clearRect(0,0,w,h);const scale=Math.min(h/150,w/360),left=Math.round(140*scale),right=Math.round(188*scale),mid=w-left-right,y=Math.floor(frame/10)*150,sourceX=frame%10*768;
   ctx.imageSmoothingEnabled=true;ctx.globalCompositeOperation='copy';const slice=(sx,sw,x,width)=>{ctx.save();ctx.beginPath();ctx.rect(x,0,width,h);ctx.clip();ctx.drawImage(image,sourceX+sx,y,sw,150,x,0,width,h);ctx.restore();};slice(0,140,0,left);slice(140,440,left,Math.max(0,mid));slice(580,188,w-right,right);commit(e,s,active);
  }
 }
 document.fonts.ready.then(()=>{fontReady++;for(const e of controls.keys())fit(e);});
 requestAnimationFrame(paint);
})();

/* Character/Stage-style BACK is the only shared return control. */
(()=>{
 if(window.hubBackNavigation)return;window.hubBackNavigation=true;
 let link,host,queued=false;
 const sources=()=>[...document.querySelectorAll('body>header a.brand,.topbar a.brand,.app-tabs>.hub-return,.codex-toolbar>a[aria-label="Home Hub main menu"]')];
 function sync(){
  queued=false;if(document.body.dataset.activeView==='app'){link?.remove();host?.classList.remove('hub-has-back');host=null;return;}const scene=window.HubScenes?.resolve();if(!scene?.root)return;
  const originals=sources();for(const source of originals)source.classList.add('hub-back-source');
  if(scene.kind==='home'){link?.remove();host?.classList.remove('hub-has-back');host=null;return;}
  const codex=document.body.dataset.activeView==='codex';
  const next=codex?document.querySelector('.codex-toolbar'):(scene.root.querySelector(':scope>.finance-shell-header')||scene.root);
  const source=(codex?originals.find(e=>e.closest('.codex-toolbar')):null)||originals[0];if(!next||!source)return;
  if(!link){link=document.createElement('a');link.id='hub-back';link.className='melee-back';link.setAttribute('aria-label','Back to main menu');
   link.innerHTML='<svg class="melee-back-art" viewBox="0 0 140 48" preserveAspectRatio="none" aria-hidden="true"><path class="back-edge" d="M36 2H140V46H3Z"/><path class="back-face" d="M38 5H140V43H9Z"/><path class="back-chevron" d="M29 5H35L7 43H1Z"/></svg><span>BACK</span>';
  }
  link.href=source.href;
  if(host!==next){host?.classList.remove('hub-has-back');host=next;host.classList.add('hub-has-back');host.append(link);}
  else if(link.parentElement!==host)host.append(link);
 }
 const schedule=()=>{if(!queued){queued=true;requestAnimationFrame(sync);}};
 window.addEventListener('hub:scene',schedule);window.addEventListener('hashchange',schedule);window.addEventListener('finance:page-ready',schedule);sync();
})();

/* Shared message composers grow with drafts, then scroll within a bounded height. */
(()=>{
 if(window.HubComposer)return;
 const selector='#chat-input,.llm-form textarea,.chat-prompt textarea';
 const widths=new WeakMap();let queued=false;
 function resize(input){
  if(!input?.isConnected||!input.getClientRects().length)return;
  const style=getComputedStyle(input),border=parseFloat(style.borderTopWidth)+parseFloat(style.borderBottomWidth);
  const minimum=parseFloat(style.minHeight)||64;
  const viewport=window.visualViewport?.height||window.innerHeight;
  const maximum=Math.max(minimum,Math.min(280,viewport*.32));
  const messages=document.getElementById('chat-messages');
  const pinned=messages&&messages.scrollHeight-messages.scrollTop-messages.clientHeight<100;
  const oldHeight=input.style.height;
  input.style.height='0px';
  const natural=input.scrollHeight+border;
  const height=Math.max(minimum,Math.min(maximum,natural));
  input.style.height=height+'px';input.style.overflowY=natural>height+1?'auto':'hidden';
  if(pinned&&oldHeight!==input.style.height)messages.scrollTop=messages.scrollHeight;
 }
 const observer=new ResizeObserver(entries=>{for(const {target,contentRect}of entries){if(widths.get(target)!==contentRect.width){widths.set(target,contentRect.width);resize(target);}}});
 const seen=new WeakSet();
 function refresh(){queued=false;for(const input of document.querySelectorAll(selector)){if(!seen.has(input)){seen.add(input);observer.observe(input);}resize(input);}}
 function schedule(){if(!queued){queued=true;requestAnimationFrame(refresh);}}
 document.addEventListener('input',e=>{if(e.target.matches(selector))resize(e.target);});
 document.addEventListener('reset',schedule);
 window.addEventListener('resize',schedule);window.visualViewport?.addEventListener('resize',schedule);
 window.addEventListener('hub:scene',schedule);window.addEventListener('hashchange',schedule);
 document.fonts?.ready.then(schedule);
 new MutationObserver(records=>{if(records.some(r=>r.type==='attributes'||[...r.addedNodes].some(n=>n.nodeType===1&&(n.matches(selector)||n.querySelector(selector)))))schedule();}).observe(document.body,{childList:true,subtree:true,attributes:true,attributeFilter:['hidden']});
 window.HubComposer={resize};refresh();
})();

/* Navigation never scales/reveals an unfinished page or holds it offscreen. */
(()=>{
 if(window.hubTransitions)return;window.hubTransitions=true;
 const reduced=matchMedia('(prefers-reduced-motion: reduce)'),running=new Set();let previous=null,queued=false,restoring=false,epoch=0;
 const scene=()=>window.HubScenes?.resolve()||{kind:'event',panel:document.querySelector('.app-screen:not([hidden])'),root:document.querySelector('main')};
 const root=()=>scene().panel||scene().root;
 function cancel(){epoch++;for(const animation of running)animation.cancel();running.clear();}
 function enter(){
  const s=scene(),element=s.panel||s.root;
  if(!element||restoring||reduced.matches||s.kind==='home'||document.body.classList.contains('menu-dragging')||document.documentElement?.hasAttribute?.('data-ui-ready')===false||s.root?.classList?.contains('finance-shell')||s.root?.hasAttribute?.('data-content-navigation'))return;
  cancel();const ticket=epoch;
  // Let shared headings, control fitting and responsive layout finish before motion.
  requestAnimationFrame(()=>requestAnimationFrame(()=>{
   if(ticket!==epoch||restoring||reduced.matches||element!==root()||element.isConnected===false)return;
   const animation=element.animate([{opacity:.92},{opacity:1}],{duration:120,easing:'ease-out'});running.add(animation);
   animation.finished.then(()=>{running.delete(animation);animation.cancel();}).catch(()=>running.delete(animation));
  }));
 }
 function changed(){queued=false;const next=root();if(next!==previous){previous=next;enter();}}
 const schedule=()=>{if(!queued){queued=true;requestAnimationFrame(changed);}};
 window.HubTransitionSwap=callback=>{
  const s=scene();cancel();
  if(s.root?.classList?.contains('finance-shell')&&window.HubFamilyNavigation&&!restoring){window.HubFamilyNavigation.swap(s.root,callback);return;}
  callback();window.HubScenes?.refresh();changed();
 };
 new MutationObserver(records=>{if(records.some(r=>r.type==='attributes'||[...r.addedNodes].some(n=>n.nodeType===1&&(n.matches('.app-screen')||n.querySelector('.app-screen')))))schedule();}).observe(document.body,{subtree:true,childList:true,attributes:true,attributeFilter:['hidden']});
 window.addEventListener('hashchange',schedule);window.addEventListener('hub:scene',changed);
 // Restored pages are already laid out. Never replay their entrance animation.
 function restore(){cancel();restoring=true;requestAnimationFrame(()=>{previous=root();restoring=false;});}
 window.addEventListener('pageshow',restore);window.addEventListener('popstate',restore);window.addEventListener('pagehide',cancel);
 reduced.addEventListener('change',()=>{if(reduced.matches)cancel();});
 // Cross-document links use normal browser navigation: keep the old page visible
 // while the destination loads, rather than parking an exit pose on screen.
})();

/* Reveal one settled presentation, including Home's visible native artwork. */
(()=>{
 if(window.HubUIReady)return;
 let revealed=false,fontsReady=false,homeTimer=0,queued=false;
 const root=document.documentElement,body=document.body;
 root.setAttribute('data-ui-controller','');
 function fallback(){
  body.dataset.meleePresentation='fallback';body.dataset.homePresentation='fallback';
  body.classList.remove('melee-native-controls','melee-native-frame','melee-background-ready');
  document.querySelectorAll('.native-art-ready').forEach(e=>e.classList.remove('native-art-ready'));
  window.dispatchEvent(new Event('hub:presentation-fallback'));
 }
 function reveal(){if(revealed)return;revealed=true;clearTimeout(failsafe);root.setAttribute('data-ui-ready','');}
 const home=()=>body.dataset.activeView==='home';
 function homeReady(){
  if(body.dataset.meleePresentation==='fallback'||body.dataset.meleeBackground==='fallback')return true;
  if(body.dataset.meleeBackground!=='ready'||!body.classList.contains('melee-native-frame'))return false;
  if(body.dataset.meleeButtons==='fallback')return true;
  if(body.dataset.meleeButtons!=='ready')return false;
  return [...document.querySelectorAll('.feature-card')].filter(e=>{const r=e.getBoundingClientRect();return r.width&&r.height&&r.bottom>0&&r.top<innerHeight;}).every(e=>e.classList.contains('native-art-ready'));
 }
 function deadline(){if(home()&&!homeReady())fallback();reveal();}
 const failsafe=setTimeout(deadline,2500);
 const laidOut=()=>!document.querySelector('#app-content')||!!document.querySelector('.finance-body')||document.querySelector('.navigation-status')?.dataset.state==='error';
 function settle(){
  if(!home()&&homeTimer){clearTimeout(homeTimer);homeTimer=0;}
  if(home()&&!body.dataset.homePresentation){
   if(!homeTimer)homeTimer=setTimeout(()=>{if(home()&&!homeReady())fallback();settle();},2500);
   if(!homeReady())return;
  }
  if(!fontsReady||!laidOut()||queued)return;
  if(revealed&&(!home()||body.dataset.homePresentation))return;
  queued=true;window.HubScenes?.refresh();
  requestAnimationFrame(()=>requestAnimationFrame(()=>{
   queued=false;if(home()&&!homeReady())return;
   if(home()){body.dataset.homePresentation=body.dataset.meleePresentation==='fallback'||body.dataset.meleeBackground==='fallback'?'fallback':'native';clearTimeout(homeTimer);}
   reveal();
  }));
 }
 const fonts=document.fonts;
 const loaded=fonts?Promise.allSettled([fonts.load('20px MeleeMenu'),fonts.load('16px MeleeSIS')]).then(()=>fonts.ready):Promise.resolve();
 loaded.then(()=>{fontsReady=true;settle();},()=>{fontsReady=true;settle();});
 new MutationObserver(settle).observe(body,{subtree:true,attributes:true,attributeFilter:['class','data-active-view','data-melee-background','data-melee-buttons']});
 window.addEventListener('finance:page-ready',settle);window.addEventListener('hashchange',settle);
 window.addEventListener('pageshow',event=>{if(event.persisted){settle();if(!home()||homeReady())reveal();}});
 window.HubUIReady={settle};
})();

/* Original local IfAll.usd match-start artwork; generated by background/build-start-cue.py. */
;globalThis.HubMeleeStartAssets=null;

/* Source-backed match-start cue. No game/task control and no persistent graphics loop. */
(()=>{
 const assets=globalThis.HubMeleeStartAssets;
 if(!assets)return;
 function sample(tracks,type,time,fallback=0){
  const keys=tracks?.find(t=>t.type===type)?.keyframes;if(!keys?.length)return fallback;
  let k=keys[0];for(const next of keys){if(next.time>time)break;k=next;}
  return k.kind==='Linear'&&k.duration>0?k.p0+(k.p1-k.p0)*Math.min(1,Math.max(0,(time-k.time)/k.duration)):k.p0;
 }
 // An accepted start only arms the cue. A presented frame begins the complete sequence.
 function createMachine(){let state='idle',generation=0;return{
  get state(){return state},begin(id){generation=id;state='armed'},
  frame(id){if(state!=='armed'||id!==generation)return false;state='ready';return true},
  go(){if(state!=='ready')return false;state='go';return true},
  cancel(){state='idle'},finish(){state='idle'}
 };}
 function preload(){
  if(globalThis.HubMeleeStartImages)return globalThis.HubMeleeStartImages;
  const pending=Promise.all(Object.entries(assets).map(async([name,model])=>{
   const entries=await Promise.all(Object.entries(model.images).map(async([id,b64])=>{
    const blob=new Blob([Uint8Array.from(atob(b64),c=>c.charCodeAt(0))],{type:'image/png'});
    let image;
    if(typeof createImageBitmap==='function')image=await createImageBitmap(blob);
    else{const url=URL.createObjectURL(blob);try{image=new Image();image.src=url;await image.decode();}finally{URL.revokeObjectURL(url)}}
    return[id,image];
   }));
   return[name,Object.fromEntries(entries)];
  })).then(Object.fromEntries);
  globalThis.HubMeleeStartImages=pending;pending.catch(()=>{if(globalThis.HubMeleeStartImages===pending)delete globalThis.HubMeleeStartImages});return pending;
 }
 function create(host){
  const machine=createMachine(),overlay=document.createElement('div'),canvas=document.createElement('canvas'),status=document.createElement('span');
  overlay.className='melee-start-cue';overlay.hidden=true;canvas.width=640;canvas.height=480;canvas.setAttribute('aria-hidden','true');status.className='melee-start-status';status.setAttribute('role','status');overlay.append(canvas,status);host.append(overlay);
  const ctx=canvas.getContext('2d'),scratch=document.createElement('canvas'),paint=scratch.getContext('2d');
  let images,raf=0,timer=0,epoch=0,started=0,last=-1,lastPhase='',frameSeen=false;
  const reduced=()=>matchMedia('(prefers-reduced-motion: reduce)').matches;
  function render(name,time){
   const model=assets[name],root=model.rows[0].translation;ctx.clearRect(0,0,640,480);
   for(const row of model.rows){
    let [x,y,z]=row.translation; x=sample(row.tracks,5,time,x);y=sample(row.tracks,6,time,y);z=sample(row.tracks,7,time,z);
    if(row!==model.rows[0]){x+=root[0];y+=root[1];z+=root[2]}
    // Fit the fullscreen source rush to an embedded viewer: preserve its timing
    // and rebound, but reduce forward travel so the complete GO stays visible.
    if(name==='go'&&z>0)z*=8/56.51063919067383;
    const sy=240/Math.tan(41.539*Math.PI/360)/Math.max(1,64-z),sx=sy*(640/480)/1.216667;
    const project=v=>[320+(v[0]+x)*sx,240-(v[1]+y)*sy];
    for(const mesh of row.meshes){
     const points=mesh.vertices.map(project),tl=points[1],tr=points[3],bl=points[0];
     let image=images[name][mesh.frames[Math.round(sample(mesh.textureTracks,1,time))]||mesh.image];
     ctx.save();
     if(image){
      const rgb=['r','g','b'].map((c,i)=>Math.round(255*sample(mesh.tracks,i+4,time,mesh.color[c])));
      if(rgb.some(v=>v!==255)){
       scratch.width=image.width;scratch.height=image.height;paint.drawImage(image,0,0);paint.globalCompositeOperation='multiply';paint.fillStyle=`rgb(${rgb.join(',')})`;paint.fillRect(0,0,scratch.width,scratch.height);paint.globalCompositeOperation='destination-in';paint.drawImage(image,0,0);paint.globalCompositeOperation='source-over';image=scratch;
      }
      ctx.setTransform((tr[0]-tl[0])/image.width,(tr[1]-tl[1])/image.width,(bl[0]-tl[0])/image.height,(bl[1]-tl[1])/image.height,tl[0],tl[1]);
      // Source bar translation uses clamp-to-edge, not an invented countdown fill.
      ctx.beginPath();ctx.rect(0,0,image.width,image.height);ctx.clip();
      const shift=sample(mesh.textureTracks,2,time)*image.width;
      ctx.drawImage(image,-shift,0);if(shift>0)ctx.drawImage(image,image.width-1,0,1,image.height,image.width-shift,0,shift,image.height);
     }else{ctx.beginPath();ctx.moveTo(...points[0]);for(const i of[1,3,2])ctx.lineTo(...points[i]);ctx.closePath();ctx.fillStyle='#000';ctx.fill()}
     ctx.restore();
    }
   }
  }
  function cancel(){epoch++;window.cancelAnimationFrame(raf);clearTimeout(timer);machine.cancel();overlay.hidden=true;host.removeAttribute('data-start-cue');status.textContent='';ctx.clearRect(0,0,640,480)}
  function tick(now){
   if(!['ready','go'].includes(machine.state)||document.hidden||!host.isConnected){cancel();return;}
   const elapsed=(now-started)*.06;
   if(elapsed>=assets.ready.endFrame+assets.go.endFrame){cancel();return;}
   const name=elapsed>=assets.ready.endFrame?'go':'ready';
   const frame=elapsed-(name==='go'?assets.ready.endFrame:0);
   // One continuous source clock: render GO on the very frame READY ends.
   // Carry overshoot instead of restarting the clock or waiting on another network frame.
   // GO's three-frame entrance needs every source frame, not a 30fps throttle.
   if(name!==lastPhase||Math.floor(frame)!==last){
    render(name,reduced()?(name==='go'?7:0):frame);last=Math.floor(frame);lastPhase=name;
    if(name==='go')machine.go();
    status.textContent=name==='go'?'Go!':'Ready';
   }
   raf=requestAnimationFrame(tick);
  }
  function start(){
   if(!images||!frameSeen||machine.state!=='armed')return;
   if(document.hidden||!host.isConnected){cancel();return;}
   machine.frame(current);clearTimeout(timer);started=performance.now();last=-1;lastPhase='';
   host.setAttribute('data-start-cue','playing');overlay.hidden=false;
   tick(started);
   timer=setTimeout(cancel,(assets.ready.endFrame+assets.go.endFrame)/60*1000+1000);
  }
  let current=0;
  return {preload,cancel,async previewFrame(frame){
    cancel();const version=epoch;
    try{images=await preload()}catch{return;}
    if(version!==epoch)return;
    const name=frame>=assets.ready.endFrame?'go':'ready';
    render(name,frame-(name==='go'?assets.ready.endFrame:0));
    overlay.hidden=false;status.textContent=name==='go'?'Go!':'Ready';
   },frameReady(id){if(id!==current||machine.state!=='armed')return;frameSeen=true;start()},
   async begin(id){
    cancel();current=id;images=null;frameSeen=false;machine.begin(id);const version=epoch;
    // Armed is invisible and has no rendering loop; loading text owns this state.
    timer=setTimeout(cancel,120000);
    try{images=await preload()}catch{if(version===epoch)cancel();return;}
    if(version!==epoch)return;
    start();
   },get state(){return machine.state}
  };
 }
 window.HubPlaytestStart={create,preload,createMachine,sample};
 const button=document.getElementById('style-start-preview'),host=document.getElementById('style-start-sample');
 if(button&&host){const cue=create(host);let version=0;
  const scrub=document.getElementById('style-start-frame');
  scrub?.addEventListener('input',()=>cue.previewFrame(Number(scrub.value)));
button.addEventListener('click',async()=>{const id=++version;await cue.begin(id);cue.frameReady(id)});document.addEventListener('visibilitychange',()=>{if(document.hidden)cue.cancel()});window.addEventListener('hashchange',()=>cue.cancel())}
})();

;window.HubHuntMembership={};
