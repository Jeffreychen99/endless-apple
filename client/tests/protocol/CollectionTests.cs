using Endless.Apple.Protocol;
using Endless.Apple.World;
using Endless.Apple.Playtest;
using Endless.Apple.iOS;

internal static class CollectionTests
{
    private static byte[] N(int n,int w)=>EoWire.Number(n,w);
    private static ItemDescriptor Item(int id)=>ItemDescriptor.Parse([..N(id,2),1,1,1,1,1,1,1,1]);
    public static async Task<int> RunAsync(string root)
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception(why);checks++;}
        var actor=new WorldActor(42,"Preview",4,5,2,0,0,1,0,100,100,new int[9]);var harvest=new WorldHarvest();
        var stages=new List<(string Stage,int Node)>();harvest.Diagnostic+=(stage,node)=>stages.Add((stage,node));
        harvest.BeginCollection(0,actor,1,0);
        Check(harvest.Phase==HarvestPhase.WaitingForChallenge,"hand collection shows waiting before server challenge");
        Check(harvest.TakeDue(actor,1,1000) is null && harvest.Pending,"hand collection never sends challenge-zero request");
        harvest.Apply([21,237,..N(77,4),..N(1,1)],1000);
        Check(harvest.TakeDue(actor,1,3000) is null && !harvest.AwaitingChallengeReply,"wrong resource challenge ignored");
        harvest.Apply([21,237,..N(77,4),..N(0,1)],3000);
        Check(harvest.Phase==HarvestPhase.Harvesting,"challenge starts visible harvesting phase");
        Check(harvest.TakeDue(actor,1,4999) is null && harvest.TakeDue(actor,1,5000)==(77,0),"matching challenge waits official twenty ticks");
        Check(harvest.TakeDue(actor,1,5001) is null,"challenge reply once");
        Check(harvest.Phase==HarvestPhase.AwaitingReward,"sent reply waits for reward without claiming success");
        Check(stages.Contains(("challenge",0)) && stages.Contains(("reply-prepared",0)),"harvest stages expose matching challenge and prepared reply without its value");
        harvest.TakeDue(actor,1,9000);
        Check(harvest.Phase==HarvestPhase.Idle,"timeout removes harvesting animation");
        Check(stages.Contains(("reward-timeout",0)),"missing reward distinguished from missing challenge");
        harvest.BeginCollection(0,actor,1,0);Check(harvest.TakeDue(actor,1,10000) is null && !harvest.Pending,"bounded missing challenge without request replay");
        foreach(var changed in new[]{actor with {X=5},actor with {Hp=0}})
        {harvest.BeginCollection(0,actor,1,0);Check(harvest.TakeDue(changed,1,1000) is null && !harvest.Pending,"movement/death cancels hand collection");}
        harvest.BeginCollection(0,actor,1,0);
        harvest.Apply([21,237,..N(77,4),..N(0,1)],1000);
        Check(harvest.TakeDue(actor with {Direction=0},1,3000)==(77,0),"server turn toward a hand resource preserves completion");
        harvest.Begin(0,actor,1,0);
        Check(harvest.TakeDue(actor with {Direction=0},1,1000) is null && !harvest.Pending,"tool swings still cancel when facing changes");
        harvest.BeginCollection(0,actor,1,0);Check(harvest.TakeDue(actor,2,1000) is null && !harvest.Pending,"scene cancellation");
        var wire=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        var boundary=RechargedSession.Transform(wire.CollectResource(252).AsSpan(2),9,false);
        Check(boundary[0]==17 && boundary[1]==60 && boundary[3]==253,"resource IDs use full char range, not coordinate bounds");
        try{wire.CollectResource(253);throw new Exception("Invalid resource accepted");}catch(ArgumentOutOfRangeException){checks++;}
        var items=ItemCatalog.Load(root);var npcs=NpcCatalog.Load(root);
        foreach(var mode in new[]{"normal","unknown","display-zero","challenge","server-turn","missing","refused","depleted","cancel","moved","stale-node","transition","bad-challenge","bad-reward","controller","controller-guarded","phone-navigation"})checks+=await Session(mode,items,npcs);
        return checks;
    }
    private static async Task<int> Session(string mode,ItemCatalog items,NpcCatalog npcs)
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception($"Collect {mode}: {why}");checks++;}
        var world=new RechargedWorldState(42);using var peer=new ChatTests.Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        void Send(byte[] body){var ids=RechargedIdentifiers.Outgoing(body[0],body[1]);body[0]=ids.Action;body[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(body,world.Entered?20:6,true)));}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);actor[2]=5;actor[3]=6;N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        byte[] Appearance()=>[13,224,.."Preview"u8.ToArray(),255,..actor,255];
        Send(Appearance());Send([241,226,..N(20,2),..N(70,2),..Item(1).ToArray(),..N(1000,4)]);
        if(mode=="display-zero")Send([13,237,..N(21,2),..N(0,1),..N(0,1),255]);
        else if(mode!="unknown")Send([22,237,..N(0,1),..N(3,1)]);
        Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var requested=false;var done=false;var sent=0;var confirmations=0;var available=true;long requestedAt=0;
        var writtenReplies=0;world.Harvest.Diagnostic+=(stage,node)=>{if(stage=="reply-written"){Check(node==0,"written receipt retains resource identity");writtenReplies++;}};
        var map=new WorldMap("Collection",8,8,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray()){Resources=[new(0,4,4,1)]};
        var outputs=new List<string>();var controller=mode is "controller" or "controller-guarded"?new PlaytestController(items,npcs,outputs.Add,()=>{}):null;
        var intent=new WorldInteractionIntent();
        var navigation=new WorldNavigationController(world,intent,()=>map,items,
            new((_,_,_,_,_)=>true,(_,_)=>false,(_,_)=>false,()=>{},()=>{},message=>throw new Exception(message)));
        void Reward()=>Send([42,237,..Item(2).ToArray(),..N(0,1),..N(21,2),..N(70,2)]);
        peer.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);if(body[1]!=60)return;
            if(body[0]==17)
            {
                sent++;requestedAt=Environment.TickCount64;
                Check(body.AsSpan(3).SequenceEqual(N(0,1)),"current direct request is one resource char");
                Check(world.CollectionRequestRevision==0 && world.Harvest.Pending && world.Inventory!.Entries.Count==1,"no optimistic reward or write receipt");
                if(mode=="missing")return;if(mode=="refused"){Send([46,237]);return;}
                if(mode=="bad-challenge"){Send([21,237,2]);return;}if(mode=="bad-reward"){Send([42,237,2]);return;}
                if(mode is "challenge" or "server-turn" or "phone-navigation")
                {
                    if(mode=="phone-navigation")
                    {
                        Check(intent.KeepsResourceInteraction(world,map.Resources[0]),"phone repeat-tap policy preserves pending request before challenge");
                        Check(intent.Approach is null,"phone navigation clears approach after dispatch without canceling harvest");
                    }
                    if(mode=="server-turn")Send([21,204,..N(42,2),..N(2,1)]);
                    else Send([21,237,..N(11,4),..N(1,1)]);
                    Send([21,237,..N(77,4),..N(0,1)]);return;
                }
                Reward();return;
            }
            confirmations++;Check((mode is "challenge" or "server-turn" or "phone-navigation") && body[0]==3 && body.AsSpan(3).SequenceEqual([..N(77,4),..N(0,1)]),"matching timed challenge response only");
            Check(Environment.TickCount64-requestedAt>=1900 && confirmations==1,"no early or repeated challenge response");Reward();
        };
        void Finish()
        {
            controller?.Tick(world,map);
            if(!requested || world.Harvest.Pending || mode=="controller" && !outputs.Any(s=>s.Contains("\"status\":\"confirmed\"")))return;
            var successful=mode is "normal" or "unknown" or "display-zero" or "challenge" or "server-turn" or "controller" or "controller-guarded" or "phone-navigation";
            Check(sent==(successful || mode is "missing" or "refused" or "bad-challenge" or "bad-reward"?1:0),"one request, never replay");
            Check(confirmations==(mode is "challenge" or "server-turn" or "phone-navigation"?1:0),"no speculative tool confirmation");
            Check(writtenReplies==confirmations,"transport write receipts match actual challenge completions, never merely prepared work");
            Check(successful?world.ConfirmedHarvest?.ResourceId==0 && world.Inventory!.Entries.Single(e=>e.ItemId==2).Amount==1:world.ConfirmedHarvest is null && world.Inventory!.Entries.Count==1,"only authoritative one-item reward");
            Check(world.InventoryUnsupported==(mode=="bad-reward"),"malformed reward safety isolated from read failures");
            if(mode is "bad-reward" or "bad-challenge")Check(world.GatheringIssue is not null,"unsupported result stays visible");
            done=true;stop.Cancel();
        }
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
            {
                if(w.Entered && !requested)
                {
                    requested=true;Check(!w.RequestCollection(1) && !w.RequestCollection(-1),"unverified or invalid target rejected");
                    if(mode=="phone-navigation")
                    {
                        intent.Approach=new(new(WorldObjectKind.Resource,0,4,4,w.SceneRevision),4,5,Environment.TickCount64);
                        navigation.Tick(Environment.TickCount64);return;
                    }
                    if(controller is not null){controller.Enqueue(new(1,"collect",Target:0,MapId:w.CurrentMapId,GroundCollection:mode=="controller-guarded",ThreatRadius:mode=="controller-guarded"?8:null));controller.Tick(w,map);return;}
                    Check(w.RequestCollection(0) && !w.RequestCollection(0),"one adjacent collection");
                    Check(!w.RequestDrop(Item(1),1),"collection blocks inventory transfer");
                    if(mode=="depleted")w.Apply([22,237,..N(0,1),..N(0,1)]);if(mode=="cancel")w.CancelMovementIntent();
                    if(mode=="moved"){actor[2]=6;w.Apply(Appearance());}if(mode=="stale-node")available=false;
                    if(mode=="transition")w.Apply([3,216,..N(0,1)]);return;
                }
                Finish();
            },stop.Token,tick:_=>Finish(),collectionTarget:id=>available && id==0?(4,4):null);
        }
        catch(OperationCanceledException)when(done){}
        catch(OperationCanceledException e){throw new Exception($"Collect {mode} stalled: sent={sent}, confirms={confirmations}, pending={world.Harvest.Pending}, entered={world.Entered}, receipts={world.CollectionRequestRevision}, outputs={string.Join(" | ",outputs)}",e);}
        Check(done,"collection fixture completed");return checks;
    }
}
