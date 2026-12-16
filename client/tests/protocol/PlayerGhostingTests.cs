using Endless.Apple.Protocol;
using System.Threading.Channels;

internal static class PlayerGhostingTests
{
    public static async Task<int> RunAsync()
    {
        var checks=0;
        void Check(bool ok,string why){if(!ok)throw new Exception("Ghosting: "+why);checks++;}
        var hold=new PlayerGhosting();
        for(var time=0;time<5000;time+=250)Check(!hold.Push(1,0,0,43,1,0,3,time),"hold never completes early");
        Check(hold.Push(1,0,0,43,1,0,3,5000),"continuous push completes");
        Check(!hold.Push(1,0,0,44,1,0,3,5250),"replacement player restarts wait");
        Check(!hold.Push(2,0,0,44,1,0,3,5500),"scene change restarts wait");
        Check(!hold.Push(2,0,0,44,1,0,3,6500),"paused input restarts wait");
        hold.Clear();Check(!hold.Push(2,0,0,44,1,0,3,6750),"release cancels accumulated hold");
        foreach(var mode in new[]{"success","stacked","auto","npc","wall","release","legacy"})checks+=await Session(mode);
        return checks+await DesktopSession();
    }
    private static async Task<int> Session(string mode)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Ghosting "+mode+": "+why);checks++;}
        var clock=new ManualTimeProvider();var state=new RechargedWorldState(42,timeProvider:clock){PredictLocalMovement=true};
        var version=mode=="legacy"?RechargedWireVersion.Legacy0457:RechargedWireVersion.Current0458;
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,version);
        using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var arrived=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var barriers=Channel.CreateUnbounded<bool>();
        var ghostWritten=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var ghosts=0;var ordinary=0;
        void Send(byte[] body)
        {
            if(version==RechargedWireVersion.Current0458){var ids=RechargedIdentifiers.Outgoing(body[0],body[1]);body[0]=ids.Action;body[1]=ids.Family;}
            peer.Receive(EoWire.Frame(RechargedSession.Transform(body,state.Entered?20:6,true)));
        }
        byte[] Actor(int id,int x)
        {
            var data=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(id,2).CopyTo(data,0);
            EoWire.Number(x,1).CopyTo(data,2);EoWire.Number(100,3).CopyTo(data,18);EoWire.Number(100,3).CopyTo(data,21);return data;
        }
        Send([13,224,.."Self"u8.ToArray(),255,..Actor(42,0),255,.."Blocker"u8.ToArray(),255,..Actor(43,1),255]);
        if(mode=="stacked")Send([13,224,.."Second"u8.ToArray(),255,..Actor(44,1),255]);
        if(mode=="npc")Send([13,220,..EoWire.Number(7,2),..EoWire.Number(1,2),2,1,1,255]);
        Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        peer.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            if(version==RechargedWireVersion.Current0458)RechargedIdentifiers.NormalizeIncoming(body);
            var ids=(body[0],body[1]);
            if(ids==(46,206))
            {
                ghosts++;ghostWritten.TrySetResult();Check(mode is "success" or "stacked" && clock.GetTimestamp()>=5000,"only eligible continuous manual input emits ghost packet");
                Check(body.AsSpan(3).SequenceEqual(new byte[]{4,2,1}),"current ghost request has exactly direction/x/y");
                Check(state.Player is {X:0,Y:0} && state.MovePending,"send does not change authoritative position");
                Check(!state.CanRequestMovement,"ghost step fences further prediction");
            }
            if(ids==(21,206))ordinary++;
            if(ids==(21,204) && body[3]==1)barriers.Writer.TryWrite(true);
        };
        var running=state.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},world=>
        {if(world.Entered)entered.TrySetResult();if(world.Player is {X:1})arrived.TrySetResult();},stop.Token,
            (x,y)=>x>=0&&y>=0&&x<5&&y<5&&(mode!="wall"||x!=1),canStep:(_,_,_,_)=>true,canPredictMovement:(_,_)=>true);
        try
        {
            await entered.Task.WaitAsync(stop.Token);
            for(var sample=0;sample<=20;sample++)
            {
                clock.AdvanceTo(sample*250);
                if(mode=="release" && sample==10)state.CancelMovementIntent();
                Check(mode=="auto"?state.RequestMove(3):state.RequestManualMove(3),"manual push admitted to normal writer");
                if(mode is "success" or "stacked" && sample==20)await ghostWritten.Task.WaitAsync(stop.Token);
                else
                {
                    Check(state.RequestFace(0),"ordered facing barrier admitted");
                    await barriers.Reader.ReadAsync(stop.Token);
                }
                if(sample<20)Check(ghosts==0,"no early ghost write");
            }
            Check(state.GhostingNoticeRevision==(mode is "success" or "stacked" or "release"?mode=="release"?2:1:0),"prompt is player-only and once per hold");
            Check(ordinary==0 && ghosts==(mode is "success" or "stacked"?1:0),"blocked destinations never receive ordinary walk or unauthorized ghost");
            if(mode is "success" or "stacked")
            {
                Send([2,206,2,1,1]);await arrived.Task.WaitAsync(stop.Token);
                Check(state.Player is {X:1,Y:0} && !state.MovePending,"normal server confirmation completes ghost movement");
            }
        }
        finally
        {
            stop.Cancel();try{await running;}catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        }
        return checks;
    }
    private static async Task<int> DesktopSession()
    {
        var checks=0;
        void Check(bool ok,string why){if(!ok)throw new Exception("Desktop ghost walk: "+why);checks++;}
        var mapMode=false;
        var clock=new ManualTimeProvider();
        var world=new RechargedWorldState(42,timeProvider:clock)
        {
            MapAllowsPlayerGhostWalk=()=>mapMode,
            MapRestrictsInvitationsInGhostMode=()=>true,
            WalkingNpcCollisionMode=id=>id is >=1 and <=3?id-1:null,
            WalkingNpcType=id=>id is >=1 and <=3?2:null
        };
        using var peer=new SyntheticPeerStream();
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(6));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        void Send(byte[] body)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(body,world.Entered?20:6,true)));
        var enter=RechargedIdentifiers0459.Outgoing(5,30);
        Send([enter.Action,enter.Family,3,4,1,254,254,1,254,254,1,255]);
        var ready=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ghostWrite=new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var moved=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        peer.Written=frame=>
        {
            var body=RechargedSession.Transform(frame.AsSpan(2),9,false);
            if(body[0]==46 && body[1]==34)ghostWrite.TrySetResult(body);
        };
        var running=world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},state=>
        {
            if(state.Entered)ready.TrySetResult();
            if(state.Player is {X:1})moved.TrySetResult();
        },stop.Token,(x,y)=>x is >=0 and <=8 && y is >=0 and <=8);
        try
        {
            await ready.Task.WaitAsync(stop.Token);
            var actor=Enumerable.Repeat((byte)1,52).ToArray();
            EoWire.Number(42,2).CopyTo(actor,0);
            EoWire.Number(100,3).CopyTo(actor,18);
            EoWire.Number(100,3).CopyTo(actor,21);
            var blocker=(byte[])actor.Clone();
            EoWire.Number(43,2).CopyTo(blocker,0);blocker[2]=2;
            world.Apply([13,224,.."Self"u8.ToArray(),255,..actor,255,.."Blocker"u8.ToArray(),255,..blocker,255]);
            void Npc(int id,int x)=>world.Apply([13,220,..EoWire.Number(id,2),..EoWire.Number(id,2),..EoWire.Number(x,1),1,1,255]);
            Npc(1,2);Npc(2,3);Npc(3,4);Npc(4,5);
            Check(world.IsWalkOccupied(1,0) && world.IsWalkOccupied(2,0),"default blocks players and ordinary creatures");
            Check(!world.IsWalkOccupied(3,0) && world.IsOccupied(3,0),"intrinsic NPC exception is walking-only");
            world.GhostableNpcs=true;
            Check(!world.IsWalkOccupied(2,0) && world.IsWalkOccupied(4,0) && world.IsWalkOccupied(5,0),
                "option admits ordinary creatures while retaining explicit and unknown blockers");
            world.GhostableNpcs=false;
            mapMode=true;
            Check(!world.IsWalkOccupied(1,0) && world.IsOccupied(1,0) && world.IsWalkOccupied(2,0),
                "map mode bypasses player collision only");
            Check(!world.MapInvitationsRestricted,"map ghost-walk defaults alone do not restrict invitations");
            mapMode=false;
            byte[] mode=[20,34,2];RechargedIdentifiers0459.NormalizeIncoming(mode);
            Check(world.Apply(mode) && !world.IsWalkOccupied(1,0),"server override enables player ghost movement");
            Check(!world.Apply(mode.AsSpan(0,2)) && !world.IsWalkOccupied(1,0),"truncated update retains the prior mode");
            Check(world.MapInvitationsRestricted &&
                !world.Apply([1,225,2,44,254,.."Blocker"u8.ToArray()]) &&
                !world.Apply([1,236,139,44,254,.."Blocker"u8.ToArray()]),
                "map restriction and runtime mode together suppress invitation prompts");
            Check(!world.Apply([mode[0],mode[1],255]) && world.MapInvitationsRestricted,"malformed mode cannot clear the restriction");
            Check(world.RequestMove(3),"ordinary route can request a step through the player");
            var packet=await ghostWrite.Task.WaitAsync(stop.Token);
            Check(packet.AsSpan(3).SequenceEqual(new byte[]{4,2,1}) && world.Player is {X:0,Y:0},
                "wire request contains only direction and coordinates and awaits server position");
            var confirmation=RechargedIdentifiers0459.Outgoing(2,206);
            Send([confirmation.Action,confirmation.Family,2,1,1]);
            await moved.Task.WaitAsync(stop.Token);
            Check(!world.MovePending,"confirmed step clears the movement fence");
            mode[2]=1;
            Check(world.Apply(mode) && world.IsWalkOccupied(1,0) && !world.MapInvitationsRestricted,"server clear restores collision and invitations");
        }
        finally
        {
            stop.Cancel();try{await running;}catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        }
        return checks;
    }
}
