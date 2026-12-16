import test from 'node:test';import assert from 'node:assert/strict';import vm from 'node:vm';import {readFileSync} from 'node:fs';
const entry=readFileSync(new URL('./public/endless.js',import.meta.url),'utf8');
const source=entry.slice(entry.indexOf(" const market=$('eo-auction')"),entry.indexOf(" $('eo-kind').onchange=targets;"));
class Element{
 constructor(tag=''){this.tagName=tag;this.dataset={};this.nodes=[];this.value='';this.hidden=false;this.listeners={};this.content={textContent:'[[268,"Cotton"],[2,"Gold"],[10,"Duplicate"],[11,"Duplicate"]]'};}
 set textContent(value){this.nodes=[String(value)];}get textContent(){return this.nodes.map(v=>typeof v==='string'?v:v.textContent).join('');}
 append(...nodes){this.nodes.push(...nodes);}prepend(...nodes){this.nodes.unshift(...nodes);}replaceChildren(...nodes){this.nodes=nodes;}
 addEventListener(type,fn){this.listeners[type]=fn;}setAttribute(){}focus(){}querySelectorAll(selector){const found=[];const visit=n=>{if(typeof n==='string')return;if(selector==='button'&&n.tagName==='button')found.push(n);for(const child of n.nodes||[])visit(child);};for(const n of this.nodes)visit(n);return found;}
}
function setup(reply){const elements=new Map();const $=id=>{if(!elements.has(id))elements.set(id,new Element());return elements.get(id);};$('eo-auction-mode').value='sell';$('eo-auction').closest=()=>({dataset:{},querySelector:()=>$('eo-run-panel')});
 const requests=[];const c=vm.createContext({$,setTimeout:fn=>fn(),document:{hidden:false,createElement:tag=>new Element(tag)},globalThis:{HubControlLabels:{set:(node,text)=>node.textContent=text}},window:{addEventListener(){}},token:undefined,status:async()=>{},updateSoldListings(){},api:async(route,payload)=>{requests.push(payload);return reply?reply(payload):{rows:[{name:'Cotton',itemId:268,amount:20,review:'cotton'},{name:'Gold',itemId:2,amount:100,review:'gold'}]}}});vm.runInContext(source,c);vm.runInContext('marketAvailable=true;',c);return {c,$,requests};}

test('opening before token initialization still checks and loads collections',async()=>{const {$,requests}=setup(p=>p?{status:'ready',rows:[],listings:[]}:{status:'available'});await $('eo-task-market').onclick();assert.equal(requests[0],undefined);assert.deepEqual(requests.slice(1).map(p=>p.mode),['sell','proceeds']);assert.doesNotMatch($('eo-auction-collections-status').textContent,/farming run/);});
test('Refresh retries a failed capability check and recovers without reopening',async()=>{let available=false;const {$,requests}=setup(p=>p?{status:'ready',rows:[],listings:[]}:{status:available?'available':'unavailable',message:'Temporarily connecting'});await $('eo-task-market').onclick();assert.equal($('eo-auction-load').disabled,false);available=true;await $('eo-auction-form').onsubmit({preventDefault(){}});assert.deepEqual(requests.filter(Boolean).map(p=>p.mode),['sell','proceeds']);});
test('Sell can show purchased items and return to sale proceeds without dropping current listings',async()=>{
 const active={itemId:268,name:'Cotton',amount:20,price:500};
 const gift={itemId:268,name:'Cotton',amount:20,review:'gift-review'};
 const {$,requests}=setup(payload=>!payload?{status:'available'}:payload.mode==='gifts'
  ?{status:'ready',rows:[gift]}
  :{status:'ready',rows:[],proceeds:[],listings:[active],listingCount:1});
 await $('eo-task-market').onclick();
 assert.deepEqual(requests.filter(Boolean).map(x=>x.mode),['sell']);
 assert.equal($('eo-auction-collections-title').textContent,'Sale proceeds');
 await $('eo-auction-collection-switch').onclick();
 assert.equal($('eo-auction-collections-title').textContent,'Purchased items');
 assert.match($('eo-auction-collection-rows').textContent,/Cotton/);
 assert.equal($('eo-auction-slots').textContent,'1 / 10 listings');
 await $('eo-auction-collection-switch').onclick();
 assert.equal($('eo-auction-collections-title').textContent,'Sale proceeds');
 assert.deepEqual(requests.filter(Boolean).map(x=>x.mode),['sell','gifts','proceeds']);
});

test('verified own snapshot with no sold rows needs no second market request',async()=>{const {$,requests}=setup(p=>p?{status:'ready',rows:[],listings:[],listingCount:0}:{status:'available'});await $('eo-task-market').onclick();assert.deepEqual(requests.filter(Boolean).map(p=>p.mode),['sell']);assert.equal($('eo-auction-collections-status').textContent,'No sale proceeds to collect.');});

test('a failed inventory read does not chain another collections request',async()=>{const {$,requests}=setup(p=>p?{status:'unconfirmed',message:'Market read deadline reached.'}:{status:'available'});await $('eo-task-market').onclick();assert.deepEqual(requests.filter(Boolean).map(p=>p.mode),['sell']);assert.equal($('eo-auction-collections-status').textContent,'Market read deadline reached.');assert.equal($('eo-auction-load').disabled,false);});

test('a visible Sell view retries an unverified read when the playtest returns live',async()=>{
 let attempts=0;
 const {c,$}=setup(p=>!p?{status:'available'}:++attempts===1
  ?{status:'unconfirmed',message:'Market read was not verified.'}
  :{status:'ready',rows:[],listings:[],proceeds:[],listingCount:0});
 await $('eo-task-market').onclick();
 vm.runInContext('marketRetryAt=1;',c);
 await c.retryMarketOnLive({state:'reconnecting',viewer:true});
 assert.equal(attempts,1);
 $('eo-auction').hidden=true;
 await c.retryMarketOnLive({state:'live',viewer:true});
 assert.equal(attempts,1);
 $('eo-auction').hidden=false;
 await c.retryMarketOnLive({state:'live',viewer:true});
 assert.equal(attempts,2);
 assert.equal($('eo-auction-slots').textContent,'0 / 10 listings');
 assert.equal($('eo-auction-collections-status').textContent,'No sale proceeds to collect.');
 await c.retryMarketOnLive({state:'live',viewer:true});
 assert.equal(attempts,2);
});

test('Sell reviews fixed lots with the current stock and caps the count to free slots',async()=>{
 const offer={itemId:37,name:'Feathers',amount:10,stock:137,stockId:'stack',review:'first'};
 const snapshot={status:'ready',sessionId:'game',listingCount:1,listingLimit:10,rows:[offer],listings:[],proceeds:[]};
 const {c,$}=setup(payload=>payload?snapshot:{status:'available'});
 await $('eo-task-market').onclick();
 assert.match($('eo-auction-results').textContent,/137 in bag/);
 await $('eo-auction-results').querySelectorAll('button')[0].onclick();
 assert.equal($('eo-auction-quantity').max,'9');
 $('eo-auction-quantity').valueAsNumber=9;
 $('eo-auction-price').valueAsNumber=800;
 c.updateSaleSummary();
 assert.match($('eo-auction-sale-summary').textContent,/9 listings × 10 = 90 items · 47 left in bag · 7,200 Eons/);
 assert.equal(c.maxListings({...offer,stock:25},snapshot),2);
});

test('one sale review submits ten lots with new review tokens and never replays an uncertain write',async()=>{
 const {c}=setup();
 const offer={itemId:37,amount:10,stock:110,stockId:'stack',review:'review-0'};
 for(const failAt of [null,3]){
  const requests=[];
  let confirmed=0;
  const result=await c.submitListings(async payload=>{
   requests.push(payload);
   if(payload.mode==='confirm'){
    assert.equal(payload.review,'review-'+confirmed);
    assert.equal(payload.price,800);
    if(confirmed===failAt)return {status:'unconfirmed',message:'Awaiting receipt'};
    confirmed++;
    return {status:'confirmed'};
   }
   return {status:'ready',sessionId:'game',listingCount:confirmed,listingLimit:10,
    rows:[{...offer,stock:110-10*confirmed,review:'review-'+confirmed}]};
  },{offer,sessionId:'game',count:10,pricePerListing:800},()=>{});
  assert.equal(result.confirmed,failAt??10);
  assert.equal(requests.filter(x=>x.mode==='confirm').length,failAt===null?10:4);
  assert.equal(requests.at(-1).mode,'confirm');
 }
});

test('multi-listing stops after a session change without submitting the next listing',async()=>{
 const {c}=setup();
 const steps=[];
 const result=await c.submitListings(async payload=>{
  steps.push(payload.mode);
  return payload.mode==='confirm'?{status:'confirmed'}:{status:'ready',sessionId:'other'};
 },{offer:{review:'first'},sessionId:'game',count:2,pricePerListing:800},()=>{});
 assert.equal(result.confirmed,1);
 assert.deepEqual(steps,['confirm','sell']);
});

test('an older live owner shows why the review is limited and hides the quantity input',async()=>{
 const offer={itemId:37,name:'Feathers',amount:10,review:'first'};
 const snapshot={status:'ready',listingCount:6,listingLimit:10,rows:[offer],listings:[],proceeds:[]};
 const {$}=setup(payload=>payload?snapshot:{status:'available'});
 await $('eo-task-market').onclick();
 await $('eo-auction-results').querySelectorAll('button')[0].onclick();
 assert.equal($('eo-auction-quantity-field').hidden,true);
 assert.equal($('eo-auction-quantity').disabled,true);
 assert.match($('eo-auction-sale-summary').textContent,/one listing at a time/);
 assert.equal($('eo-auction-confirm').disabled,false);
});

test('Sell groups identical lots without changing slot counts',async()=>{
 const rows=[
  {name:'Airguard Feathers',itemId:37,amount:10,price:800,remainingMinutes:3100},
  {name:'Airguard Feathers',itemId:37,amount:10,price:800,remainingMinutes:2980},
  {name:'Airguard Feathers',itemId:37,amount:10,price:900,remainingMinutes:3000},
  {name:'Airguard Feathers',itemId:37,amount:20,price:800,remainingMinutes:3000},
 ];
 const {$}=setup(p=>p?{status:'ready',rows:[],listings:rows,proceeds:[],listingCount:4,listingLimit:10}:{status:'available'});
 await $('eo-task-market').onclick();
 assert.equal($('eo-auction-owned-rows').nodes.length,3);
 assert.match($('eo-auction-owned-rows').nodes[0].textContent,/2 listings · 10 per listing · 800 Eons each · First expires in 2d 1h/);
 assert.equal($('eo-auction-slots').textContent,'4 / 10 listings');
});

test('the confirmed sale snapshot advances a batch without refreshing listings',async()=>{
 const {c}=setup();
 const steps=[];
 const first={review:'a',stockId:'stack',stock:20,itemId:37,amount:10};
 const reply=(review,stock,listingCount)=>({status:'confirmed',snapshot:{status:'ready',sessionId:'game',listingLimit:10,listingCount,
  rows:[{...first,review,stock}]}});
 const result=await c.submitListings(async payload=>{
  steps.push([payload.mode,payload.review]);
  return payload.review==='a'?reply('b',10,7):reply(null,0,8);
 },{offer:first,sessionId:'game',count:2,pricePerListing:800},()=>{});
 assert.deepEqual(steps,[['confirm','a'],['confirm','b']]);
 assert.equal(result.confirmed,2);
 assert.equal(result.snapshot.listingCount,8);
});

test('a pre-send combat refusal refreshes the review and retries without duplicating a sale',async()=>{
 const {c}=setup();
 const seen=[];
 const offer={itemId:665,stockId:'feathers',amount:10,stock:781,review:'old'};
 const result=await c.submitListings(async request=>{
  seen.push([request.mode,request.review]);
  if(request.review==='old')return {status:'rejected',message:'Combat is active. Confirm the transaction again after reaching safety.'};
  if(request.mode==='sell')return {status:'ready',sessionId:'live',listingCount:9,listingLimit:10,rows:[{...offer,review:'fresh'}]};
  return {status:'confirmed'};
 },{offer,sessionId:'live',count:1,pricePerListing:800},()=>{});
 assert.equal(result.confirmed,1);
 assert.deepEqual(seen,[['confirm','old'],['sell',undefined],['confirm','fresh']]);
});

test('Buy and Sell show one search in the common toolbar and keep Refresh in place',async()=>{
 const {$,requests}=setup(payload=>payload?{status:'ready',rows:[],listings:[],proceeds:[]}:{status:'available'});
 await $('eo-task-market').onclick();
 assert.equal($('eo-auction-sell-filter').hidden,false);
 assert.equal($('eo-auction-item-field').hidden,true);
 $('eo-auction-mode').value='browse';
 await $('eo-auction-mode').onchange();
 assert.equal($('eo-auction-item-field').hidden,false);
 assert.equal($('eo-auction-sell-filter').hidden,true);
 assert.equal($('eo-auction-load').hidden,false);
 assert.equal($('eo-auction-load').disabled,true);
 assert.deepEqual(requests.filter(Boolean).map(x=>x.mode),['sell']);
});

test('sold-listing badges show both the verified count and an uncounted notice',()=>{
 const badgeCode=entry.slice(entry.indexOf(' function updateSoldListings('),entry.indexOf(' async function status('));
 const buttons=new Map(['eo-actions-tab','eo-task-market'].map(id=>{
  const attributes=new Map();
  return [id,{badge:null,querySelector(){return this.badge;},append(badge){this.badge=badge;},
   setAttribute(name,value){attributes.set(name,value);},getAttribute:name=>attributes.get(name),
   removeAttribute:name=>attributes.delete(name)}];
 }));
 const c=vm.createContext({$:id=>buttons.get(id),document:{createElement:()=>({textContent:'',setAttribute(){}})}});
 vm.runInContext(badgeCode,c);
 c.updateSoldListings(3,true);
 for(const button of buttons.values()){
  assert.equal(button.badge.textContent,'3');
  assert.match(button.getAttribute('aria-label'),/3 sold listings to collect/);
 }
 c.updateSoldListings(null,true);
 assert.equal(buttons.get('eo-actions-tab').badge.textContent,'!');
 c.updateSoldListings(0,false);
 for(const button of buttons.values()){assert.equal(button.badge.hidden,true);assert.equal(button.getAttribute('aria-label'),undefined);}
});

test('a recovering hunt retains verified listings until the next live read',async()=>{
 let occupied=6,recovering=false;
 const {c,$}=setup(p=>!p?{status:'available'}:recovering?
  {status:'busy',message:'Session is recovering or changing maps.'}:
  {status:'ready',rows:[],listings:[],proceeds:[],listingCount:occupied});
 await c.retryMarketOnLive({state:'live',viewer:true});
 await $('eo-task-market').onclick();
 recovering=true;
 await $('eo-auction-form').onsubmit({preventDefault(){}});
 assert.equal($('eo-auction-slots').textContent,'6 / 10 listings');
 assert.match($('eo-auction-status').textContent,/Showing last checked listings/);
 assert.equal($('eo-auction-confirm').disabled,true);
 recovering=false;occupied=5;
 vm.runInContext('marketRetryAt=1;',c);
 await c.retryMarketOnLive({state:'live',viewer:true});
 assert.equal($('eo-auction-slots').textContent,'5 / 10 listings');
});

test('a definite listing throttle requests a fresh review while an uncertain receipt stops',async()=>{
 for(const status of ['rejected','unconfirmed']){
  const {c}=setup();
  const seen=[];
  const offer={itemId:665,stockId:'feathers',amount:10,stock:50,review:'initial'};
  const result=await c.submitListings(async p=>{
   seen.push(p.review??p.mode);
   if(p.review==='initial')return {status,message:'Auction queries are too fast. Wait before requesting again.'};
   if(p.mode==='sell')return {status:'ready',sessionId:'hunt',listingLimit:10,listingCount:8,rows:[{...offer,review:'fresh'}]};
   return {status:'confirmed'};
  },{offer,sessionId:'hunt',count:1,pricePerListing:800,occupied:8},()=>{});
  assert.deepEqual(seen,status==='rejected'?['initial','sell','fresh']:['initial']);
  assert.equal(result.confirmed,status==='rejected'?1:0);
 }
});
