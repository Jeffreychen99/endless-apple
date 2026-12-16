// Offline browser-frame regression: run with node playthrough/automation/tests/test_spectator_frames.cjs.
const fs=require('node:fs'),vm=require('node:vm'),assert=require('node:assert/strict');
const source=fs.readFileSync(require('node:path').join(__dirname,'../../../tools/playtest/host/PlaytestSpectator.cs'),'utf8');
const script=source.split('<script>')[1].split('</script>')[0];
(async()=>{
 let urls=[];
 let next,draws=[],closed=0,frame={width:1400,height:900},fail=false,captionFail=false;
 let stats={x:10,y:10,mapId:368,scene:1,mapWidth:100,mapHeight:100,hp:34,maxHp:40,mana:0,maxMana:20,stamina:0,maxStamina:100,xpRemaining:1234,xpFraction:.25,nextLevel:28};
 const ctx={drawImage:(...args)=>draws.push(args.slice(1))};
 const elements={stage:{clientWidth:1000,clientHeight:700},view:{width:0,height:0,getContext:()=>ctx,style:{},addEventListener:(name,fn)=>handlers[name]=fn,setPointerCapture:id=>captured=id,hasPointerCapture:id=>captured===id,releasePointerCapture:()=>captured=null},follow:{disabled:true,addEventListener:(name,fn)=>followHandlers[name]=fn},status:{},caption:{}};
 for(const name of ['hp','mana','stamina','tnl']){
   elements[name+'-value']={textContent:''};elements[name+'-fill']={style:{width:''}};
 }
 const env={document:{getElementById:id=>elements[id]},setTimeout:f=>next=f,
 Intl,fetch:async url=>{urls.push(url);if(fail)throw Error('offline');if(url==='/scene'&&captionFail)throw Error('caption offline');return {ok:true,blob:async()=>frame,text:async()=>'',json:async()=>stats};},
 createImageBitmap:async data=>({...data,close:()=>closed++})};
 await vm.runInNewContext(script,env);
 assert.deepEqual(draws.at(-1),[-200,-100,1400,900]);
 assert.equal(elements['hp-value'].textContent,'34 / 40');
 assert.equal(elements['hp-fill'].style.width,'85%');
 assert.equal(elements['mana-value'].textContent,'0 / 20');
 assert.equal(elements['stamina-value'].textContent,'0 / 100');
 assert.equal(elements['stamina-fill'].style.width,'0%');
 assert.equal(elements['tnl-value'].textContent,'1,234 to Lv 28');
 // A larger observer increases the backing image, but our center and scale stay fixed.
 frame={width:1800,height:1100};await next();
 assert.deepEqual(draws.at(-1),[-400,-200,1800,1100]);
 assert.equal(elements.view.width,1000);assert.equal(elements.view.height,700);
 // Stale/small frames, failed fetches, and failed decoding never clear the current canvas.
 const count=draws.length;frame={width:500,height:700};await next();assert.equal(draws.length,count);
 fail=true;await next();assert.equal(draws.length,count);fail=false;
 env.createImageBitmap=async()=>{throw Error('bad png')};await next();assert.equal(draws.length,count);
 env.createImageBitmap=async data=>({...data,close:()=>closed++});
 frame={width:1800,height:1100};captionFail=true;await next();assert.equal(draws.length,count+1);
 assert.equal(elements.status.textContent,'· live · 2 updates/sec');
 assert.equal(closed,4);
 stats={};captionFail=false;await next();
 assert.equal(elements['hp-value'].textContent,'—');
 assert.equal(elements['mana-value'].textContent,'—');
 assert.equal(elements['stamina-value'].textContent,'—');
 assert.equal(elements['tnl-value'].textContent,'—');
 // Every viewer requests the shared following frame, with no private render camera.
 assert.ok(urls.filter(u=>u.startsWith('/frame.png')).every(u=>!/[?&](view|x|y)=/.test(u)));
 assert.ok(!source.includes('pannedViews') && !source.includes("pointerdown"));
 const beforeHidden=urls.length,beforeDraws=draws.length;env.document.hidden=true;
 for(let i=0;i<120;i++)await next();
 assert.equal(urls.length,beforeHidden);assert.equal(draws.length,beforeDraws);
 env.document.hidden=false;await next();assert.ok(urls.length>beforeHidden);assert.equal(draws.length,beforeDraws+1);
 console.log('PASS: centered shared frames, failure isolation, confirmed vitals, no per-viewer rendering.');
})().catch(e=>{console.error(e);process.exitCode=1});
