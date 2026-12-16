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
 const requests=[];const c=vm.createContext({$,window:{addEventListener(){}},status:async()=>{},updateSoldListings(){},document:{createElement:tag=>new Element(tag)},globalThis:{HubControlLabels:{set:(node,text)=>node.textContent=text}},token:'test',api:async(route,payload)=>{requests.push(payload);return !payload?{status:'available'}:reply?reply(payload):{status:'ready',listings:[],proceeds:[],listingCount:0,rows:[{name:'Cotton',itemId:268,amount:20,review:'cotton'},{name:'Gold',itemId:2,amount:100,review:'gold'}]}}});vm.runInContext(source,c);vm.runInContext('marketAvailable=true;',c);return {c,$,requests};}
test('Sell filters loaded rows without network calls and clearing restores every item',async()=>{
 const {c,$,requests}=setup();await $('eo-auction-form').onsubmit({preventDefault(){}});assert.equal(requests.length,1);assert.equal($('eo-auction-results').nodes.length,2);
 assert.equal($('eo-auction-results').nodes[0].nodes[0].nodes[0].src,'/eo-item-icons/268.png');
 $('eo-auction-sell-search').value='  COT  ';$('eo-auction-sell-search').listeners.input();assert.equal($('eo-auction-results').nodes.length,1);assert.match($('eo-auction-filter-status').textContent,/1 of 2/);assert.equal(requests.length,1);
 $('eo-auction-sell-search').value='no match';$('eo-auction-sell-search').listeners.input();assert.match($('eo-auction-results').textContent,/No matching/);assert.match($('eo-auction-filter-status').textContent,/No matching/);
 $('eo-auction-sell-search').value='';$('eo-auction-sell-search').listeners.input();assert.equal($('eo-auction-results').nodes.length,2);assert.equal(requests.length,1);
});
test('new filtering invalidates a review rather than silently changing its item',async()=>{
 const {$,requests}=setup();await $('eo-auction-form').onsubmit({preventDefault(){}});await $('eo-auction-results').nodes[0].nodes[1].onclick();assert.equal($('eo-auction-review').hidden,false);
 $('eo-auction-sell-search').value='gold';$('eo-auction-sell-search').listeners.input();assert.equal($('eo-auction-review').hidden,true);await $('eo-auction-review').onsubmit({preventDefault(){}});assert.deepEqual(requests.map(x=>x.mode),['sell','sell']);
});
test('icons preserve native aspect, tolerate missing art, and never guess duplicate names',()=>{
 const {c}=setup();const image=vm.runInContext('itemIcon(268)',c);assert.equal(image.loading,'lazy');assert.equal(image.decoding,'async');assert.equal(image.alt,'');image.onerror();assert.equal(image.hidden,true);
 assert.equal(vm.runInContext('itemIdentity({name:"Cotton"})',c),268);assert.equal(vm.runInContext('itemIdentity({name:"Duplicate"})',c),null);assert.equal(vm.runInContext('itemIcon(-1)',c),null);
});

test('current listings remain read-only in Sell',async()=>{
 const {$,requests}=setup(()=>({status:'ready',listings:[{name:'Cotton',itemId:268,amount:20,price:500,remainingMinutes:65}],proceeds:[],rows:[]}));
 await $('eo-auction-form').onsubmit({preventDefault(){}});
 assert.equal(requests[0].mode,'sell');
 assert.match($('eo-auction-owned-rows').textContent,/Expires in 1h 5m/);
 assert.equal($('eo-auction-owned-rows').querySelectorAll('button').length,0);
});

test('opening Sell loads inventory automatically without a Load action',async()=>{
 const {$,requests}=setup(payload=>payload?{status:'ready',rows:[{name:'Cotton',itemId:268,amount:20,review:'new'}],listings:[],listingCount:0,listingLimit:10}:{status:'available'});
 await $('eo-task-market').onclick();assert.equal(requests.length,2);assert.equal(requests[1].mode,'sell');assert.equal($('eo-auction-results').nodes.length,1);assert.match($('eo-auction-slots').textContent,/0 \/ 10/);assert.equal($('eo-auction-load').textContent,'Refresh');
});
test('Buy starts with local item choices, search is local, and selecting loads only listings',async()=>{
 const {$,requests}=setup(()=>({status:'ready',rows:[]}));$('eo-auction-mode').value='browse';await $('eo-auction-mode').onchange();
 assert.equal(requests.length,0);assert.equal($('eo-auction-buy-catalog').hidden,false);assert.equal($('eo-auction-matches').nodes.length,4);
 $('eo-auction-item').value='cot';$('eo-auction-item').listeners.input();assert.equal($('eo-auction-matches').nodes.length,1);assert.equal(requests.length,0);
 await $('eo-auction-matches').nodes[0].nodes[0].onclick();assert.equal(requests.length,1);assert.equal(requests[0].mode,'browse');assert.equal(requests[0].item,268);assert.equal($('eo-auction-buy-catalog').hidden,true);
});
test('ten occupied slots disable new listings but leave current listings visible',async()=>{
 const {$,requests}=setup(()=>({status:'ready',rows:[{name:'Cotton',itemId:268,amount:20,review:'sell'}],listings:[{name:'Gold',itemId:2,amount:100,price:500}],listingCount:10,listingLimit:10,proceeds:[]}));
 await $('eo-auction-mode').onchange();const row=$('eo-auction-results').nodes[0],button=row.nodes[1];assert.equal(button.disabled,false);assert.equal($('eo-auction-owned-rows').nodes.length,1);assert.match($('eo-auction-owned-status').textContent,/All 10 slots/);
 await button.onclick();assert.equal($('eo-auction-review').hidden,false);assert.equal($('eo-auction-confirm').hidden,true);await $('eo-auction-review').onsubmit({preventDefault(){}});assert.deepEqual(requests.filter(Boolean).map(x=>x.mode),['sell']);
});
test('nine slots permit a new review and unknown count is never treated as ten or zero',async()=>{
 const {$}=setup(()=>({status:'ready',rows:[{name:'Cotton',itemId:268,amount:20,review:'sell'}],listings:[],listingCount:9,listingLimit:10}));await $('eo-auction-mode').onchange();assert.equal($('eo-auction-results').nodes[0].nodes[1].disabled,false);
 const old=setup(()=>({status:'ready',listings:[],rows:[]}));await old.$('eo-auction-mode').onchange();assert.equal(old.$('eo-auction-slots').textContent,'0 / 10 active listings');
});

test('older farmer shows confirmed active count as 9/10 without inventing total occupied slots',async()=>{
 const {$,c}=setup(()=>({status:'ready',rows:[],listings:Array.from({length:9},()=>({name:'Cotton',itemId:268,amount:20,price:500}))}));
 await $('eo-auction-mode').onchange();assert.equal($('eo-auction-slots').textContent,'9 / 10 active listings');assert.equal(vm.runInContext('listingCount',c),null);
});
test('ten confirmed active listings are enough to enforce the capacity lockout on older farmers',async()=>{
 const {$}=setup(()=>({status:'ready',rows:[{name:'Cotton',itemId:268,amount:20,review:'sale'}],listings:Array.from({length:10},()=>({name:'Cotton',itemId:268,amount:20,price:500}))}));
 await $('eo-auction-mode').onchange();assert.equal($('eo-auction-slots').textContent,'10 / 10 active listings');await $('eo-auction-results').nodes[0].nodes[1].onclick();assert.equal($('eo-auction-confirm').disabled,true);
});
test('Sell totals separate inventory stacks but keeps the review tied to one stack',async()=>{
 const rows=[1,2].map(stock=>({name:'Chains',itemId:1102,amount:1,stock,stockId:'key'+stock,review:'sale'+stock}));
 rows.push({name:'Tin Ore',itemId:539,amount:20,stock:4,stockId:'tin',review:null});
 const {c,$}=setup(()=>({status:'ready',listingCount:0,listingLimit:10,listings:[],sessionId:'test',rows}));
 await $('eo-auction-mode').onchange();
 const results=$('eo-auction-results').nodes;
 assert.equal(results.length,2);assert.match(results[0].textContent,/3 in bag/);
 await results[0].nodes[1].onclick();
 $('eo-stack').value='1';$('eo-stack').onchange();
 assert.equal(vm.runInContext('selectedOffer.offer.review',c),'sale2');assert.equal($('eo-auction-quantity').max,'2');
 await results[1].nodes[1].onclick();
 assert.match($('eo-auction-sale-summary').textContent,/next playtest launch/);
 assert.equal($('eo-auction-confirm').disabled,true);
});
test('Eight remaining feathers allow exactly one reviewed listing of eight',async()=>{
 const rows=[{name:'Airguard Feathers',itemId:665,amount:8,stock:8,stockId:'bag',review:'partial'}];
 const {c,$,requests}=setup(()=>({status:'ready',listingCount:0,listingLimit:10,listings:[],proceeds:[],sessionId:'test',rows}));
 await $('eo-auction-mode').onchange();
 const row=$('eo-auction-results').nodes[0];
 assert.match(row.textContent,/8 × Airguard Feathers · 8 in bag/);
 await row.nodes[1].onclick();
 assert.equal($('eo-auction-confirm').disabled,false);
 assert.equal($('eo-auction-quantity').max,'1');
 assert.equal(vm.runInContext('selectedOffer.offer.amount',c),8);
 assert.ok(requests.every(p=>!p||p.mode==='sell'));
});
