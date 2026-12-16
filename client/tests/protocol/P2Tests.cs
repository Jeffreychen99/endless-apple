using Endless.Apple.Protocol;
using Endless.Apple.World;
using System.Threading.Channels;

internal static class P2Tests
{
    private static byte[] N(int value,int width)=>EoWire.Number(value,width);
    internal static byte[] BankListing(int balance=500)=>[36,239,..N(1234,3),..N(balance,4),..N(0,4),..N(0,3),1,..N(20,2),1];
    public static async Task<int> RunAsync(string root)
    {
        var count=Models(root);
        foreach(var mode in new[]{"deposit","withdraw","empty-wallet","close-queued","close-sent","changed","malformed","wrong-balance","transition","timeout","open-malformed","close-opening"})count+=await Bank(mode);
        foreach(var mode in new[]{"normal","dismiss","malformed","unknown-class","late-profile","profile-timeout","stale","transition"})count+=await QuestClass(mode);
        return count;
    }
    private static int Models(string root)
    {
        var count=0;void Check(bool value,string why){if(!value)throw new Exception("P2 models: "+why);count++;}
        void Reject(Action action){try{action();}catch(InvalidDataException){count++;return;}throw new Exception("Malformed P2 message accepted.");}
        byte[] repository=[241,57,1,1,1,1,1,1,..N(1,2),..N(85,2),..N(3,2),2,..N(10,2),..N(5,2),..N(2,2),..N(7,2),..N(7,2)];
        var state=new RechargedWorldState(42);Check(state.Apply(repository) && state.QuestRepository?.Active[85]==3 && state.QuestHistory?.QuestIds.Count==2,"confirmed packed repository preserves active state and repeated completed IDs");
        var before=state.QuestRepository;var history=state.QuestHistory;
        for(var length=2;length<repository.Length;length++)
        {state.Apply(repository[..length]);Check(ReferenceEquals(before,state.QuestRepository) && ReferenceEquals(history,state.QuestHistory) && state.QuestNotificationIssue is not null,"partial repository is atomic");}
        state.Apply([..repository,1]);Check(ReferenceEquals(before,state.QuestRepository),"repository suffix rejected");
        state.Apply([22,57,..N(85,2),..N(4,2)]);Check(state.QuestRepository?.Active[85]==4,"numeric state delta refreshes marker source");
        state.Apply([27,57,..N(85,2)]);Check(state.QuestRepository?.Active.Count==0 && state.QuestRepository.Completed.Count==2,"removal does not fabricate completion");
        state.Apply([37,57,..N(85,2)]);Check(state.QuestRepository?.Completed.Last()==85 && state.Inventory is null && state.Experience is null,"explicit completion updates marker repository without rewards");
        var quests=QuestCatalog.Load(root);var npcs=NpcCatalog.Load(root);var resolver=new QuestMarkerResolver(quests,npcs);
        var steve=npcs.SceneDefinition(26);Check(steve is >0,"original Trainer Steve quest reference");
        var empty=new WorldQuestRepository(new Dictionary<int,int>(),Array.Empty<int>());
        Check(resolver.AvailableDefinitions(null,20).Count==0 && resolver.AvailableDefinitions(empty,null).Count==0,"unknown snapshots/level do not imply eligibility");
        var available=resolver.AvailableDefinitions(empty,20);Check(available.Contains(steve!.Value),"eligible unstarted tutorial marker");
        Check(ReferenceEquals(available,resolver.AvailableDefinitions(empty,20)),"movement reuses immutable marker set");
        Check(!resolver.AvailableDefinitions(new(new Dictionary<int,int>{{26,0}},[]),20).Contains(steve.Value),"active quest is not a new offer");
        Check(!resolver.AvailableDefinitions(new(new Dictionary<int,int>(),[26]),20).Contains(steve.Value),"completed quest removes new-offer marker");
        var crow=npcs.SceneDefinition(38);Check(crow is >0 && !resolver.AvailableDefinitions(empty,6).Contains(crow.Value) && resolver.AvailableDefinitions(empty,7).Contains(crow.Value),"minimum level eligibility uses original catalog");
        Check(!resolver.AvailableDefinitions(empty,1001).Contains(steve.Value),"maximum level enforced");
        Check(quests.Eligibility.Single(q=>q.QuestId==85) is {Prerequisite:71,MinimumLevel:16,StartNpc:71},"independent current EQF field audit");
        var coin=quests.Eligibility.Single(q=>q.QuestId==3208);
        Check(quests.RepeatLimit(coin.QuestId)==2,"Ancient Exchange repeat ceiling comes from current catalog");
        var collector=npcs.SceneDefinition(coin.StartNpc)!.Value;
        var offers=new RechargedWorldState(1);var allowed=resolver.AvailableDefinitions(empty,40,offers.UnavailableQuestOffers);
        Check(allowed.Contains(collector),"eligible Ancient Exchange initially marked");
        var originalOffers=offers.UnavailableQuestOffers;
        offers.Apply([46,57,..N(1,1),..N(coin.QuestId,2)]);
        Check(offers.UnavailableQuestOffers.Contains(coin.QuestId) && originalOffers.Count==0,"explicit daily refusal publishes immutable offer restriction");
        var denied=resolver.AvailableDefinitions(empty,40,offers.UnavailableQuestOffers);
        Check(!denied.Contains(collector) && denied.Contains(steve.Value),"repeat cap hides collector while unrelated offers remain");
        Check(ReferenceEquals(denied,resolver.AvailableDefinitions(empty,40,offers.UnavailableQuestOffers)),"restricted marker set cached during movement");
        offers.Apply([46,57,..N(3,1),..N(26,2)]);
        Check(offers.UnavailableQuestOffers.Contains(26) && offers.UnavailableQuestOffers.Contains(coin.QuestId),"multiple per-quest limits retained");
        var unchanged=offers.UnavailableQuestOffers;
        offers.Apply([46,57,..N(0,1)]);
        Check(ReferenceEquals(unchanged,offers.UnavailableQuestOffers),"unidentified global limit cannot hide unrelated quest offers");
        var retained=offers.UnavailableQuestOffers;
        offers.Apply([46,57,..N(1,1),..N(coin.QuestId,2),1]);
        Check(ReferenceEquals(retained,offers.UnavailableQuestOffers),"malformed refusal cannot change markers");
        offers.Apply([16,57,..N(coin.QuestId,2)]);
        Check(!offers.UnavailableQuestOffers.Contains(coin.QuestId) && offers.UnavailableQuestOffers.Contains(26),"server-confirmed restart clears only its offer restriction");
        offers.Apply([243,57,..N(coin.QuestId,2)]);
        Check(offers.UnavailableQuestOffers.Contains(coin.QuestId),"already-completed refusal also removes unavailable offer");
        Check(new RechargedWorldState(1).UnavailableQuestOffers.Count==0,"restrictions do not leak into another session");
        var art=new WorldArtwork(root);var layers=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray();
        var map=new WorldMap("Quest marker fixture",8,8,0,layers);var npc=new WorldNpc(7,steve.Value,3,4,0);
        foreach(var scale in new[]{.6,1.0,1.5})
        {
            var camera=new WorldCamera(3,4,240,240);var plainPicking=new WorldPicking();var markedPicking=new WorldPicking();
            var plain=WorldRenderer.Render(map,root,camera:camera,artwork:art,npcs:[npc],picking:plainPicking,scale:scale);
            var marked=WorldRenderer.Render(map,root,camera:camera,artwork:art,npcs:[npc],picking:markedPicking,scale:scale,questNpcDefinitions:new HashSet<int>{steve.Value});
            Check(!plain.Rgba.SequenceEqual(marked.Rgba),"original quest glyph visible at supported zoom");
            for(var y=0;y<240;y+=2)for(var x=0;x<240;x+=2)
                if(plainPicking.NpcAt(x,y)!=markedPicking.NpcAt(x,y))throw new Exception("Quest marker altered NPC picking.");
            count++;Check(WorldRenderer.Render(map,root,camera:camera,artwork:art,npcs:[npc],scale:scale,questNpcDefinitions:new HashSet<int>()).Rgba.SequenceEqual(plain.Rgba),"revoked eligibility removes marker pixels");
        }
        byte[] JournalHeader(int page)=>[38,57,..N(page,1),1,1,1,1,1,1,1,1,255,255];
        state.Apply(JournalHeader(1));Check(state.QuestRepository!.Completed.Contains(85),"active text refresh preserves newer completed repository");
        var bank=WorldBank.Parse(BankListing());Check(bank is {Context:1234,Balance:500},"current bank listing boundary");
        for(var i=0;i<20;i++)Reject(()=>WorldBank.Parse(BankListing()[..i]));
        Reject(()=>WorldBank.Parse([..BankListing(),1]));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        var open=RechargedSession.Transform(session.OpenBank(7).AsSpan(2),9,false);
        Check(open[0]==31 && open[1]==62 && open.AsSpan(3).SequenceEqual(N(7,2)),"bank opening uses current NPC request");
        foreach(var withdraw in new[]{false,true})
        {var packet=RechargedSession.Transform(session.BankTransfer(1234,withdraw,40).AsSpan(2),9,false);Check(packet[0]==(withdraw?17:16) && packet[1]==62 && packet.AsSpan(3).SequenceEqual([..N(1234,3),..N(1,1),..N(40,4)]),"bank transfer context/currency/amount and direction");}
        var normalized=session.Decode(RechargedSession.Transform([31,62,..BankListing()[2..]],6,true));Check(WorldBank.Parse(normalized)==bank,"current incoming bank normalization");
        return count;
    }
    private static async Task<int> Bank(string mode)
    {
        var count=0;void Check(bool value,string why){if(!value)throw new Exception($"P2 bank {mode}: {why}");count++;}
        var clock=mode=="timeout"?new ManualTimeProvider():null;
        var world=new RechargedWorldState(42,timeProvider:clock){CanBank=id=>id==1};
        using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Legacy0457);
        void Send(byte[] body)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(body,world.Entered?20:6,true)));
        byte[] Bag(int cash)=>[241,226,..N(0,2),..N(70,2),..(mode=="empty-wallet"?Array.Empty<byte>():[..WorldBank.Eons.ToArray(),..N(cash,4)])];
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(25,3).CopyTo(actor,18);N(25,3).CopyTo(actor,21);
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);Send(Bag(1000));Send([13,220,..N(7,2),..N(1,2),5,5,1,255]);
        Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var phase=0;var opens=0;var transfers=0;var done=false;
        var ready=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var withdrawing=mode is "withdraw" or "empty-wallet";var startCash=mode=="empty-wallet"?0:1000;
        var expectedCash=startCash+(withdrawing?40:-40);var expectedBank=500+(withdrawing?-40:40);
        peer.Written=data=>
        {
            var packet=RechargedSession.Transform(data.AsSpan(2),9,false);if(packet[1]!=239)return;
            if(packet[0]==36){opens++;if(mode=="close-opening"){world.DismissBank();Check(!world.BankPending && !world.RequestBank(7),"dismissed read frees controls but retains one correlation boundary");world.Apply(BankListing());Check(world.Bank is null && !world.BankVisible,"late read settles without opening UI");}Send(mode=="open-malformed"?BankListing()[..^1]:BankListing());return;}
            transfers++;Check(packet[0]==(withdrawing?20:17) && packet.Length==11,"one reviewed bank transfer");
            Check(world.Bank?.Balance==500 && world.BankCash==startCash,"dispatch predicts no balance change");
            if(mode=="close-sent")world.DismissBank();
            if(mode=="transition")world.Apply([3,216,1]);
            if(mode=="timeout"){ready.TrySetResult();return;}
            if(mode=="transition")return;
            byte[] result=[2,239,..N(1,1),..N(expectedCash,4),..N(mode=="wrong-balance"?expectedBank+1:expectedBank,4),..N(0,4)];
            Send(mode=="malformed"?result[..^1]:result);
        };
        var running=world.RunAsync(peer,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},w=>
        {
            if(!w.Entered && !(phase==2 && mode=="transition"))return;
            if(phase==0){phase=1;Check(!w.RequestBank(99) && w.RequestBank(7) && !w.RequestBank(7),"known service, one opening");return;}
            if(phase==1 && !w.BankPending)
            {
                if(mode=="close-opening"){Check(!w.BankPending && w.Bank is null && !w.InventoryUnsupported,"closed read has no mutation lock");done=true;stop.Cancel();return;}
                if(mode=="open-malformed"){Check(w.Bank is null && !w.InventoryUnsupported,"malformed read grants no bank session or mutation lock");done=true;stop.Cancel();return;}
                phase=2;Check(w.Bank?.Balance==500,"confirmed bank open");
                Check(!w.RequestBankTransfer(withdrawing,0) && w.RequestBankTransfer(withdrawing,40) && !w.RequestBankTransfer(withdrawing,40),"one deliberate bounded mutation");
                if(mode=="close-queued")w.DismissBank();
                if(mode=="changed")w.Apply(Bag(999));
                return;
            }
            if(phase==2 && !w.BankPending)
            {
                var uncertain=mode is "malformed" or "wrong-balance" or "transition" or "timeout";
                Check(w.InventoryUnsupported==uncertain,"uncertain sent mutation gates future spending");
                if(!uncertain && mode is not ("close-queued" or "changed"))Check(w.Bank?.Balance==expectedBank && w.BankCash==expectedCash,"confirmed cash and bank applied atomically");
                Check(mode!="close-sent" || !w.BankVisible,"late success does not reopen dismissed UI");
                Check(transfers==(mode is "close-queued" or "changed"?0:1),"stale/closed unsent mutations send nothing; no retries");
                done=true;stop.Cancel();
            }
        },stop.Token);
        try
        {
            if(clock is not null)
            {
                await ready.Task.WaitAsync(stop.Token);
                for(var time=100;time<=10100 && !running.IsCompleted;time+=100)
                {await clock.WaitForTimerDueAsync(time,stop.Token);clock.AdvanceTo(time);}
            }
            await running;
        }
        catch(OperationCanceledException)when(done){}
        Check(done && opens==1,"bank fixture completed with one opening");return count;
    }
    private static async Task<int> QuestClass(string mode)
    {
        var count=0;void Check(bool value,string why){if(!value)throw new Exception($"P2 quest class {mode}: {why}");count++;}
        var clock=mode=="profile-timeout"?new ManualTimeProvider():null;var ready=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowed=true;var world=new RechargedWorldState(42,id=>id==2,timeProvider:clock){ClassResetAllowed=id=>allowed && id is >=1 and <=7};
        using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Legacy0457);
        void Send(byte[] body)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(body,world.Entered?20:6,true)));
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);Send([13,220,..N(7,2),..N(2,2),5,5,1,255]);Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        byte[] dialogue=[50,57,..N(0,1),..N(2,2),..N(7,2),..N(3,2),..N(123,2),..N(9,2),255,..N(1,2),.."Choose your path."u8.ToArray(),255];
        byte[] offer=[240,57,..N(0,2),..N(1234,3)];
        var phase=0;var sent=0;var done=false;
        peer.Written=data=>
        {
            var packet=RechargedSession.Transform(data.AsSpan(2),9,false);
            if(packet[0]==35 && packet[1]==57){Send(dialogue);return;}
            if(packet[0]==1 && packet[1]==227 && mode=="late-profile")
            {var record=Enumerable.Repeat((byte)1,301).ToArray();N(42,2).CopyTo(record,0);record[2]=N(1,1)[0];Send([2,227,.."Preview"u8.ToArray(),255,255,255,255,255,255,255,255,..record]);return;}
            if(packet[0]!=3 || packet[1]!=57)return;
            sent++;Check(packet.AsSpan(3).SequenceEqual([..N(123,2),..N(1234,2),..N(3,2),..N(2,2),..N(7,2),..N(2,1),..N(4,1)]),"verified token order and explicit class choice");
            Check(world.ConfirmedClassId==1 && world.Inventory is null,"dispatch predicts neither class nor inventory");done=true;stop.Cancel();
        };
        try
        {
            var running=world.RunAsync(peer,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},w=>
            {
                if(!w.Entered && phase!=3)return;
                if(phase==0)
                {
                    phase=1;Check(!w.Apply(offer) && w.QuestClassOffer is null,"unsolicited offer has no usable context");
                    if(mode is not ("unknown-class" or "late-profile" or "profile-timeout"))
                    {var record=Enumerable.Repeat((byte)1,301).ToArray();N(42,2).CopyTo(record,0);record[2]=N(1,1)[0];w.Apply([2,227,.."Preview"u8.ToArray(),255,255,255,255,255,255,255,255,..record]);}
                    Check(w.RequestTalk(7),"request known quest NPC");return;
                }
                if(phase==1 && w.QuestDialogue is not null)
                {
                    phase=2;w.Apply(mode=="malformed"?offer[..^1]:offer);
                    if(mode=="malformed"){Check(w.QuestClassOffer is null && w.QuestDialogue is not null,"bad offer retains speech and grants no choice");done=true;stop.Cancel();return;}
                    Check(w.QuestClassOffer is {ContextId:1234} && w.QuestDialogue is null,"class offer uses real prior conversation and replacement context");
                    Check(!w.RequestQuestClass(1) && !w.RequestQuestClass(99),"current and unknown classes rejected");
                    if(mode is "dismiss" or "unknown-class")
                    {if(mode=="dismiss")w.DismissDialogue();Check(!w.RequestQuestClass(4),"dismissed or unknown-class cannot submit");done=true;stop.Cancel();return;}
                    if(mode=="profile-timeout"){phase=4;ready.TrySetResult();return;}
                    if(mode=="late-profile"){Check(w.ConfirmedClassId is null && !w.RequestQuestClass(4),"class offer requests own profile before enabling selection");phase=4;return;}
                    phase=3;Check(w.RequestQuestClass(4) && !w.RequestQuestClass(4),"one explicit choice queued");
                    if(mode=="stale")allowed=false;
                    if(mode=="transition"){w.Apply([3,216,1]);Check(w.QuestClassOffer is null && !w.CanChooseQuestClass(4),"transition revokes class choice");done=true;stop.Cancel();}
                    return;
                }
                if(phase==4 && mode=="profile-timeout" && w.QuestClassOffer is null){Check(w.DialogueNotice?.Contains("Character class unavailable")==true && w.DialogueStatus is null && !w.RequestQuestClass(4),"missing own profile expires with actionable feedback");done=true;stop.Cancel();return;}
                if(phase==4 && w.ConfirmedClassId is not null){phase=3;Check(w.ConfirmedClassId==1 && w.RequestQuestClass(4),"late verified own profile enables explicit choice");return;}
                if(phase==3 && mode is "stale" or "transition")
                {Check(sent==0 && w.QuestClassOffer is null,"stale choice sends nothing");done=true;stop.Cancel();}
            },stop.Token);
            if(clock is not null)
            {await ready.Task.WaitAsync(stop.Token);for(var time=100;time<=10100 && !running.IsCompleted;time+=100){await clock.WaitForTimerDueAsync(time,stop.Token);clock.AdvanceTo(time);}}
            await running;
        }
        catch(OperationCanceledException)when(done){}
        catch(OperationCanceledException e){throw new Exception($"Quest class timeout: {mode}, phase {phase}, sent {sent}, dialogue {world.DialogueStatus}, issue {world.DialogueParseFailure}",e);}
        Check(done && sent==(mode is "normal" or "late-profile"?1:0),"fixture ends without replay");return count;
    }
    private sealed class Peer:Stream
    {
        private readonly Channel<byte> input=Channel.CreateUnbounded<byte>();public Action<byte[]>? Written;
        public void Receive(byte[] data){foreach(var b in data)input.Writer.TryWrite(b);}
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default){var b=await input.Reader.ReadAsync(token);buffer.Span[0]=b;return 1;}
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> data,CancellationToken token=default){token.ThrowIfCancellationRequested();Written?.Invoke(data.ToArray());return ValueTask.CompletedTask;}
        public override bool CanRead=>true;public override bool CanWrite=>true;public override bool CanSeek=>false;public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override int Read(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Write(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Flush(){}public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long n)=>throw new NotSupportedException();
    }
}
