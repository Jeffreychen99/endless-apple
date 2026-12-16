import test from 'node:test';import assert from 'node:assert/strict';import vm from 'node:vm';import {readFileSync} from 'node:fs';
const entry=readFileSync(new URL('./public/endless.js',import.meta.url),'utf8');
const source=entry.slice(entry.indexOf(" const huntPicker=$('eo-hunt-picker')"),entry.indexOf(' function metrics(s)'));
function setup(){
 const elements=new Map();let current=null,changes=0;
 class Element{constructor(tag=''){this.tag=tag;this.nodes=[];this.dataset={};this.attrs={};this.listeners={};this.options=[];this.value='';this.hidden=false;this.disabled=false;this.open=false;}
 replaceChildren(...nodes){this.nodes=nodes;}append(...nodes){this.nodes.push(...nodes);}set textContent(value){this.nodes=[String(value)];}get textContent(){return this.nodes.map(n=>typeof n==='string'?n:n.textContent).join('');}
 setAttribute(key,value){this.attrs[key]=value;}addEventListener(key,fn){this.listeners[key]=fn;}focus(){current=this;}
 querySelectorAll(){return this.nodes.flatMap(n=>typeof n==='string'?[]:n.tag==='button'?[n]:n.querySelectorAll());}
 showModal(){this.open=true;}close(){this.open=false;this.listeners.close?.();}}
 const $=id=>{if(!elements.has(id))elements.set(id,new Element());return elements.get(id);};
 $('eo-kind').value='farm';$('eo-target').options=[{value:'9:15',textContent:'Rooster · Lv. 9'},{value:'10:202',textContent:'Frog · Lv. 25'}];$('eo-target').value='9:15';
 const document={createElement:tag=>new Element(tag),get activeElement(){return current;}};
 const c=vm.createContext({loadCatalog:async()=>{},$,document,window:{HubHuntMembership:{'9:15':{iconNpcId:15},'10:202':{iconNpcId:202}}},maps:()=>{changes++;vm.runInContext('syncHuntPicker()',c);}});
 vm.runInContext(source,c);vm.runInContext('syncHuntPicker()',c);return {$,c,changes:()=>changes};
}
test('selected hunt and every choice use their own primary monster artwork',async()=>{
 const {$}=setup();assert.equal($('eo-target').hidden,true);assert.equal($('eo-hunt-picker').nodes[0].src,'/eo-npc-icons/15.png');
 await $('eo-hunt-picker').onclick();const buttons=$('eo-hunt-choices').querySelectorAll();assert.equal(buttons.length,2);assert.equal(buttons[1].nodes[0].src,'/eo-npc-icons/202.png');assert.equal(buttons[0].attrs['aria-pressed'],'true');assert.equal($('eo-hunt-dialog').open,true);
});
test('choosing another hunt preserves its original form ID and changes selection only',async()=>{
 const {$,changes}=setup();await $('eo-hunt-picker').onclick();$('eo-hunt-choices').querySelectorAll()[1].onclick();assert.equal($('eo-target').value,'10:202');assert.equal(changes(),1);assert.equal($('eo-hunt-dialog').open,false);assert.equal($('eo-hunt-picker').attrs['aria-expanded'],'false');assert.equal($('eo-hunt-picker').nodes[0].src,'/eo-npc-icons/202.png');
});
test('keyboard navigation and dismissing do not select a different hunt',async()=>{
 const {$,c,changes}=setup();await $('eo-hunt-picker').onclick();const buttons=$('eo-hunt-choices').querySelectorAll();let prevented=false;
 $('eo-hunt-choices').listeners.keydown({key:'End',preventDefault(){prevented=true;}});assert.equal(prevented,true);assert.equal(vm.runInContext('document.activeElement',c),buttons[1]);
 $('eo-hunt-close').onclick();assert.equal($('eo-target').value,'9:15');assert.equal(changes(),0);
});
test('gathering keeps the native resource selector and absent icons retain the hunt label',async()=>{
 const {$,c}=setup();$('eo-hunt-picker').nodes[0].onerror();assert.equal($('eo-hunt-picker').nodes[0].hidden,true);assert.match($('eo-hunt-picker').textContent,/Rooster/);
 $('eo-kind').value='mine';vm.runInContext('syncHuntPicker()',c);assert.equal($('eo-hunt-picker').hidden,true);assert.equal($('eo-target').hidden,false);
});
