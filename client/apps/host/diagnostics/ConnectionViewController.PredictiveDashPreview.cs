#if DEBUG
using Endless.Apple.Protocol;
using Endless.Apple.Testing;
using Endless.Apple.World;
using UIKit;
namespace Endless.Apple.iOS;
public sealed partial class ConnectionViewController
{
    private sealed class DashPreviewClock:TimeProvider {public override long GetTimestamp()=>0;}
    // A real session/renderer with a held synthetic reply. No socket or credentials.
    private async void ShowPredictiveDashPreview()
    {
        var root=ClientBundle.WorldAssets;var assets=ClientAssets.For(root).Store;
        var map=WorldMapCache.LoadBundled(root,18);
        using var lifetime=new CancellationTokenSource();cancellation=lifetime;
        using var peer=new OfflineSessionPeer();await using var receive=new WorldReceivePumpStream(peer,lifetime.Token);
        var session=OfflineSessionFixture.Session(RechargedWireVersion.Current0458);
        // Freeze only the synthetic response clock so XCTest can inspect a held reply
        // without racing the production7s timeout; rendering retains its real clock.
        var state=new RechargedWorldState(42,timeProvider:new DashPreviewClock()){DashCanStep=(_,_,_,_)=>true,SkillUseDefinition=_=>new(WorldSkillUseMode.Dash,0){DashDistance=2,CooldownMilliseconds=2000}};
        var current=new GameHudView(root,_=>{},()=>lifetime.Cancel()){Frame=View!.Bounds,AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight};
        hud=current;View.AddSubview(current);using var frames=new WorldFramePresenter(current);
        await using var presentation=new WorldSessionPresentation(new(root,new WorldArtwork(root,assets:assets)),assets.Npcs.IdleStyle,
            _=>sceneActive && !lifetime.IsCancellationRequested,(input,frame,buffer,picking)=>
            {
                frames.Present(input,frame,buffer,picking,null);
                var visible=input.Actors.FirstOrDefault(a=>a.Id==42);
                current.World.AccessibilityValue=state.DashOutcome==WorldActionOutcome.Confirmed?"Confirmed; original Dash clock retained"
                    :state.DashPending && state.PredictedDashPlayer is not null?$"Awaiting reply; server {state.Player?.X},{state.Player?.Y}; visual {visible?.X},{visible?.Y}":"Preparing offline Dash";
            },lifetime.Token);
        // Verified current0458 raw fixtures; no access to runtime identifier internals.
        void Send(byte[] body,int key=6)=>peer.Send(body,key);
        var sent=false;var requested=false;long? began=null;var confirmed=false;
        void Queue()
        {
            var snapshot=presentation.Snapshots.Capture(state,map);var size=current.RenderSize;
            presentation.Queue(new(map,state.SceneRevision,0,size.Width,size.Height,current.RenderScale,snapshot.Actors,snapshot.Npcs,[],snapshot.Doors,null,[],[],[],42,false,null,(23,6),null,false,0));
        }
        peer.PacketWritten=body=>{if(body[0]==20 && body[1]==31){sent=true;began=state.PredictedDashPlayer?.DashPresentation?.StartedMilliseconds;}};
        current.AttackRequested+=()=>
        {
            if(!sent || confirmed)return;
            Send([2,31,..EoWire.Number(24,1),..EoWire.Number(6,1),..EoWire.Number(0,1)],20);
        };
        void Changed(RechargedWorldState world)
        {
            if(!requested && world.Entered && world.Skills is not null){requested=true;if(!world.RequestSkill(6))throw new InvalidOperationException("Offline Dash fixture was not ready.");}
            if(world.Player?.X==24)
            {if(world.Player.DashPresentation?.StartedMilliseconds!=began)throw new InvalidOperationException("Dash confirmation replayed its animation.");confirmed=true;}
            current.Update(world.Player,world.Entered);Queue();
        }
        OfflineSessionFixture.SendCurrent(peer,OfflineSessionFixture.PlayerPacket(22,6,direction:3),6);
        OfflineSessionFixture.SendCurrent(peer,OfflineSessionFixture.EntryPacket(),6);
        OfflineSessionFixture.SendCurrent(peer,OfflineSessionFixture.SkillsPacket(6),20);
        var animation=Animate();
        try{await state.RunAsync(receive,session,new RechargedWelcome(1,18,0,0,164){SessionId=42},Changed,lifetime.Token);}
        catch(OperationCanceledException)when(lifetime.IsCancellationRequested){}
        finally{lifetime.Cancel();await animation;await presentation.DisposeAsync();current.RemoveFromSuperview();current.Dispose();if(ReferenceEquals(hud,current))hud=null;}
        async Task Animate()
        {
            try{while(!lifetime.IsCancellationRequested){if(sent && sceneActive)Queue();await Task.Delay(33,lifetime.Token);}}
            catch(OperationCanceledException)when(lifetime.IsCancellationRequested){}
        }
    }
}
#endif
