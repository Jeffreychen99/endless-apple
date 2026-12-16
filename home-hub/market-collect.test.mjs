import test from 'node:test';import assert from 'node:assert/strict';import vm from 'node:vm';import {readFileSync} from 'node:fs';
const source=readFileSync(new URL('./public/endless.js',import.meta.url),'utf8');
const batch=vm.runInNewContext(source.slice(source.indexOf(' function sameCollection'),source.indexOf(' function renderCollections'))+'\ncollectBatch;',{setTimeout:fn=>fn()});
const entries=[{listingId:1,itemId:2,name:'One',amount:1,price:10},{listingId:2,itemId:3,name:'Two',amount:2,price:20}];
test('collect all refreshes each token and confirms sequentially',async()=>{const calls=[];let i=0;const result=await batch(async p=>{calls.push(p);return p.mode==='proceeds'?{status:'ready',rows:[{...entries[i],review:'fresh'+i}]}:(i++,{status:'confirmed'});},'proceeds',entries);assert.equal(result.confirmed,2);assert.deepEqual(calls.map(x=>x.mode),['proceeds','confirm','proceeds','confirm']);assert.equal(calls[3].review,'fresh1');});
test('unconfirmed mutation is not retried and stops remaining entries',async()=>{let writes=0;const r=await batch(async p=>p.mode==='proceeds'?{status:'ready',rows:[{...entries[0],review:'fresh'}]}:(writes++,{status:'unconfirmed'}),'proceeds',entries);assert.equal(writes,1);assert.equal(r.confirmed,0);});
test('ambiguous or unresolved source sends no collection',async()=>{for(const reply of [{status:'ready',rows:[entries[0],entries[0]]},{status:'ready',unresolved:true,rows:entries}]){const r=await batch(async p=>{assert.equal(p.mode,'gifts');return reply;},'gifts',entries);assert.equal(r.confirmed,0);}});
test('temporary read failures and changed rows do not stop the rest of the batch',async()=>{
 const calls=[],updates=[];
 const replies=[
  {status:'busy'},
  {status:'ready',rows:[{...entries[1],review:'fresh'}]},
  {status:'ready',rows:[{...entries[1],review:'fresh'}]},
  {status:'confirmed'},
 ];
 const result=await batch(async request=>{calls.push(request.mode);return replies.shift()},'proceeds',entries,update=>updates.push(update));
 assert.deepEqual(calls,['proceeds','proceeds','proceeds','confirm']);
 assert.equal(result.confirmed,1);
 assert.match(result.message,/Changed or ambiguous/);
 assert.equal(updates[0].waiting,true);
 assert.equal(updates[1].entry,entries[1]);
});
test('Collect all click runs immediately, removes confirmed rows, and refreshes once while locked',async()=>{
 const button={disabled:false},calls=[],collectionStatus={};
 const displayed=[...entries];
 const collectionList={children:entries.map(()=>({remove(){calls.push('remove')}}))};
 const context=vm.createContext({
  $:()=>collectionStatus,collectAll:button,marketBusy:false,collectionBusy:false,marketAvailable:true,
  collectionKind:'gifts',collectionRows:displayed,collectionList,collectionBlocked:false,
  clearReview(){calls.push('clear')},syncMarketControls(){button.disabled=context.collectionBusy},
  collectBatch:async(request,kind,rows,progress)=>{
   calls.push('collect');assert.equal(kind,'gifts');assert.equal(rows.length,2);
   await button.onclick();
   progress({confirmed:1,entry:rows[0]});
   assert.match(collectionStatus.textContent,/1 of 2/);
   assert.deepEqual(displayed,[entries[1]]);
   return {confirmed:1,message:'The second entry was not confirmed.'};
  },
  marketRequest(){},loadMarketView:async()=>{assert.equal(button.disabled,true);calls.push('reload')},
  status:async()=>calls.push('balance'),
 });
 vm.runInContext(source.slice(source.indexOf(' collectAll.onclick='),source.indexOf(' function marketEmptyText')),context);
 await button.onclick();
 assert.deepEqual(calls,['clear','collect','remove','reload','balance']);
 assert.match(collectionStatus.textContent,/1 of 2 collected.*second entry was not confirmed/);
 assert.equal(button.disabled,false);
});

test('sale proceeds send one native batch and render its final snapshot without another read',async()=>{
 const button={disabled:false},calls=[],collectionStatus={},spinner={hidden:true};
 const snapshot={proceeds:[],listingCount:0};
 let tick;
 const context=vm.createContext({
  $:id=>id.endsWith('spinner')?spinner:collectionStatus,collectAll:button,
  marketBusy:false,collectionBusy:false,marketAvailable:true,collectionKind:'proceeds',
  collectionBatchReview:'batch-token',collectionRows:entries,collectionBlocked:false,
  market:{hidden:false,closest:()=>null},setInterval(fn){tick=fn;return 1},clearInterval(){tick=null},
  clearReview(){},syncMarketControls(){button.disabled=context.collectionBusy},
  marketRequest:async request=>{
   assert.equal(spinner.hidden,false);assert.equal(button.disabled,true);
   assert.equal(request.mode,'collect-proceeds');assert.equal(request.review,'batch-token');
   calls.push('batch');
   tick();
   assert.equal(collectionStatus.textContent,'2 of 2 payments received. Checking listings…');
   return {status:'confirmed',confirmed:2,snapshot};
  },
  renderOwned(value){assert.equal(value,snapshot);calls.push('listings')},
  renderCollections(value){assert.equal(value.rows.length,0);calls.push('proceeds')},
  renderMarketResults(value){assert.equal(value,snapshot);calls.push('inventory')},
  loadMarketView(){calls.push('unexpected refresh')},
  status(onStats){if(onStats)onStats({saleProceeds:{total:2,received:2}});else calls.push('balance')},
 });
 vm.runInContext(source.slice(source.indexOf(' collectAll.onclick='),source.indexOf(' function marketEmptyText')),context);
 await button.onclick();
 assert.deepEqual(calls,['batch','listings','proceeds','inventory','balance']);
 assert.equal(collectionStatus.textContent,'2 of 2 collected.');
 assert.equal(spinner.hidden,true);
 assert.equal(tick,null);
});
