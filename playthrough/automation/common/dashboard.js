// Shared presentation transport only; never sends game commands or owns a game session.
function createDashboard({endpoint,render,initialPort=null,ready=d=>d.ready!==false}){
    let session=null,gamePort=initialPort,finished=false,inFlight=false;
    const element=id=>document.getElementById(id);
    const text=(id,value)=>{const node=element(id);if(node)node.textContent=value??'—';};
    async function update(){
        if(document.hidden||inFlight)return;
        inFlight=true;
        const abort=typeof AbortController==='undefined'?null:new AbortController();
        const deadline=abort?setTimeout(()=>abort.abort(),5000):null;
        try{
            const response=await fetch(endpoint+'stats',{cache:'no-store',...(abort?{signal:abort.signal}:{})});
            if(response.ok===false)throw Error('Stats unavailable');
            const data=await response.json();if(document.hidden)return;
            render(data);
            const game=element('game'),ended=element('ended');
            const waiting=!data.finished&&!ready(data);
            if(game)game.hidden=!!data.finished||waiting;if(ended)ended.hidden=!data.finished&&!waiting;
            if(data.finished||waiting){text('endTitle',data.status||'Connecting');text('endReason',data.note||data.status);}
            else if(ready(data)&&data.spectatorPort&&(session!==data.session||gamePort!==data.spectatorPort)){
                gamePort=data.spectatorPort;if(game)game.src='http://127.0.0.1:'+gamePort+'/';session=data.session;
            }
            finished=!!data.finished;
        }catch(error){if(!finished&&!document.hidden)text('status','Connection to dashboard lost');}
        finally{if(deadline!==null)clearTimeout(deadline);inFlight=false;}
    }
    function alive(){fetch(endpoint+'alive',{method:'POST',cache:'no-store'}).catch(()=>{});}
    alive();update();setInterval(alive,1000);setInterval(update,1000);
    addEventListener('visibilitychange',()=>{if(!document.hidden)update();});
    addEventListener('pagehide',()=>navigator.sendBeacon(endpoint+'close',''));
    return {update};
}
