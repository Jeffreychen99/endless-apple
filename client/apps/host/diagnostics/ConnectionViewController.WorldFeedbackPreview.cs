#if DEBUG
using Endless.Apple.Protocol;
using Endless.Apple.World;
using Foundation;
using UIKit;
namespace Endless.Apple.iOS;
public sealed partial class ConnectionViewController
{
    // Synthetic UI fixtures, with current assets and the production frame/feedback owners.
    private async void ShowWorldFeedbackPreview()
    {
        var args=NSProcessInfo.ProcessInfo.Arguments;var root=ClientBundle.WorldAssets;
        var map=WorldMapCache.LoadBundled(root,368);
        var node=map.Resources.FirstOrDefault() ?? new MapResource(0,map.Width/2,map.Height/2,0){Capacity=1};var assets=ClientAssets.For(root).Store;var art=new WorldArtwork(root,assets:assets);
        var actor=new WorldActor(42,"Preview",node.X+1,node.Y,0,0,0,1,0,100,100,new int[9]){Tp=0,MaxTp=100};
        var friend=actor with {Id=43,Name="Friend",X=node.X+2,Y=node.Y+1};
        WorldActor[] actors=[actor,friend];
        var goat=Enumerable.Range(1,art.Npcs.Count).First(id=>art.Npcs.Name(id)=="Goat");
        WorldNpc[] npcs=[new(17,goat,node.X,node.Y+1,0)];
        var worker=new WorldFrameRenderer(root,art);var clock=System.Diagnostics.Stopwatch.StartNew();
        using var stop=new CancellationTokenSource();
        using var awake=args.Contains("--auto-vitals-profile")?new ScreenAwakeLease():null;
        hud=new GameHudView(root,_=>{},()=>stop.Cancel()){Frame=View!.Bounds,AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight};
        var current=hud;View.AddSubview(current);
        if(args.Contains("--verify-feature-bindings"))
        {
            current.VerifyFeatureBindings(map,assets.Classes,assets.Npcs);current.Dispose();current.RemoveFromSuperview();hud=null;
            status.Hidden=false;status.AccessibilityIdentifier="feature-bindings-result";status.Text="Feature bindings passed";ClientAssets.Release(root);return;
        }
        if(args.Contains("--verify-hud-teardown"))
        {
            current.VerifyTeardownWithActiveSkill();current.RemoveFromSuperview();hud=null;
            status.Hidden=false;status.AccessibilityIdentifier="teardown-result";status.Text="Active skill teardown passed";ClientAssets.Release(root);return;
        }
        if(args.Contains("--verify-action-refresh"))current.VerifyStableActionRefresh();
        if(args.Contains("--verify-speech-cache")){current.VerifySpeechCacheChurn();current.SetVitalsPreviewDiagnostics("Speech cache churn passed");}current.Update(actor,true);current.UpdatePlayers(actors);
        var amounts=new Dictionary<int,int>();var resourceStep=0;var recoveryStep=0;var uses=0;var dirtyUntil=0L;var dirty=true;
        using var vitalsProfiler=args.Contains("--hud-profile")?new VitalsPresentationProfiler():null;
        var vitalsMode=args.Contains("--feedback-vitals");var vitalsStep=0;
        var targetMode=args.Contains("--feedback-target");var quickMode=args.Contains("--feedback-quick-cast");var recoveryMode=args.Contains("--feedback-recovery");var visibilityMode=args.Contains("--feedback-visibility");var distanceMode=args.Contains("--feedback-distance");
        var roster=new WorldSkills(targetMode?[new(228,0),new(270,0)]:[new(1,0)],Environment.TickCount64);
        int Cost(int id)=>assets.Skills.Find(id)?.TpCost??0;
        bool Allowed(int id)=>roster.Entries.FirstOrDefault(s=>s.Id==id) is {} entry && roster.Remaining(entry,Environment.TickCount64)==0 && (!quickMode || actor.Tp>=Cost(id));
        void Refresh()
        {
            current.UpdateSkills(roster,false,null,Allowed);current.Update(actor,true);current.UpdatePlayers(actors);
            current.UpdateOverview(map,npcs,amounts);dirty=true;
        }
        current.SkillUnavailableReason=id=>quickMode && actor.Tp<Cost(id)?$"Requires {Cost(id)} TP":null;
        current.SkillResourceRestriction=current.SkillUnavailableReason;
        current.ChooseNpcSkillTargets=id=>id==228?[new(17,goat,"Goat",npcs[0].X,npcs[0].Y,1,1)]:[];
        current.CanUseNpcSkill=(id,target)=>id==228 && target.NpcId==17;
        current.ChoosePlayerSkillTargets=id=>id==270?[new(43,"Friend",1,1)]:[];
        current.CanUsePlayerSkill=(id,target)=>id==270 && target.PlayerId==43;
        current.SkillRequested+=id=>
        {
            uses++;roster=new([new(id,8)],Environment.TickCount64);Refresh();
        };
        current.SkillsRequested+=Refresh;
        current.WorldTapped+=(x,y)=>current.InspectResource(map,node,amounts.TryGetValue(node.Id,out var amount)?amount:null);
        void SampleVitals(bool verifyDuplicates=true)
        {
                var hp=new[]{75,25,0,100}[vitalsStep++%4];
                actor=actor with {Hp=hp,Tp=hp,Stamina=hp,MaxStamina=100};
                current.LayoutIfNeeded();var layouts=current.HudLayoutPasses;
                vitalsProfiler?.PacketDecoded(0,0,0);
                var started=System.Diagnostics.Stopwatch.GetTimestamp();var changed=current.UpdateVitals(actor);vitalsProfiler?.Presented(changed);
                var elapsed=System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                var duplicates=0;if(verifyDuplicates)for(var i=0;i<100;i++)if(current.UpdateVitals(actor))duplicates++;
                current.LayoutIfNeeded();
                current.SetVitalsPreviewDiagnostics($"Vitals {hp} · duplicate updates {duplicates} · root layouts {current.HudLayoutPasses-layouts} · decode-to-fill {elapsed:F3} ms");
        }
        if(vitalsMode)current.SitRequested+=_=>SampleVitals();
        current.AttackRequested+=()=>
        {
            if(visibilityMode){resourceStep++;current.UpdateEntityVisibility(resourceStep%2==1?"Updating nearby entities…":null);}
            else if(recoveryMode){recoveryStep++;current.UpdateRecovery(false,recoveryStep%2==1?WorldRecoveryRequirement.None:WorldRecoveryRequirement.PositionRefresh);}
            else if(quickMode){actor=actor with {Tp=100};actors=[actor,friend];}
            else{resourceStep++;amounts[node.Id]=resourceStep%2==1?0:1;}
            Refresh();
        };
        current.ViewportChanged+=()=>{dirty=true;};
        Refresh();
        if(args.Contains("--feedback-harvest"))
        {
            var harvesting=new RechargedWorldState(actor.Id);
            harvesting.Harvest.BeginCollection(node.Id,actor,0,0);
            if(!args.Contains("--harvest-waiting"))
                harvesting.Harvest.Apply([21,237,..EoWire.Number(77,4),..EoWire.Number(node.Id,1)],0);
            if(args.Contains("--harvest-confirming"))harvesting.Harvest.TakeDue(actor,0,2000);
            current.UpdatePickupMessage(harvesting);
        }
        if(targetMode || quickMode)current.ShowSkills();
        if(recoveryMode)current.UpdateRecovery(true,WorldRecoveryRequirement.None);
        if(visibilityMode){current.UpdateRecovery(true,WorldRecoveryRequirement.None);current.UpdateEntityVisibility("Unseen attacker—refreshing…",urgent:true);}
        var verifyNotice=args.Contains("--verify-entity-notice-grace");
        if(verifyNotice)await current.VerifyEntityNoticeGraceAsync();
        var automaticTiming=args.Contains("--auto-vitals-profile");var automaticSamples=0;var nextSample=2000L;
        var priorSize=default(CoreGraphics.CGSize);WorldSpellHighlight? priorTarget=null;long movedAt=0;
        try
        {
            while(!stop.IsCancellationRequested)
            {
                if(automaticTiming && sceneActive && clock.ElapsedMilliseconds>=nextSample && automaticSamples<20)
                {SampleVitals(false);automaticSamples++;nextSample=clock.ElapsedMilliseconds+250;}
                var size=current.RenderSize;
                if(priorTarget!=current.SpellHighlight)
                {priorTarget=current.SpellHighlight;if(priorTarget is not null){movedAt=clock.ElapsedMilliseconds+1500;if(args.Contains("--verify-target-refresh"))current.VerifyTargetRefresh();}dirty=true;}
                if(targetMode && movedAt>0 && clock.ElapsedMilliseconds>=movedAt)
                {npcs=[npcs[0] with {Y=npcs[0].Y+1}];friend=friend with {Y=friend.Y+1};actors=[actor,friend];movedAt=0;dirtyUntil=clock.ElapsedMilliseconds+800;Refresh();}
                if(sceneActive && (dirty || clock.ElapsedMilliseconds<dirtyUntil || priorSize!=new CoreGraphics.CGSize(size.Width,size.Height)))
                {
                    var scale=distanceMode ? .35 : current.RenderScale;
                    var input=new WorldFrameInput(map,1,0,size.Width,size.Height,scale,actors,npcs,[],new HashSet<(int,int)>(),null,[],[],[],42,false,null,null,null,true,0){EntityCoverage=distanceMode?new WorldEntityCoverage(actor.X,actor.Y,WorldEntityCoverage.CurrentServerNpcRadius):null,SpellHighlight=current.SpellHighlight,SpellTargetViewportY=current.SpellTargetViewportY};
                    var image=new Raster(size.Width,size.Height,new byte[size.Width*size.Height*4]);
                    var output=worker.Render(input,image,new WorldPicking(),clock.Elapsed.TotalSeconds);
                    var old=current.World.Image;current.World.Image=NativeWorldImage.Create(image);old?.Dispose();
                    current.PresentCamera(output.Camera,map,scale,actors.Length,npcs.Length);
                    current.PresentWorldFeedback(output,input,targetMode?null:(node.X+4,node.Y));
                    current.World.AccessibilityValue=$"Offline feedback · casts {uses}"+(verifyNotice?" · notice grace passed":"")+(distanceMode && output.DistantEntitiesMayBeHidden?" · distant entity warning":"");
                    priorSize=new(size.Width,size.Height);dirty=false;
                }
                if(vitalsProfiler is not null)current.World.AccessibilityValue=$"HUD latency samples {vitalsProfiler.CompletedSamples}";
                if(automaticTiming && vitalsProfiler?.CompletedSamples>=20)awake?.Dispose();
                await Task.Delay(33,stop.Token);
            }
        }
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        finally{current.RemoveFromSuperview();current.Dispose();if(ReferenceEquals(hud,current))hud=null;ClientAssets.Release(root);}
    }
}
#endif
