using Endless.Apple.Protocol;

internal static class FishingRecoveryTests
{
    internal static async Task<int> RunAsync()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        static byte[] N(int n,int width=1)=>EoWire.Number(n,width);
        var clock=new ManualTimeProvider();
        var world=new RechargedWorldState(42,timeProvider:clock){FishingRodEquipped=_=>true,FishingTile=(_,_)=>true,
            SkillUseDefinition=id=>id==11?new(WorldSkillUseMode.Fishing,0):null};
        using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        void Send(byte action,byte family,byte[] body)
        {var ids=RechargedIdentifiers0459.Outgoing(action,family);peer.Receive(EoWire.Frame(RechargedSession.Transform([ids.Action,ids.Family,..body],6,true)));}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        byte[] appearance=[13,224,.."Preview"u8.ToArray(),255,..actor,255];
        Send(13,224,appearance[2..]);Send(241,103,[..N(11,2),..N(0,2),..N(1,2),..N(0,2)]);
        Send(5,30,[3,4,1,254,254,1,254,254,1,255]);
        var dispatched=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var writes=0;var requested=false;var done=false;
        peer.Written=frame=>{var p=RechargedSession.Transform(frame.AsSpan(2),9,false);if(p[0]==1 && p[1]==62){writes++;dispatched.TrySetResult();}};
        void Update(RechargedWorldState state)
        {
            if(!state.Entered || state.Player is null || state.Skills is null)return;
            if(!requested){requested=true;Check(state.RequestSkill(11),"timeout fixture queues one fishing start");return;}
            if(state.FishingPending || writes==0)return;
            Check(state.FishingStatus?.Contains("unconfirmed")==true && !state.RequestSkill(11),"expired write is uncertain and is never automatically replayed");
            Check(state.Apply([27,4,..N(0)]),"authoritative refresh clears the stale action");
            state.Apply(appearance);
            Check(state.Player is {Fishing:null} && state.FishingStatus is null && state.RequestSkill(11),"fresh own appearance permits a new explicit start");
            done=true;stop.Cancel();
        }
        var running=world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Update,stop.Token,tick:Update);
        await dispatched.Task.WaitAsync(stop.Token);clock.AdvanceTo(9900);await clock.WaitForTimerDueAsync(10000,stop.Token);
        clock.AdvanceTo(9999);Check(world.FishingPending && writes==1,"deadline does not expire early");clock.AdvanceTo(10000);
        try{await running;}catch(OperationCanceledException)when(done){}
        Check(done && writes==1,"no implicit repeat after timeout or refresh");return checks;
    }
}
