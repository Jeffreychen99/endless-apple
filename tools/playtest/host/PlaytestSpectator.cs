using System.Net;
using System.Text;
using System.Text.Json;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using Endless.Apple.Playtest;

// Tools-only, loopback-only observer. Never holds the session or accepts game commands.
internal sealed class PlaytestSpectator : IAsyncDisposable
{
    private sealed record Scene(WorldMap Map, WorldActor Player, WorldActor[] Actors,
        WorldNpc[] Npcs, WorldGroundItem[] Items, IReadOnlySet<(int X,int Y)> Doors,CutscenePresentation? Cutscene,WorldSceneEffect[] Effects,WorldPlayerEffect[] PlayerEffects,WorldNpcEffect[] NpcEffects,IReadOnlyDictionary<int,int> Resources,IReadOnlyList<WorldRangedTrace> Traces,IReadOnlySet<int> QuestDefinitions,(int X,int Y)? Destination);
    private readonly HttpListener listener = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly WorldArtwork artwork;
    private readonly string root;
    private readonly QuestMarkerResolver questMarkers;
    private readonly Task worker;
    private readonly Task server;
    private Scene? pending;
    private byte[]? frame;
    private string sceneText="";
    private string statsJson="{}";
    private long nextCapture;
    private readonly RecentViewer viewer=new();
    private readonly DictionarySnapshotCache<int,int> resourceSnapshots=new();
    private readonly List<WorldSpeechPlacement> speech=[];
    public PlaytestSpectator(string assetRoot, int port)
    {
        root=assetRoot; artwork=new(root);questMarkers=new(QuestCatalog.Load(root),artwork.Npcs);
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        worker=Task.Run(RenderLoop);
        server=Task.Run(Serve);
    }
    public void Capture(RechargedWorldState state, WorldMap map,(int X,int Y)? destination=null,(int Received,int Total)? proceeds=null)
    {
        var now=Environment.TickCount64;
        if(now<nextCapture)return;
        nextCapture=now+500;
        if(!state.Entered || state.TransitionPending || state.Player is not {} player)
        {Interlocked.Exchange(ref pending,null);Volatile.Write(ref frame,null);Volatile.Write(ref statsJson,"{}");return;}
        var progress=state.Experience is {} experience ? WorldLevelProgress.FromTotal(experience.Total) : null;
        Volatile.Write(ref statsJson,JsonSerializer.Serialize(new {
            mapId=state.CurrentMapId,scene=state.SceneRevision,x=player.X,y=player.Y,mapWidth=map.Width,mapHeight=map.Height,hp=player.Hp,maxHp=player.MaxHp,mana=player.Tp,maxMana=player.MaxTp,
            stamina=player.Stamina,maxStamina=player.MaxStamina,
            gold=state.Inventory is {} bag && !state.InventoryUnsupported ? (int?)(bag.Entries.FirstOrDefault(e=>e.ItemId==1)?.Amount??0) : null,
            saleProceeds=proceeds is {} batch ? new {received=batch.Received,total=batch.Total} : null,
            soldListings=state.UncollectedAuctionSales,soldListingsPending=state.AuctionProceedsAvailable,
            xpRemaining=progress?.Remaining,xpFraction=progress?.Fraction,nextLevel=progress is null?(int?)null:progress.Level+1
        }));
        if(!viewer.Active(now))
        {Interlocked.Exchange(ref pending,null);Volatile.Write(ref frame,null);return;}
        // Records are immutable; copy collections while on the session thread.
        Interlocked.Exchange(ref pending,new Scene(map,player,state.Actors.ToArray(),
            state.Npcs.ToArray(),state.GroundItems.ToArray(),state.Doors.Snapshot(),state.Cutscene,state.WorldEffects,state.PlayerEffects,state.NpcEffects,resourceSnapshots.Capture(state.ResourceAmounts),state.RangedTraces,questMarkers.AvailableDefinitions(state.QuestRepository,state.ConfirmedLevel,state.UnavailableQuestOffers),destination??state.PendingMoveDestination));
        var scene=state.Cutscene;
        Volatile.Write(ref sceneText,state.CutsceneIssue ?? (scene is {SpeakerDefinition:null}?scene.Caption:""));
    }
    private async Task RenderLoop()
    {
        try
        {
            using var timer=new PeriodicTimer(TimeSpan.FromMilliseconds(500));
            while(await timer.WaitForNextTickAsync(lifetime.Token))
            {
                var scene=Interlocked.Exchange(ref pending,null);
                if(scene is null || !viewer.Active(Environment.TickCount64))continue;
                // All viewers share one following frame; no per-viewer world renders.
                var viewport=viewer.Viewport;
                try{Volatile.Write(ref frame,Render(scene,new WorldCamera(scene.Player.X,scene.Player.Y,viewport.Width,viewport.Height)));}
                catch(Exception e) when(e is IOException or InvalidDataException or ArgumentException){Volatile.Write(ref frame,null);}
            }
        }
        catch(OperationCanceledException) when(lifetime.IsCancellationRequested){}
    }
    private byte[] Render(Scene scene,WorldCamera camera)
    {
        speech.Clear();
        var image=WorldRenderer.Render(scene.Map,root,scene.Actors,camera,artwork,scene.Npcs,
            animationFrame:(int)(Environment.TickCount64/500%4),groundItems:scene.Items,openDoors:scene.Doors,
            cutscene:scene.Cutscene,effects:scene.Effects,playerEffects:scene.PlayerEffects,npcEffects:scene.NpcEffects,
            resourceAmounts:scene.Resources,rangedTraces:scene.Traces,questNpcDefinitions:scene.QuestDefinitions,speechPlacements:speech);
        PlaytestNavigationOverlay.Draw(image,camera,scene.Destination);
        foreach(var placement in speech)
            artwork.Speech.Draw(image,placement.Speech,placement.X,placement.HeadY-placement.Gap,pixelDensity:1);
        return WorldRenderer.Png(image);
    }
    private async Task Serve()
    {
        try
        {
            while(!lifetime.IsCancellationRequested)
            {
                var context=await listener.GetContextAsync().WaitAsync(lifetime.Token);
                try
                {
                    var response=context.Response;
                    response.Headers["Cache-Control"]="no-store";
                    byte[] body;
                    if(context.Request.HttpMethod!="GET") {response.StatusCode=405;body=[];}
                    else if(context.Request.Url?.AbsolutePath=="/")
                    {response.ContentType="text/html; charset=utf-8";body=Encoding.UTF8.GetBytes(Page);}
                    else if(context.Request.Url?.AbsolutePath=="/scene")
                    {body=Encoding.UTF8.GetBytes(Volatile.Read(ref sceneText));response.ContentType="text/plain; charset=utf-8";}
                    else if(context.Request.Url?.AbsolutePath=="/stats")
                    {body=Encoding.UTF8.GetBytes(Volatile.Read(ref statsJson));response.ContentType="application/json; charset=utf-8";}
                    else if(context.Request.Url?.AbsolutePath=="/frame.png")
                    {
                        var query=context.Request.QueryString;
                        var width=int.TryParse(query["width"],out var w)?Math.Clamp(w,320,2048):800;
                        var height=int.TryParse(query["height"],out var h)?Math.Clamp(h,240,1536):600;
                        viewer.RequestViewport(Environment.TickCount64,width,height);
                        body=Volatile.Read(ref frame)??[];
                        response.ContentType="image/png";if(body.Length==0)response.StatusCode=503;}
                    else {response.StatusCode=404;body=[];}
                    response.ContentLength64=body.Length;
                    await response.OutputStream.WriteAsync(body,lifetime.Token).AsTask().WaitAsync(TimeSpan.FromSeconds(2),lifetime.Token);
                }
                catch(Exception e) when(e is IOException or HttpListenerException or TimeoutException){}
                finally{context.Response.Close();}
            }
        }
        catch(Exception e) when(lifetime.IsCancellationRequested && e is OperationCanceledException or HttpListenerException or ObjectDisposedException){}
    }
    public async ValueTask DisposeAsync()
    {
        lifetime.Cancel();listener.Close();
        await Task.WhenAll(worker,server);
        lifetime.Dispose();
    }
    private const string Page="""
<!doctype html><meta charset="utf-8"><meta name="viewport" content="width=device-width">
<title>Endless playtest spectator</title>
<style>body{height:100vh;display:flex;flex-direction:column;overflow:hidden;margin:0;background:#171714;color:#eee;font:14px system-ui;text-align:center}header{padding:8px}#vitals{display:grid;grid-template-columns:repeat(4,minmax(0,1fr));gap:6px;padding:4px 8px 8px;background:#594022}.vital{min-width:0;padding:4px 6px;background:#2d2418;border:1px solid #99713d;text-align:left}.vital-label{display:flex;justify-content:space-between;gap:4px;font-size:12px;color:#f0dfb8;white-space:nowrap}.vital-label span{overflow:hidden;text-overflow:ellipsis}.track{height:7px;margin-top:4px;background:#181610;border:1px solid #6e5434}.fill{height:100%;width:0;background:#ba4d42}.mana .fill{background:#5183bb}.stamina .fill{background:#68a362}.tnl .fill{background:#d6ac4e}@media(max-width:520px){#vitals{grid-template-columns:repeat(2,minmax(0,1fr))}}#stage{flex:1;min-height:0}canvas{display:block;width:100%;height:100%;image-rendering:pixelated}#caption:empty{display:none}header span{color:#bbb}</style>
<header>Playtest spectator · read only <span id="status">· waiting for world</span><small style="display:block;color:#bbb">Yellow outline: destination</small></header>
<div id="vitals" aria-label="Character status">
<div class="vital hp"><div class="vital-label"><span>HP</span><span id="hp-value">—</span></div><div class="track"><div class="fill" id="hp-fill"></div></div></div>
<div class="vital mana"><div class="vital-label"><span>Mana</span><span id="mana-value">—</span></div><div class="track"><div class="fill" id="mana-fill"></div></div></div>
<div class="vital stamina"><div class="vital-label"><span>Stamina</span><span id="stamina-value">—</span></div><div class="track"><div class="fill" id="stamina-fill"></div></div></div>
<div class="vital tnl"><div class="vital-label"><span>TNL XP</span><span id="tnl-value">—</span></div><div class="track"><div class="fill" id="tnl-fill"></div></div></div>
</div><div id="stage"><canvas id="view" role="img" aria-label="Live game view"></canvas></div>
<div id="caption" style="white-space:pre-line;padding:12px;color:#f0e1b4;min-height:3em"></div>
<script>
const view=document.getElementById('view'),status=document.getElementById('status'),stage=document.getElementById('stage');
const ctx=view.getContext('2d');
const count=new Intl.NumberFormat();
function setVital(name,value,fraction){
    document.getElementById(name+'-value').textContent=value;
    document.getElementById(name+'-fill').style.width=(Number.isFinite(fraction)?Math.max(0,Math.min(1,fraction))*100:0)+'%';
}
async function refreshStats(){
    try{
        const r=await fetch('/stats',{cache:'no-store'});
        if(!r.ok)throw Error('Stats unavailable');
        const s=await r.json();
        setVital('hp',Number.isFinite(s.hp)&&s.maxHp>0?count.format(s.hp)+' / '+count.format(s.maxHp):'—',s.hp/s.maxHp);
        setVital('mana',Number.isFinite(s.mana)&&s.maxMana>0?count.format(s.mana)+' / '+count.format(s.maxMana):'—',s.mana/s.maxMana);
        setVital('stamina',Number.isFinite(s.stamina)&&s.maxStamina>0?count.format(s.stamina)+' / '+count.format(s.maxStamina):'—',s.stamina/s.maxStamina);
        setVital('tnl',Number.isFinite(s.xpRemaining)?count.format(s.xpRemaining)+' to Lv '+s.nextLevel:'—',s.xpFraction);
    }catch{setVital('hp','—',0);setVital('mana','—',0);setVital('stamina','—',0);setVital('tnl','—',0);}
}
async function refresh(){
    try{
        if(document.hidden)return;
        await refreshStats();
        if(document.hidden)return;
        const width=Math.max(1,stage.clientWidth),height=Math.max(1,stage.clientHeight);
        const r=await fetch('/frame.png?width='+width+'&height='+height,{cache:'no-store'});
        if(!r.ok)throw Error('Frame unavailable');
        const bitmap=await createImageBitmap(await r.blob());
        try{
            // A larger viewport request may precede the next server render.
            // Keep the last complete frame until a sufficiently large one is decoded.
            if(document.hidden)return;
            if(bitmap.width<Math.min(width,2048)||bitmap.height<Math.min(height,1536))return;
            if(view.width!==width)view.width=width;
            if(view.height!==height)view.height=height;
            ctx.imageSmoothingEnabled=false;
            const scale=Math.max(1,width/bitmap.width,height/bitmap.height);
            const w=bitmap.width*scale,h=bitmap.height*scale;
            ctx.drawImage(bitmap,(width-w)/2,(height-h)/2,w,h);
            status.textContent='· live · 2 updates/sec';
        }finally{bitmap.close();}
        // Caption failure must not blank or dim a successfully presented frame.
        try{const scene=await fetch('/scene',{cache:'no-store'});if(scene.ok)document.getElementById('caption').textContent=await scene.text();}catch{}
    }catch{status.textContent='· waiting for frame or disconnected';}
    finally{setTimeout(refresh,500);}
}
refresh();
</script>
""";
}
