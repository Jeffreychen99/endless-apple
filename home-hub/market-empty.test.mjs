import test from 'node:test';import assert from 'node:assert/strict';import vm from 'node:vm';import {readFileSync} from 'node:fs';
const source=readFileSync(new URL('./public/endless.js',import.meta.url),'utf8');
const classify=vm.runInNewContext('('+source.slice(source.indexOf(' function marketEmptyText('),source.indexOf(' function renderMarketResults(')).trim()+')');
test('confirmed empty market data gets an explicit state',()=>{
 for(const type of ['browse','listings'])assert.equal(classify({status:'ready',rows:[]},type),'No listings available.');
 assert.equal(classify({status:'ready',rows:[]},'sell'),'No sellable items available.');
 assert.equal(classify({status:'ready',rows:[]},'collectables'),'Nothing to collect.');
});
test('missing, unavailable and unresolved data never claims no listings',()=>{
 for(const response of [{status:'ready'},{status:'unavailable',rows:[]},{status:'ready',rows:[],unresolved:true}])assert.notEqual(classify(response,'listings'),'No listings available.');
});
test('empty result is visibly rendered in the result list',()=>{
 const results={children:[],replaceChildren(){this.children=[];},append(n){this.children.push(n);}};
 const ctx={results,loadedType:'browse',loadedOffers:[],loadedBlocked:false,loadedEmptyText:'No listings available.',sellSearch:{value:''},filterStatus:{},showOffers(){},document:{createElement:()=>({})}};
 vm.runInNewContext(source.slice(source.indexOf(' function renderOffers(){'),source.indexOf(" sellSearch.addEventListener"))+'\nrenderOffers();',ctx);
 assert.equal(results.children[0].textContent,'No listings available.');
});
