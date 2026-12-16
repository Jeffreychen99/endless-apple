using Endless.Apple.Protocol;
using Endless.Apple.World;
using Endless.Apple.Playtest;
using System.Threading.Channels;

internal static class ObjectInteractionTests
{
    private static byte[] N(int n,int w)=>EoWire.Number(n,w);
    private static ItemDescriptor Item(int variant=0)=>ItemDescriptor.Parse([..N(2,2),..N(variant,1),1,1,1,1,1,1,1]);
    private static byte[] Entries(int n)=>n==0?[]:[..Item().ToArray(),..N(n,3)];
    private static byte[] Open(int x=4)=>[36,235,..N(x,1),..N(4,1),..Entries(5)];
    private static byte[] BoardListing()=>[36,140,..N(34,2),..N(0,1),..N(0,1),..N(1,1),..N(11,2),255,.."Author"u8.ToArray(),255,.."Town news"u8.ToArray(),255];
    private static byte[] Bag(int n=10)=>[241,226,..N(20,2),..N(70,2),..Item().ToArray(),..N(n,4)];
    public static async Task<int> RunAsync(string root)
    {
        var checks=ChestInformationTests.Run();void Check(bool v,string m){if(!v)throw new Exception("Objects: "+m);checks++;}
        void Invalid(Action action){try{action();}catch(InvalidDataException){checks++;return;}throw new Exception("Invalid object data accepted");}
        var catalog=ItemCatalog.Load(root);
        Check(catalog.Find(1646) is {Name:"Frog Head",Cursed:true} && catalog.Find(1640) is {Name:"Lotus Helmet",Cursed:false},"current catalog confirms cursed flag independently of classic item-special enum");
        var text=DialogCatalog.Load(root);Check(text.Count==313,"dialog catalog count");
        Check(text.Find(202)?.Text=="Do you want to abort your current quest and exit the map?","quest exit meaning");
        Check(text.Find(47)?.Text.Contains("controlled by something else")==true,"controlled gate text");
        Check(!WorldPortalRules.CanEnter(new(1,1,0,MinimumLevel:12),11),"open passage level restriction");
        Check(!WorldPortalRules.CanEnter(new(1,1,0,MinimumLevel:12),null),"unknown level is not eligible");
        Check(WorldPortalRules.CanEnter(new(1,1,0,MinimumLevel:12),12),"open passage level boundary");
        Check(WorldPortalRules.CanEnter(new(1,1,7,MinimumLevel:12),1) && WorldPortalRules.CanEnter(new(1,1,8,MinimumLevel:12),1),"special passage exemptions");
        Check(WorldPortalRules.CanInteract(new(1,1,7)) && !WorldPortalRules.CanInteract(new(1,1,6)) && !WorldPortalRules.CanInteract(new(1,1,8)),"only type7 special request");
        Check((new MapPortal(1,1,6){Flags=8}).ShowsControlledGateNotice && !(new MapPortal(1,1,6){Flags=1}).ShowsControlledGateNotice
            && !(new MapPortal(1,1,8){Flags=8}).ShowsControlledGateNotice,"controlled-gate notice uses verified flag bit3 only");
        var portalWire=BodyExit(new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458).InteractPortal(4,4));
        Check(portalWire[0]==22 && portalWire[1]==35 && portalWire.AsSpan(3).SequenceEqual([..N(4,1),..N(4,1)]),"current special portal wire");
        Check(text.Find(218)?.Title=="Knowledge Book" && text.Label(29) is not null,"dialog pairs and interface strings");
        var eds=File.ReadAllBytes(Path.Combine(root,"data","data","dat002.eds"));
        foreach(var end in new[]{0,4,6,7,19,eds.Length-1})Invalid(()=>DialogCatalog.Parse(eds.AsSpan(0,end)));
        Invalid(()=>DialogCatalog.Parse([..eds,1]));
        var questClickMap=new WorldMap("Quest objects",10,10,0,[]) {
            TileTypes=new Dictionary<(int,int),int>{{(4,4),60},{(5,4),61},{(6,4),62}}};
        Check(questClickMap.CanClickDesktopQuestObject(4,4,4,4) && !questClickMap.CanClickDesktopQuestObject(4,4,3,4),
            "desktop floor triggers require standing on their tile");
        Check(questClickMap.CanClickDesktopQuestObject(5,4,5,4) && questClickMap.CanClickDesktopQuestObject(5,4,4,4) &&
            questClickMap.CanClickDesktopQuestObject(6,4,6,5) && !questClickMap.CanClickDesktopQuestObject(6,4,5,5) &&
            !questClickMap.CanClickDesktopQuestObject(3,4,3,4),"desktop object and exit accept cardinal reach and verified tile types");
        var questExitWire=BodyExit(new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458).ExitQuestObject(4,4));
        Check(questExitWire[0]==26 && questExitWire[1]==78 && questExitWire.AsSpan(3).SequenceEqual([..N(4,1),..N(4,1)]),"current quest exit wire");
        var desktopWire=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        var desktopInspect=BodyExit(desktopWire.InspectQuestObject(4,5));
        var desktopExit=BodyExit(desktopWire.ExitQuestObject(6,7));
        Check(desktopInspect is [48,77,_,5,6] && desktopExit is [23,77,_,7,8],
            "0.4.59 quest object and confirmed exit use the Windows coordinate-char packets");
        static byte[] BodyExit(byte[] frame)=>RechargedSession.Transform(frame.AsSpan(2),9,false);
        var maps=Directory.GetFiles(Path.Combine(root,"data","maps"),"*.emf").Select(p=>(Path:p,Map:WorldMap.Load(File.ReadAllBytes(p)))).ToArray();
        var gate=maps.Single(m=>Path.GetFileName(m.Path)=="00015.emf").Map.AreaBanners.Single(b=>b.Graphic==31);
        Check(gate.Contains(41,3,3) && !gate.Contains(42,3,3) && !gate.Contains(41,1,4),"banner Manhattan radius and level limits");
        Check(maps.Sum(m=>m.Map.AreaBanners.Count)==24,"0.4.59 release proximity banners");
        var aeven=maps.Single(m=>Path.GetFileName(m.Path)=="00014.emf").Map;
        Check(aeven.SignAt(21,41) is {Title:"Aeven",Message:"Welcome to main town Aeven."} && aeven.IsObjectTile(21,41),"Aeven sign title, body and clickable art");
        Check(maps.Single(m=>Path.GetFileName(m.Path)=="00019.emf").Map.SignAt(40,14) is {QuestId:3001,Title:"Port Master Job Offer"},"quest poster reads its quest ID, not position");
        Check(maps.Single(m=>Path.GetFileName(m.Path)=="00076.emf").Map.SignAt(63,36) is {Picture:18},"illustrated sign points to the original page");
        var signWire=BodyExit(new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459).StartSignQuest(3001));
        Check(signWire[0]==13 && signWire[1]==77 && signWire.AsSpan(3).SequenceEqual([..N(1,1),..N(3001,2)]),"confirmed sign acceptance uses original client packet");
        var bank=new WorldMapSwitches();
        Check(bank.Apply(241,[..N(200,2),..N(3,1)]) && bank.Snapshot.Span[200]==3,"single map switch");
        Check(bank.Apply(242,[2,3]) && bank.Snapshot.Span[1]==2 && bank.Snapshot.Span[200]==3,"indexed switches preserve higher values");
        var oldSwitches=bank.Snapshot;
        Check(!bank.Apply(241,[1,254,2,255,254,2]) && oldSwitches.Equals(bank.Snapshot),"malformed switch batch is atomic");
        bank.EnterMap([..N(1,2),1,1,1,1,254,..N(1,2),1,1,2,..N(212,2),..N(5,1)]);
        Check(bank.Snapshot.Span[1]==2 && bank.Snapshot.Span[200]==0 && bank.Snapshot.Span[212]==5,"map entry retains global switches and replaces local ones");
        Check(maps.Count(m=>m.Map.SwitchTiles.Count>0)==15,"release maps with switch-linked scenery");
        Check(maps.Length>400,"shipped map coverage");
        Check(maps.SelectMany(m=>m.Map.Portals).Any(p=>p.Type==6 && p.Flags==1 && !p.ShowsControlledGateNotice)
            && maps.SelectMany(m=>m.Map.Portals).Any(p=>p.Type==6 && p.Flags==8 && p.ShowsControlledGateNotice),"shipped portal flag metadata decoded");
        Check(maps.Any(m=>m.Map.Chests.Count>0),"chest metadata absent");
        foreach(var (_,map) in maps)foreach(var chest in map.Chests)Check(chest.X<map.Width && chest.Y<map.Height,"chest coordinate");
        Check(maps.Single(m=>Path.GetFileName(m.Path)=="00008.emf").Map.ChestAt(11,24) is not null,"map8 real chest section");
        Check(maps.Single(m=>Path.GetFileName(m.Path)=="00021.emf").Map.ChestAt(0,11) is null,"earlier metadata section is not chests");
        var artwork=new WorldArtwork(root);var visibleChestPixels=0;
        foreach(var (_,map) in maps.Where(m=>m.Map.Chests.Count>0).Take(8))
        {
            var chest=map.Chests.FirstOrDefault(c=>map.TileTypes.GetValueOrDefault((c.X,c.Y))==67);if(chest is null)continue;var hits=new WorldPicking();
            _=WorldRenderer.Render(map,root,camera:new WorldCamera(chest.X,chest.Y+1,320,240),artwork:artwork,picking:hits);
            for(var y=0;y<hits.Height;y++)for(var x=0;x<hits.Width;x++)if(hits.ObjectAt(x,y)==(chest.X,chest.Y))visibleChestPixels++;
        }
        Check(visibleChestPixels>100,"shipped chest art has no object picking pixels");
        var wire=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        byte[] Body(byte[] frame)=>RechargedSession.Transform(frame.AsSpan(2),9,false);
        var opening=Body(wire.OpenChest(4,4));Check(opening[0]==31 && opening[1]==58 && opening.AsSpan(3).SequenceEqual([..N(4,1),..N(4,1)]),"current chest open opcode");
        var adding=Body(wire.DepositChest(4,4,Item(),2));Check(adding[0]==16 && adding[1]==58 && adding.AsSpan(5,10).SequenceEqual(Item().ToArray()) && EoWire.Number(adding.AsSpan(15,3))==2,"current chest deposit opcode");
        var taking=Body(wire.TakeChest(4,4,Item()));Check(taking[0]==17 && taking[1]==58 && taking.Length==15,"current whole-stack take opcode");
        var inspection=Body(wire.InspectQuestObject(4,4));Check(inspection[0]==51 && inspection[1]==78 && inspection.Length==5,"current quest-object opcode");
        var boardOpening=Body(wire.OpenBoard(0));Check(boardOpening[0]==31 && boardOpening[1]==23 && EoWire.Number(boardOpening.AsSpan(3,2))==0,"board opcode");
        var boardReading=Body(wire.ReadBoardPost(34,11));Check(boardReading[0]==17 && boardReading[1]==23 && EoWire.Number(boardReading.AsSpan(3,2))==34 && EoWire.Number(boardReading.AsSpan(5,2))==11,"board read opcode");
        var board=WorldBoard.Parse(BoardListing());Check(board.Context==34 && board.Entries[0]==new WorldBoardEntry(11,"Author","Town news"),"board listing");
        Invalid(()=>WorldBoard.Parse(BoardListing()[..^2]));
        Check(WorldBoardPost.Parse([21,140,..N(11,2),.."Welcome to Aeven."u8.ToArray()]).Text=="Welcome to Aeven.","board post");
        var key=Enumerable.Range(1,catalog.Count).First(id=>catalog.Find(id) is {Type:9,EffectTarget:>0});
        var owned=new WorldInventory(0,100,[new(key,1)]);var category=catalog.Find(key)!.EffectTarget;
        Check(WorldPortalRules.HasKey(category,owned,catalog),"key category");
        Check(!WorldPortalRules.HasKey(category,new(0,100,[]),catalog),"absent key");
        var active=new WorldQuestJournal([new(88,1,"",0,0,0,0,0)]);var complete=new WorldQuestHistory([89]);
        Check(WorldPortalRules.CanRequest(new(1,1,3,category),owned,catalog,null,null),"keyed door");
        Check(!WorldPortalRules.CanRequest(new(1,1,4,88),owned,catalog,active,complete),"active is not completed");
        Check(WorldPortalRules.CanRequest(new(1,1,4,89),owned,catalog,active,complete),"completed quest gate");
        Check(WorldPortalRules.CanRequest(new(1,1,5,88),owned,catalog,active,complete),"active quest gate");
        Check(WorldPortalRules.CanRequest(new(1,1,5,89),owned,catalog,active,complete),"active-or-complete gate");
        Check(!WorldPortalRules.CanRequest(new(1,1,5,88),owned,catalog,null,null),"unknown quests");
        Check(!WorldPortalRules.CanRequest(new(1,1,3,0,12),owned,catalog,null,null,11),"below level gate");
        Check(WorldPortalRules.CanRequest(new(1,1,3,0,12),owned,catalog,null,null,12),"level boundary");
        Check(!WorldPortalRules.CanRequest(new(1,1,6),owned,catalog,active,complete),"special effect not ordinary open");
        var mapFixture=new WorldMap("Objects",10,10,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        bool Step(int fx,int fy,int x,int y)=>mapFixture.CanStep(fx,fy,x,y,new WorldDoors()) && (x,y)!=(4,4);
        var waterMap=mapFixture with {TileTypes=new Dictionary<(int,int),int>{{(4,4),64}},RestrictedTiles=new HashSet<(int,int)>{(4,4)}};
        foreach(int type in new[]{80,82,88})
            Check((waterMap with {TileTypes=new Dictionary<(int,int),int>{{(4,4),type}}}).IsObjectTile(4,4),"desktop service tile has a pickable sprite");
        Check(waterMap.IsObjectTile(4,4) && !waterMap.CanWalk(4,4,new WorldDoors()),"water source has object picking without becoming walkable");
        var water=new WorldApproachIntent(new(WorldObjectKind.Water,0,4,4,3),4,7,100);
        Check(water.Next(waterMap,3,4,7,0,100,true,Step).Action==WorldApproachAction.Move,"approach water source");
        Check(water.Next(waterMap,3,4,5,0,200,true,Step).Action==WorldApproachAction.Interact,"water requires adjacency without forcing attack facing");
        Check(water.Next(waterMap,4,4,5,0,200,true,Step).Action==WorldApproachAction.Canceled,"water approach cannot cross a scene change");
        var intent=new WorldApproachIntent(new(WorldObjectKind.Chest,0,4,4,3),4,7,100);
        Check(intent.Next(mapFixture,3,4,7,0,100,true,Step).Action==WorldApproachAction.Move,"approach chest");
        Check(intent.Next(mapFixture,3,4,5,0,200,true,Step).Action==WorldApproachAction.Interact,"adjacent chest");
        Check(intent.Next(mapFixture,4,4,5,0,200,true,Step).Action==WorldApproachAction.Canceled,"scene cancels");
        Check(intent.Next(mapFixture,3,4,5,0,200,false,Step).Action==WorldApproachAction.Canceled,"missing target");
        var harvest=new WorldApproachIntent(new(WorldObjectKind.Resource,7,4,4,3),4,5,100);
        var handMap=mapFixture with {Resources=[new(7,4,4,1)]};
        Check(harvest.Next(handMap,3,4,5,0,100,true,Step).Action==WorldApproachAction.Interact,"hand resource starts directly and lets the server turn the player");
        Check(harvest.Next(mapFixture,3,4,5,0,100,true,Step)==new WorldApproachStep(WorldApproachAction.Face,2),"resource facing");
        Check(harvest.Next(mapFixture,3,4,5,2,200,true,Step).Action==WorldApproachAction.Interact,"resource once eligible");
        Check(harvest.Next(mapFixture,3,4,5,2,3100,true,Step).Action==WorldApproachAction.Canceled,"stalled approach");
        Check(new WorldApproachIntent(new(WorldObjectKind.Chest,0,4,4,3),4,7,100).Next(mapFixture,3,4,7,0,100,true,(_,_,_,_)=>false).Action==WorldApproachAction.Canceled,"unreachable");
        var cycling=new WorldApproachIntent(new(WorldObjectKind.Chest,0,8,8,3),1,1,100);
        for(var t=100L;t<120100;t+=500)cycling.Next(mapFixture,3,1,t%1000==100?1:2,0,t,true,Step);
        Check(cycling.Next(mapFixture,3,1,1,0,120100,true,Step).Action==WorldApproachAction.Canceled,"cycling approach absolute limit");
        var picking=new WorldPicking();picking.Reset(2,2);picking.Set(0,0,WorldPicking.ObjectTarget(249,249));
        Check(picking.ObjectAt(0,0)==(249,249) && picking.LockerAt(0,0)==null && picking.DoorAt(0,0)==null && picking.NpcAt(0,0) is null && picking.ActorAt(0,0)==0,"object band");
        picking.Set(0,0,42);Check(picking.ObjectAt(0,0)==null,"actor occlusion");
        picking.Set(0,0,0);Check(picking.ObjectAt(0,0)==null,"scenery occlusion");
        Check(WorldChest.ParseOpen(Open()).Entries[0].Amount==5,"opening parser");
        Invalid(()=>WorldChest.ParseOpen(Open()[..^1]));
        Invalid(()=>WorldChest.ParseOpen([36,235,..N(4,1),..N(4,1),..Entries(5),..Entries(1)]));
        foreach(var mode in new[]{"success","close-open","close-sent","close-queued","wrong-item","stale","malformed","transition","timeout","quest","board","cancel-face","cancel-attack","cancel-object","quest-control","chest-control","chest-take-control","exit","exit-cancel","exit-stale","exit-queued-cancel","portal7"})checks+=await Session(mode);
        return checks;
    }
    private static async Task<int> Session(string mode)
    {
        var checks=0;void Check(bool v,string why){if(!v)throw new Exception("Chest "+mode+": "+why);checks++;}
        var world=new RechargedWorldState(42);var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Legacy0457);
        using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(13));
        void Send(byte[] body)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(body,world.Entered?20:6,true)));
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(4,1).CopyTo(actor,2);N(5,1).CopyTo(actor,3);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);Send(Bag());Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var phase=0;var transfers=0;var done=false;string? chestKey=null;var refusedPartial=false;
        var controlMap=new WorldMap("Quest fixture",10,10,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray())
            {TileTypes=new Dictionary<(int,int),int>{[(4,4)]=mode=="chest-control"?67:60},Chests=[new(4,4,1,0)]};
        var controller=new PlaytestController(new ItemCatalog(),new NpcCatalog(),line=>
        {
            using var result=System.Text.Json.JsonDocument.Parse(line);
            if(mode=="chest-take-control" && result.RootElement.TryGetProperty("status",out var chestStatus))
            {
                if(chestStatus.GetString()=="observed")chestKey=result.RootElement.GetProperty("changes").GetProperty("entries")[0].GetProperty("key").GetString();
                if(chestStatus.GetString()=="rejected"){Check(transfers==0,"partial take wrote no packet");refusedPartial=true;}
                if(chestStatus.GetString()=="confirmed")
                {Check(refusedPartial && transfers==1 && world.Inventory!.Entries[0].Amount==15 && world.Chest!.Entries.Count==0,"whole-stack control reconciled exactly once");done=true;stop.Cancel();}
            }
            if(result.RootElement.TryGetProperty("status",out var status) && status.GetString()=="attempted")
            {Check((mode=="chest-control"?world.ChestOpenRequestRevision:world.QuestObjectRequestRevision)==1 && world.QuestJournal is null && world.Chest is null,"controller invented progress");done=true;stop.Cancel();}
        },()=>stop.Cancel());
        peer.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            if(mode=="portal7" && body[1]==213)
            {Check(body[0]==25 && body.AsSpan(3).SequenceEqual([..N(5,1),..N(5,1)]),"special portal interaction");Check(!world.MovePending && !world.Doors.IsOpen(5,5),"portal request is not movement or opening");done=true;stop.Cancel();return;}
            if(mode=="exit-queued-cancel" && body[1]==57)throw new Exception("Canceled exit was sent");
            if(mode=="exit" && body[1]==57)
            {Check(body[0]==31 && body.AsSpan(3).SequenceEqual([..N(4,1),..N(4,1)]),"exit coords and distinct request");Check(world.QuestJournal is null && world.Inventory!.Entries[0].Amount==10,"exit predicts nothing");done=true;stop.Cancel();return;}
            if(mode=="cancel-object" && body[1]==57)throw new Exception("Canceled quest-object request was sent");
            if(mode.StartsWith("cancel-") && body[1] is 102 or 204)throw new Exception("Canceled object action was sent");
            if(mode is "quest" or "quest-control" && body[1]==57)
            {
                Check(body[0]==90 && body.AsSpan(3).SequenceEqual([..N(4,1),..N(4,1)]),"quest tile request");
                Check(world.Inventory!.Entries[0].Amount==10 && world.QuestJournal is null,"quest request invented outcome");if(mode=="quest"){done=true;stop.Cancel();}return;
            }
            if(mode=="board" && body[1]==140)
            {
                if(body[0]==36){Check(EoWire.Number(body.AsSpan(3,2))==0,"board kind");Send(BoardListing());}
                else{Check(body[0]==20 && EoWire.Number(body.AsSpan(3,2))==34 && EoWire.Number(body.AsSpan(5,2))==11,"board context and post");Send([21,140,..N(11,2),.."Welcome to Aeven."u8.ToArray()]);}
                return;
            }
            if(body[1]!=235)return;
            if(body[0]==36)
            {Check(body.AsSpan(3).SequenceEqual([..N(4,1),..N(4,1)]),"open payload");if(mode=="close-open")world.DismissChest();if(mode!="chest-control")Send(Open());return;}
            transfers++;
            Check(body.AsSpan(3,2).SequenceEqual([..N(4,1),..N(4,1)]) && body.AsSpan(5,10).SequenceEqual(Item().ToArray()),"exact identity");
            Check(!world.RequestDrop(Item(),1) && !world.RequestMove(0) && !world.RequestLockerOpen(4,4),"transfer isolation");
            if(body[0]==17)
            {
                Check(EoWire.Number(body.AsSpan(15,3))==2 && world.Inventory!.Entries[0].Amount==10,"no deposit prediction");
                if(mode=="timeout")return;
                if(mode=="close-sent")world.DismissChest();
                if(mode=="transition"){Send([3,216,..N(0,1)]);return;}
                if(mode=="wrong-item")Check(!world.Apply([2,235,..Item(1).ToArray(),..N(2,4),..N(8,4),..N(18,2),..N(70,2),..Entries(7)]) && world.ChestPending,"variant mismatch");
                byte[] result=[2,235,..Item().ToArray(),..N(2,4),..N(8,4),..N(18,2),..N(70,2),..Entries(7)];
                Send(mode=="malformed"?result[..^1]:result);
            }
            else
            {Check(body[0]==20 && body.Length==15,"take has no quantity");Send([42,235,..Item().ToArray(),..N(mode=="chest-take-control"?5:7,3),..N(20,2),..N(70,2)]);}
        };
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
            {
                if(!w.Entered)return;
                if(mode=="portal7")
                {if(phase==0){phase=1;Check(w.RequestMove(3),"approach special portal");}return;}
                if(mode.StartsWith("exit") && phase==0)
                {
                    phase=1;Check(!w.RequestQuestExit(9,9),"remote exit");Check(w.RequestQuestExit(4,4),"propose exit");
                    var choice=w.QuestExit!;Check(choice is not null,"exit choice");
                    Check(!w.ConfirmQuestExit(choice! with {}),"forged exit choice");
                    if(mode=="exit-cancel")w.DismissQuestExit();
                    if(mode=="exit-stale")w.CancelMovementIntent();
                    if(mode is "exit-cancel" or "exit-stale")
                    {Check(!w.ConfirmQuestExit(choice!) && w.QuestExit is null,"dismissed or stale exit");done=true;stop.Cancel();return;}
                    Check(w.ConfirmQuestExit(choice!),"confirm exit");Check(!w.ConfirmQuestExit(choice!),"duplicate exit");
                    if(mode=="exit-queued-cancel"){w.CancelMovementIntent();Check(w.RequestChestOpen(4,4),"next queued command");phase=1;}
                    return;
                }
                if(mode is "quest-control" or "chest-control")
                {
                    if(phase==0){phase=1;Check(controller.Enqueue(new(1,mode=="chest-control"?"chest-open":"quest-object",X:4,Y:4,MapId:21)),"enqueue quest object");}
                    controller.Tick(w,controlMap);return;
                }
                if(mode=="chest-take-control")
                {
                    if(phase==0){phase=1;Check(w.RequestChestOpen(4,4),"open for control");return;}
                    if(phase==1 && w.Chest is not null && !w.ChestPending){phase=2;Check(controller.Enqueue(new(1,"observe",Section:"chest")),"observe chest key");}
                    else if(phase==2 && chestKey is not null){phase=3;Check(controller.Enqueue(new(2,"chest-take",Target:2,Index:4,Key:chestKey,MapId:21)),"reject partial control");}
                    else if(phase==3 && refusedPartial){phase=4;Check(controller.Enqueue(new(3,"chest-take",Target:2,Index:5,Key:chestKey,MapId:21)),"whole take control");}
                    controller.Tick(w,controlMap);return;
                }
                if(mode=="board")
                {
                    if(phase==0){phase=1;Check(!w.RequestBoard(9,9),"remote board");Check(w.RequestBoard(4,4),"board open");return;}
                    if(phase==1 && w.Board is not null && !w.BoardPending){phase=2;Check(!w.RequestBoardPost(99),"unknown post");Check(w.RequestBoardPost(11),"read post");return;}
                    if(phase==2 && w.BoardPost is not null && !w.BoardPending){Check(w.BoardPost.Text=="Welcome to Aeven.","post confirmed");w.DismissBoard();Check(!w.BoardVisible,"close board");done=true;stop.Cancel();}
                    return;
                }
                if(phase==0 && mode=="quest")
                {phase=1;Check(!w.RequestQuestObject(9,9),"remote quest object");Check(w.RequestQuestObject(4,4),"quest object request");Check(!w.RequestQuestObject(4,4),"duplicate quest object");return;}
                if(phase==0)
                {
                    if(mode.StartsWith("cancel-")){Check(mode=="cancel-object"?w.RequestQuestObject(4,4):mode=="cancel-face"?w.RequestFace(2,interaction:true):w.RequestAttack(interaction:true),"queue object action");w.CancelMovementIntent();}
                    phase=1;Check(!w.RequestChestOpen(9,9),"remote open");Check(w.RequestChestOpen(4,4),"open");Check(!w.RequestChestOpen(4,4),"duplicate open");return;}
                if(phase==1 && !w.ChestPending)
                {
                    if(mode.StartsWith("cancel-") || mode=="exit-queued-cancel"){Check(w.Chest is not null,"next command after canceled action");done=true;stop.Cancel();return;}
                    if(mode=="close-open"){Check(!w.ChestVisible && w.Chest is null,"late opening");done=true;stop.Cancel();return;}
                    if(w.Chest is null)return;
                    Check(!w.CanTransferChest(Item(),1,true) && w.CanTransferChest(Item(),5,true),"whole-stack take");
                    phase=2;Check(w.RequestChestTransfer(Item(),2,false),"deposit");
                    var pendingChest=w.Chest;var pendingBag=w.Inventory;
                    Check(w.Apply([24,235,1,1,1,..N(2,2),..N(3,1),..N(7,2),..N(50,2),..N(12500,3)]) && w.ChestPending
                        && ReferenceEquals(pendingChest,w.Chest) && ReferenceEquals(pendingBag,w.Inventory) && w.ChestInformation?.Attempt==7,"information never settles transfer or changes contents");
                    var goodInformation=w.ChestInformation;w.Apply([24,235,1]);
                    Check(ReferenceEquals(goodInformation,w.ChestInformation) && w.ChestInformationIssue is not null && w.ChestPending && !w.InventoryUnsupported,"malformed information isolated from payment safety");
                    if(mode=="close-queued")w.DismissChest();if(mode=="stale")w.Apply(Bag(9));return;
                }
                if(phase==2 && !w.ChestPending)
                {
                    if(mode is "malformed" or "transition" or "timeout")
                    {Check(w.InventoryUnsupported && w.Inventory!.Entries[0].Amount==10,"unconfirmed transfer");done=true;stop.Cancel();return;}
                    if(mode is "stale" or "close-queued")
                    {Check(transfers==0 && !w.InventoryUnsupported,"unsent transfer");done=true;stop.Cancel();return;}
                    Check(w.Inventory!.Entries[0].Amount==8,"deposit confirmed");
                    if(mode=="close-sent"){Check(!w.ChestVisible && w.Chest is null,"closed result reopened");done=true;stop.Cancel();return;}
                    Check(w.Chest!.Entries[0].Amount==7,"contents");var currentChest=w.Chest;
                    Check(w.Apply([24,235,1,1,1,..N(2,2),..N(6,1),..N(8,2),..N(50,2),..N(0,3)]) && ReferenceEquals(currentChest,w.Chest)
                        && w.ChestInformation?.Roll=="Winner" && w.ChestInformationIssue is null && w.Inventory!.Entries[0].Amount==8,"winning information is not an inventory award");
                    phase=3;Check(w.RequestChestTransfer(Item(),7,true),"take");return;
                }
                if(phase==3 && !w.ChestPending)
                {Check(w.Inventory!.Entries[0].Amount==15 && w.Chest!.Entries.Count==0,"take confirmed");Check(!w.Apply([42,235,..Item().ToArray(),..N(7,3),..N(20,2),..N(70,2)]),"duplicate take");
                    w.DismissChest();Check(w.ChestInformation is null && !w.Apply([24,235,1,1,1,..N(2,2),1,1,1,1,1,1,1,1]),"closed chest ignores late information");done=true;stop.Cancel();}
            },stop.Token,canWalk:(x,y)=>false,canLeave:(x,y)=>true,canInteractPortal:(x,y)=>(x,y)==(5,5),canOpenChest:(x,y)=>(x,y)==(4,4),canInspectObject:(x,y)=>(x,y)==(4,4),noticeBoardAt:(x,y)=>(x,y)==(4,4)?0:null,canExitQuestObject:(x,y)=>(x,y)==(4,4));
        }
        catch(OperationCanceledException)when(done){}
        catch(OperationCanceledException e){throw new Exception($"Chest {mode} stalled phase {phase}: {world.ChestStatus}",e);}
        Check(done,"fixture complete");return checks;
    }
    private sealed class Peer:Stream
    {
        private readonly Channel<byte> input=Channel.CreateUnbounded<byte>();public Action<byte[]>? Written;
        public void Receive(byte[] data){foreach(var b in data)input.Writer.TryWrite(b);}
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default)
        {if(buffer.IsEmpty)return 0;var value=await input.Reader.ReadAsync(token);buffer.Span[0]=value;return 1;}
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> data,CancellationToken token=default)
        {token.ThrowIfCancellationRequested();Written?.Invoke(data.ToArray());return ValueTask.CompletedTask;}
        public override bool CanRead=>true;public override bool CanWrite=>true;public override bool CanSeek=>false;
        public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override int Read(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Write(byte[] b,int o,int c)=>throw new NotSupportedException();
        public override void Flush(){}public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long n)=>throw new NotSupportedException();
    }
}
