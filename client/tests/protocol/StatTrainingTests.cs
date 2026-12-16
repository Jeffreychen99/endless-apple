using System.Text.Json;
using Endless.Apple.Playtest;
using Endless.Apple.World;
using Endless.Apple.Protocol;
using System.Threading.Channels;

internal static class StatTrainingTests
{
    public static async Task<int> RunAsync()
    {
        var checks=0;
        foreach(var stat in Enum.GetValues<CharacterAttribute>())checks+=await Session(stat,false);
        checks+=await Session(CharacterAttribute.Strength,true);
        checks+=await Session(CharacterAttribute.Agility,false,throughController:true);
        checks+=await Session(CharacterAttribute.Strength,false,batch:true)+await Session(CharacterAttribute.Agility,false,batch:true);
        if(StatAllocation.From([0,0,0,0,0,0]) is not null || StatAllocation.From([1,-1,0,0,0,0]) is not null)throw new Exception("Invalid batch");
        checks+=2;
        checks+=await Ineligible(false)+await Ineligible(true)+await WalkingAvailability();
        var state=new RechargedWorldState(42);
        if(state.RequestStatPoint(CharacterAttribute.Strength) || state.CanSpendStatPoint((CharacterAttribute)99))throw new Exception("training without confirmed world/points accepted");
        checks++;
        var legacy=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Legacy0457);
        try{legacy.SpendStatPoint(CharacterAttribute.Strength);throw new Exception("classic request guessed");}catch(InvalidOperationException){checks++;}
        return checks;
    }
    private static async Task<int> WalkingAvailability()
    {
        var checks=0;
        void Check(bool value,string message){if(!value)throw new Exception(message);checks++;}
        var world=new RechargedWorldState(42);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(3));using var stream=new Peer();
        var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);
        EoWire.Number(100,3).CopyTo(actor,18);EoWire.Number(100,3).CopyTo(actor,21);
        void Send(byte[] b)=>stream.Receive(EoWire.Frame(RechargedSession.Transform(b,6,true)));
        Send([12,49,.."Preview"u8.ToArray(),255,..actor,255]);Send([5,7,3,4,1,254,254,1,254,254,1,255]);
        var queued=false;var done=false;
        stream.Written=_=>
        {
            if(!world.MovePending)return;
            foreach(var stat in Enum.GetValues<CharacterAttribute>())
            {
                Check(world.CanOfferStatPoint(stat),"Walking suppressed a trainable stat indicator.");
                Check(!world.CanSpendStatPoint(stat) && !world.RequestStatPoint(stat),"Walking allowed stat dispatch before its acknowledgement.");
            }
            Check(world.Points?.StatPoints==3 && !world.StatSpendPending,"Walking indicator check changed points or queued training.");
            done=true;stop.Cancel();
        };
        try
        {
            await world.RunAsync(stream,session,new RechargedWelcome(1,15,0,0,164){SessionId=42,
                Attributes=new(1,2,3,4,5,6,10,20,30,40,50),Points=new(3,14)},w=>
            {
                if(!w.Entered || queued)return;
                Check(w.CanOfferStatPoint(CharacterAttribute.Strength) && w.CanSpendStatPoint(CharacterAttribute.Strength),"Idle training availability missing.");
                Check(!w.CanOfferStatPoint((CharacterAttribute)99),"Invalid attribute offered for training.");
                queued=true;Check(w.RequestMove(0),"Walking indicator fixture could not queue a step.");
            },stop.Token,(_,_)=>true);
        }
        catch(OperationCanceledException) when(done){}
        Check(done,"Walking availability fixture did not run.");return checks;
    }

    private static async Task<int> Ineligible(bool changedBeforeDispatch)
    {
        var world=new RechargedWorldState(42);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(3));using var stream=new Peer();
        var appearance=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(appearance,0);
        EoWire.Number(100,3).CopyTo(appearance,18);EoWire.Number(100,3).CopyTo(appearance,21);
        void Send(byte[] b)=>stream.Receive(EoWire.Frame(RechargedSession.Transform(b,6,true)));
        Send([12,49,.."Preview"u8.ToArray(),255,..appearance,255]);Send([5,7,3,4,1,254,254,1,254,254,1,255]);
        var prepared=0;var queued=false;var done=false;
        session.PacketPrepared+=(action,family)=>{if(action==17 && family==103)prepared++;};
        try
        {
            await world.RunAsync(stream,session,new RechargedWelcome(1,15,0,0,164){SessionId=42,
                Attributes=new(1,2,3,4,5,6,10,20,30,40,50),Points=new(changedBeforeDispatch?1:0,14)},w=>
            {
                if(!w.Entered)return;
                if(changedBeforeDispatch && !queued)
                {
                    if(!w.RequestStatPoint(CharacterAttribute.Constitution))throw new Exception("valid pre-change request refused");
                    queued=true;
                    w.Apply([100,232,..Enumerable.Repeat((byte)1,12)]); // Point balance changed before socket dispatch.
                    return;
                }
                if(w.StatSpendPending)return;
                if(w.CanOfferStatPoint(CharacterAttribute.Strength) || w.CanSpendStatPoint(CharacterAttribute.Strength) || w.RequestStatPoint(CharacterAttribute.Strength)
                    || prepared!=0)throw new Exception("zero/stale balance spent a point");
                done=true;stop.Cancel();
            },stop.Token);
        }
        catch(OperationCanceledException) when(done){}
        if(!done)throw new Exception("ineligible training fixture did not settle");
        return changedBeforeDispatch?3:2;
    }

    private static async Task<int> Session(CharacterAttribute stat,bool delayed,bool throughController=false,bool batch=false)
    {
        var checks=0;
        void Check(bool value,string message){if(!value)throw new Exception(message);checks++;}
        byte[] N(int v,int size)=>EoWire.Number(v,size);
        var values=new[]{11,22,33,44,55,66};var changed=values.ToArray();changed[(int)stat]++;if(batch)changed[(int)CharacterAttribute.Wisdom]++;
        WorldAttributes Attributes(int[] v)=>new(v[0],v[1],v[2],v[3],v[4],v[5],100,110,120,130,140);
        var world=new RechargedWorldState(42);var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(15));using var stream=new Peer();
        void Send(byte[] body,int key=6)=>stream.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
        byte[] Points()=>[53,55,..N(batch?1:2,2),..N(14,2),..N(0,3),..N(0,3),..N(0,2)];
        byte[] Stats()=>[62,52,..changed.SelectMany(v=>N(v,2)),..new[]{100,100,75,100,101,111,121,131,141}.SelectMany(v=>N(v,3)),1];
        void Confirm()
        {
            // Both arrival orders must reconcile the same allocation, including duplicate packets.
            if((int)stat%2==0){Send(Points(),20);Send(Points(),20);Send(Stats(),20);}
            else {Send(Stats(),20);Send(Stats(),20);Send(Points(),20);}
        }
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Send([12,49,.."Preview"u8.ToArray(),255,..actor,255]);Send([5,7,3,4,1,254,254,1,254,254,1,255]);
        var replies=new List<string>();
        var controller=new PlaytestController(new ItemCatalog(),new NpcCatalog(),replies.Add,()=>{});
        var map=new WorldMap("Synthetic",100,100,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        var requested=false;var sent=0;var sawPartial=false;var sawTimeout=false;var done=false;
        stream.Written=bytes=>
        {
            var b=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            if(b[0]!=16 || b[1]!=16)return;
            sent++;
            var wireIndex=new[]{0,3,1,2,4,5}[(int)stat];
            Check(b.Length==16 && b[3]==3,"current allocation mode and packet length");
            for(var i=0;i<6;i++)Check(EoWire.Number(b.AsSpan(4+i*2,2))==(i==wireIndex || batch && i==1?1:0),"current STR/WIS/AGI/INT/CON/CHA delta order");
            Check(world.Attributes==Attributes(values) && world.Points==new WorldPointBalances(3,14),"request must not predict consumption or stats");
            Check(!world.RequestStatPoint(stat),"duplicate allocation accepted");
            if(delayed)
            {
                Send(Stats()[..^1],20); // Malformed attributes never satisfy confirmation.
                Send(Points(),20);
            }
            else Confirm();
        };
        try
        {
            await world.RunAsync(stream,session,new RechargedWelcome(1,15,0,0,164){SessionId=42,Attributes=Attributes(values),Points=new(3,14)},w=>
            {
                if(!w.Entered)return;
                if(!requested)
                {
                    requested=true;
                    if(throughController)
                    {
                        controller.Enqueue(new(1,"observe",Section:"training"));controller.Tick(w,map);
                        using var view=JsonDocument.Parse(replies[^1]);
                        var key=view.RootElement.GetProperty("changes").GetProperty("key").GetString();
                        controller.Enqueue(new(2,"train-stat",MapId:w.CurrentMapId,Key:"stale",Attribute:stat.ToString()));controller.Tick(w,map);
                        Check(replies[^1].Contains("rejected") && !w.StatSpendPending,"stale training key accepted");
                        controller.Enqueue(new(3,"train-stat",MapId:w.CurrentMapId,Key:key,Attribute:stat.ToString()));controller.Tick(w,map);
                        Check(w.StatSpendPending,"controller did not queue shared training");
                    }
                    else if(batch)
                    {
                        int[] deltas=new int[6];deltas[(int)stat]++;deltas[(int)CharacterAttribute.Wisdom]++;
                        var allocation=StatAllocation.From(deltas)!;Array.Clear(deltas);
                        Check(w.RequestStatAllocation(allocation),"could not queue mixed allocation");
                    }
                    else Check(w.CanSpendStatPoint(stat) && w.RequestStatPoint(stat),"available confirmed point cannot be allocated");
                    Check(!w.RequestStatPoint(stat) && !w.RequestStatPoint((CharacterAttribute)99),"queued duplicate/invalid stat accepted");return;
                }
                if(sent==0)return;
                if(w.StatSpendPending)
                {
                    sawPartial=true;Check(!w.CanSpendStatPoint(stat),"partial confirmation unlocked allocation");
                    if(w.StatSpendUnconfirmed && !sawTimeout)
                    {
                        sawTimeout=true;Check(w.StatSpendStatus!.Contains("Reconnect") && sent==1,"unconfirmed spend was replayed");
                        Confirm(); // A matching late confirmation can safely reconcile the one outstanding request.
                    }
                    return;
                }
                Check(w.Points==new WorldPointBalances(batch?1:2,14) && WorldStatTraining.Value(w.Attributes!,stat)==changed[(int)stat],"server allocation not reconciled");
                Check(w.Attributes!.MinDamage==101 && !w.StatSpendUnconfirmed && w.StatSpendStatus==(batch?"Attributes increased.":new[]{"Power increased.","Defense increased.","Accuracy increased.","Dexterity increased.","Vitality increased.","Aura increased."}[(int)stat]),"derived stats/status not refreshed");
                Check(w.CanSpendStatPoint(stat) && sent==1 && sawPartial && (!delayed || sawTimeout),"training sequencing incomplete");
                if(throughController)
                {
                    controller.Tick(w,map);
                    using var reply=JsonDocument.Parse(replies[^1]);
                    Check(reply.RootElement.GetProperty("status").GetString()=="confirmed","controller did not confirm shared allocation");
                }
                done=true;stop.Cancel();
            },stop.Token);
        }
        catch(OperationCanceledException) when(done){}
        Check(done,"training fixture timed out");return checks;
    }
    private sealed class Peer:Stream
    {
        private readonly Channel<byte> input=Channel.CreateUnbounded<byte>();
        public Action<byte[]>? Written;
        public void Receive(byte[] bytes){foreach(var b in bytes)input.Writer.TryWrite(b);}
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default)
        {if(buffer.IsEmpty)return 0;var value=await input.Reader.ReadAsync(token);buffer.Span[0]=value;return 1;}
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer,CancellationToken token=default)
        {token.ThrowIfCancellationRequested();Written?.Invoke(buffer.ToArray());return ValueTask.CompletedTask;}
        public override bool CanRead=>true;public override bool CanWrite=>true;public override bool CanSeek=>false;
        public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override void Flush(){}public override int Read(byte[] b,int o,int c)=>throw new NotSupportedException();
        public override void Write(byte[] b,int o,int c)=>throw new NotSupportedException();public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long v)=>throw new NotSupportedException();
    }
}
