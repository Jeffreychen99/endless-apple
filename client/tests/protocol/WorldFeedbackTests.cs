using Endless.Apple.Protocol;
using Endless.Apple.World;
using Endless.Apple.iOS;
internal static class WorldFeedbackTests
{
    public static int Run(string root)
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception("World feedback: "+why);checks++;}
        var items=ItemCatalog.Load(root);var mine=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00368.emf")));
        var ore=mine.Resources.First();var known=WorldResourceInspection.Describe(ore,items,1);
        Check(ore.ItemId>0 && known.Name.Contains("Grimite",StringComparison.OrdinalIgnoreCase),"original map resource reward ID resolves its catalog name");
        Check(known.Availability==$"Reported: 1/{ore.Capacity}","reported count includes original capacity");
        Check(WorldResourceInspection.Describe(ore,items,null).Availability=="Availability unknown","missing count is never default zero");
        Check(WorldResourceInspection.Describe(ore,items,0).Availability.StartsWith("Reported: 0/"),"reported initial zero is not a depletion assertion");
        Check(WorldResourceInspection.Describe(new(0,1,1,5),items,null).Name=="Wood node","unknown catalog identity gets a truthful generic type");
        Check(WorldDestinationFeedback.Resolve((5,6),(8,9),(1,2),new(1,2))==(8,9),"new route replaces old goal");
        Check(WorldDestinationFeedback.Resolve((5,6),null,(5,6),new(4.8,6))==(5,6),"final confirmed step retains marker while artwork is moving");
        Check(WorldDestinationFeedback.Resolve((5,6),null,(5,6),new(5,6))is null,"arrival clears marker after visible settlement");
        Check(WorldDestinationFeedback.Resolve((5,6),null,(4,6),new(4,6))is null,"canceled/failed route does not leave a stale goal");
        var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00018.emf")));
        var actor=new WorldActor(42,"Fixture",22,6,0,0,0,1,0,100,100,new int[9]);
        var tapIntent=new WorldInteractionIntent();var standRequests=0;
        foreach(var chair in new[]{false,true})
        {
            tapIntent.RouteTarget=(8,8);tapIntent.LastRoutePosition=(2,2);tapIntent.RouteDeadline=3000;
            tapIntent.Approach=new(new(WorldObjectKind.Water,0,3,3,0),2,2,0);
            Check(tapIntent.StandForGroundTap(actor with {Sitting=true,ChairSitting=chair},()=>standRequests++),"ground and chair seating consume the first ground tap");
            Check(tapIntent.RouteTarget is null && tapIntent.Approach is null && tapIntent.RouteDeadline==0,"standing does not queue or retain a walk/approach");
        }
        Check(standRequests==2,"each seated tap requests posture only");
        Check(!tapIntent.StandForGroundTap(actor,()=>standRequests++),"a confirmed standing player's next tap proceeds to normal routing");
        Check(standRequests==2,"standing ground tap does not request another posture change");
        var npc=new WorldNpc(17,2,23,6,0);var highlight=new WorldSpellHighlight(true,17,"Goat",2);
        var navigationState=new RechargedWorldState(42);
        var appearance=Enumerable.Repeat((byte)1,52).ToArray();
        EoWire.Number(42,2).CopyTo(appearance,0);EoWire.Number(4,1).CopyTo(appearance,2);EoWire.Number(5,1).CopyTo(appearance,3);
        navigationState.Apply([13,224,65,255,..appearance,255]);
        var navigationMap=map with {Width=10,Height=10,TileTypes=new Dictionary<(int,int),int>{[(5,5)]=64},RestrictedTiles=new HashSet<(int,int)>()};
        var intent=new WorldInteractionIntent();var cleared=0;var refreshed=0;var notices=0;var fillAllowed=false;
        var plant=new MapResource(0,4,4,1);
        intent.Approach=new(new(WorldObjectKind.Resource,0,4,4,navigationState.SceneRevision),4,5,0);
        var retainedApproach=intent.Approach;
        Check(intent.KeepsResourceInteraction(navigationState,plant) && ReferenceEquals(retainedApproach,intent.Approach),"repeated plant tap preserves original approach and deadline");
        Check(!intent.KeepsResourceInteraction(navigationState,plant with {Id=1}),"different plant replaces approach");
        intent.Approach=null;
        navigationState.Harvest.BeginCollection(0,actor,navigationState.SceneRevision,0);
        navigationState.Harvest.Apply([21,237,..EoWire.Number(77,4),..EoWire.Number(0,1)],1000);
        Check(intent.KeepsResourceInteraction(navigationState,plant),"repeated plant tap retains pending server challenge after approach clears");
        Check(!intent.KeepsResourceInteraction(navigationState,plant with {Id=1}),"another plant can cancel current harvest");
        Check(navigationState.Harvest.TakeDue(actor,navigationState.SceneRevision,3000)==(77,0),"repeated selection preserves original completion timing");
        navigationState.Harvest.Cancel();
        Check(!intent.KeepsResourceInteraction(navigationState,plant),"completed or canceled attempt permits a new plant selection");
        navigationState.Harvest.Begin(0,actor,navigationState.SceneRevision,0);
        Check(intent.KeepsResourceInteraction(navigationState,plant),"repeated tool-node selection also preserves its pending swing");
        navigationState.Harvest.BeginCollection(0,actor,navigationState.SceneRevision+1,0);
        Check(!intent.KeepsResourceInteraction(navigationState,plant),"resource ID reused in another scene cannot preserve an old harvest");
        navigationState.Harvest.Cancel();
        var navigation=new WorldNavigationController(navigationState,intent,()=>navigationMap,items,
            new((_,_,_,_,_)=>false,(_,_)=>false,(_,_)=>fillAllowed,()=>cleared++,()=>refreshed++,_=>notices++));
        intent.Approach=new(new(WorldObjectKind.Water,0,5,5,navigationState.SceneRevision),4,5,0);
        Check(navigation.Tick(0) && intent.Approach is not null && refreshed==0,"rejected interaction retains its bounded approach without claiming success");
        var step=RechargedWorldState.LocalStepMilliseconds;
        fillAllowed=true;navigation.Tick(step);
        Check(intent.Approach is null && cleared==1 && refreshed==1,"accepted interaction clears only its destination and refreshes transfers once");
        navigation.Tick(2*step);Check(refreshed==1,"completed interaction cannot be replayed by later navigation ticks");
        intent.Approach=new(new(WorldObjectKind.Water,0,5,5,navigationState.SceneRevision+1),4,5,2*step);
        navigation.Tick(2*step);Check(intent.Approach is null && notices==1,"old-scene approach is canceled before dispatch");
        intent.RouteTarget=(8,8);intent.LastRoutePosition=(4,5);intent.RouteDeadline=750;intent.NextRouteStep=750;
        Check(!navigation.Tick(750) && intent.RouteTarget is null && cleared==3,"stationary route expires and clears the marker at its progress deadline");
        intent.RouteTarget=(8,8);intent.LastRoutePosition=null;intent.NextRouteStep=1000;
        Check(navigation.Tick(1000) && intent.RouteTarget is null,"unreachable route ends immediately instead of retaining a navigation loop");
        var renderer=new WorldFrameRenderer(root,new(root));
        WorldFrameInput Input(WorldNpc[] npcs,WorldSpellHighlight? target)=>new(map,1,0,320,480,1,[actor],npcs,[],new HashSet<(int,int)>(),null,[],[],[],42,false,null,null,null,true,0){SpellHighlight=target};
        var raster=new Raster(320,480,new byte[320*480*4]);var picking=new WorldPicking();
        var first=renderer.Render(Input([npc],highlight),raster,picking,0);
        Check(first.SpellTargetPosition==new ScenePosition(23,6),"highlight resolves requested NPC identity");
        var moved=npc with {X=24};renderer.Render(Input([moved],highlight),raster,picking,1);
        var mid=renderer.Render(Input([moved],highlight),raster,picking,1.125);
        Check(mid.SpellTargetPosition is {} pos && pos.X>23 && pos.X<24 && pos.Y==6,"highlight follows the actual interpolated actor position");
        Check(renderer.Render(Input([],highlight),raster,picking,2).SpellTargetPosition is null,"removed target has no retained marker");
        Check(renderer.Render(Input([npc with {DefinitionId=3}],highlight),raster,picking,3).SpellTargetPosition is null,"reused NPC instance with another definition cannot receive marker");
        var player=renderer.Render(Input([],new(false,42,"Fixture")),raster,picking,4);
        Check(player.SpellTargetPosition==player.PlayerPosition,"player highlight shares the camera/presentation position");
        Check(renderer.Render(Input([],new(false,42,"Wrong name")),raster,picking,5).SpellTargetPosition is null,"player identity mismatch is hidden");
        foreach(var scale in new[]{.5,1.0,2.0})
        {
            var normal=new WorldCamera(10,20,320,480);var framed=WorldTargetFraming.Frame(normal,new(15,22),scale,.25);
            var point=new WorldView(framed,scale).Project(15,22);
            Check(Math.Abs(point.X-160)<.001 && Math.Abs(point.Y-120)<.001,"temporary review camera places the target in the unobscured upper viewport at every zoom");
            Check(normal.X==10 && normal.Y==20,"framing cannot mutate retained camera state");
        }
        var talking=Input([],null) with {Actors=[actor with {Speech=new("First speech",10000)}],PresentationMilliseconds=10000};
        var spoken=renderer.Render(talking,raster,picking,6);
        Check(spoken.Speech.Count==1,"speech fixture has a visible original placement");
        var retained=spoken.Speech[0];
        Check(ReferenceEquals(spoken.Speech,renderer.Render(talking,raster,picking,6).Speech),"unchanged speech shares a stable read-only snapshot");
        var changedSpeech=renderer.Render(talking with {Actors=[actor with {Speech=new("Second speech",10000)}]},raster,picking,6);
        Check(!ReferenceEquals(spoken.Speech,changedSpeech.Speech) && spoken.Speech[0]==retained,"later speech cannot mutate a retained frame's placements");
        var rejectedWrite=false;
        try{((IList<WorldSpeechPlacement>)spoken.Speech)[0]=default;}catch(NotSupportedException){rejectedWrite=true;}
        Check(rejectedWrite,"published nonempty speech cannot be mutated by a consumer");
        var impact=Input([],null) with {NpcImpactUntil=10040,PresentationMilliseconds=10000};
        var bumped=renderer.Render(impact,raster,picking,6);
        var settled=renderer.Render(impact with {PresentationMilliseconds=10040},raster,picking,6);
        var beforeImpact=bumped.Camera.Project(actor.X,actor.Y);
        var afterImpact=settled.Camera.Project(actor.X,actor.Y);
        Check(beforeImpact==(afterImpact.X,afterImpact.Y+5) && bumped.PlayerPosition==settled.PlayerPosition,
            "impact shifts the viewport down five native pixels without changing world position");
        var desktopArt=new WorldArtwork(root){DesktopEnvironmentEffects=true};
        var tinka=Enumerable.Range(1,desktopArt.Npcs.Count).First(id=>desktopArt.Npcs.Name(id)=="Tinka");
        var shade=Enumerable.Range(1,desktopArt.Npcs.Count).First(id=>desktopArt.Npcs.Name(id)=="Bank Shade");
        Check(desktopArt.Npcs.VisibilityMode(tinka)==2 && desktopArt.Npcs.VisibilityMode(shade)==3,
            "retained NPC table carries the original visibility modes");
        var nearbyNpc=npc with {DefinitionId=tinka,X=actor.X+2,Y=actor.Y};
        var distantNpc=nearbyNpc with {X=actor.X+3};
        Check(WorldNpcVisibility.Opacity(nearbyNpc,2,actor,10000)==255 &&
            WorldNpcVisibility.Opacity(distantNpc,2,actor,10000)==0,"nearby-only NPC becomes visible at two Manhattan tiles");
        var farShade=npc with {DefinitionId=shade,X=actor.X+10,Y=actor.Y};
        Check(WorldNpcVisibility.Opacity(farShade,3,actor,10000) is 57 or 76 &&
            WorldNpcVisibility.Opacity(farShade,3,actor,10000)==WorldNpcVisibility.Opacity(farShade,3,actor,10099),
            "shade falloff floors at 30 percent and its flicker stays stable within a tick");
        var invisible=WorldRenderer.Render(map,root,[actor],new WorldCamera(actor.X,actor.Y,320,480),desktopArt,[distantNpc],
            presentationMilliseconds:10000,localPlayerId:actor.Id);
        var baseline=WorldRenderer.Render(map,root,[actor],new WorldCamera(actor.X,actor.Y,320,480),desktopArt,[],
            presentationMilliseconds:10000,localPlayerId:actor.Id);
        var visible=WorldRenderer.Render(map,root,[actor],new WorldCamera(actor.X,actor.Y,320,480),desktopArt,[nearbyNpc],
            presentationMilliseconds:10000,localPlayerId:actor.Id);
        Check(invisible.Rgba.SequenceEqual(baseline.Rgba) && !visible.Rgba.SequenceEqual(baseline.Rgba),
            "native scene draws the real NPC sprite only when it enters range");
        desktopArt.DesktopLifeEffects=true;
        var hiddenAppearance=Enumerable.Repeat((byte)1,52).ToArray();
        hiddenAppearance[10]=65;
        Check(WorldActor.ParseAppearance([13,224,.."Invisible"u8.ToArray(),255,..hiddenAppearance,255]).Single() is {Invisible:true,Downed:false},
            "appearance bit 6 is distinct from the downed and fishing flags");
        var hidden=actor with {Id=actor.Id+1,Name="Fixture Admin",X=actor.X+1,Invisible=true};
        var desktopFrame=Input([],null) with {Actors=[actor,hidden],PresentationMilliseconds=10000};
        var desktopRenderer=new WorldFrameRenderer(root,desktopArt);
        desktopRenderer.Render(desktopFrame,raster,picking,6);
        var ordinary=raster.Rgba.ToArray();
        desktopRenderer.Render(desktopFrame with {Actors=[actor]},raster,picking,6);
        Check(ordinary.SequenceEqual(raster.Rgba),"ordinary viewers do not draw a hidden remote player");
        desktopRenderer.Render(desktopFrame with {ViewerAdministrativeRank=4},raster,picking,6);
        Check(!ordinary.SequenceEqual(raster.Rgba) && hidden.VisibleTo(hidden.Id,0),"the owner and authorized viewers retain a translucent body");
        var remote=hidden with {Invisible=false};
        var remoteHighlight=new WorldSpellHighlight(false,remote.Id,remote.Name);
        var beforeCorrection=desktopFrame with {Actors=[actor,remote],SpellHighlight=remoteHighlight};
        desktopRenderer.Render(beforeCorrection,raster,picking,7);
        var correction=desktopRenderer.Render(beforeCorrection with
            {Actors=[actor,remote with {X=remote.X+1,PositionRevision=1}]},raster,picking,7.1);
        Check(correction.SpellTargetPosition==new ScenePosition(remote.X+1,remote.Y),
            "an adjacent authoritative reposition snaps the remote body immediately");
        var ordinaryMove=desktopRenderer.Render(beforeCorrection with
            {Actors=[actor,remote with {X=remote.X+2,PositionRevision=1}]},raster,picking,7.3);
        Check(ordinaryMove.SpellTargetPosition==correction.SpellTargetPosition,
            "the consumed correction does not suppress interpolation of a later step");
        var cadence=new WorldFrameCadence(_=>0);cadence.SetMapInterval(map,int.MaxValue);
        var idle=Input([],null);cadence.ShouldRender(idle,0);cadence.ShouldRender(idle,1000);
        Check(cadence.ShouldRender(idle with {SpellHighlight=new(false,42,"Fixture")},1001),"new target selection wakes a settled frame immediately");
        var impactCadence=new WorldFrameCadence(_=>0);
        impactCadence.SetMapInterval(map,int.MaxValue);
        impactCadence.ShouldRender(impact,10000);
        Check(impactCadence.ShouldRender(impact,10040),"impact expiry schedules a clearing frame in a static viewport");
        return checks;
    }
}
