#if DEBUG
using Endless.Apple.Protocol;
using Endless.Apple.World;
using Foundation;
using UIKit;

namespace Endless.Apple.iOS;

public sealed partial class ConnectionViewController
{
    // Production HUD/artwork/renderer and audio player, entirely offline.
    // Leave-world advances the frozen review state; terminating the app exits.
    private async void ShowPresentationPreview()
    {
        var root=ClientBundle.WorldAssets;
        WorldMap Map(int id)=>WorldMapCache.LoadBundled(root,id);
        var grove=Map(197);var smith=Map(35);var art=new WorldArtwork(root,assets:ClientAssets.For(root).Store);
        var node=grove.ResourceById(0)!;var stage=0;var extended=NSProcessInfo.ProcessInfo.Arguments.Contains("--extended-presentation-preview");var selectedEmote=1;string? emoteNotice=null;
        using var sounds=new SceneSoundPlayer(root);
        using var music=new MapMusicPlayer(root);if(extended)music.Update(Map(15));
        (int Stage,int Width,int Height,double Scale,long View)? presented=null;
        hud=new GameHudView(root,_=>{},()=>
        {
            emoteNotice=null;stage=(stage+1)%(extended?13:8);
            sounds.Play(stage switch {3=>new[]{13},4=>new[]{60},5=>new[]{91},6=>new[]{20,21},7=>new[]{24,32},_=>Array.Empty<int>()},WorldSoundBank.Client);
        }){Frame=View!.Bounds,AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight};
        var currentHud=hud;View.AddSubview(currentHud);
        currentHud.EmoteRequested+=kind=>{selectedEmote=kind;presented=null;emoteNotice="Selected emote: "+kind;currentHud.UpdateWorldMessage(emoteNotice);currentHud.SetNeedsLayout();};
        var labels=new[]{"Available resource","Depleted resource","Respawned resource","Chair sitting","Level-up and emotes","Item falling","Item landed","Gameplay sound cues","Facial expressions","Server ranged beams","Confirmed death","Original ghost skin","Respawn and arrival effect"};
        int Item(int type)=>Enumerable.Range(1,art.Items.Count).First(id=>art.Items.Find(id) is {Graphic:>0} item && item.Type==type);
        var gear=new[]{Item(14),Item(12),0,0,0,0,0,0,0};
        var gem=Enumerable.Range(1,art.Items.Count).First(id=>art.Items.Find(id)?.Name=="Old Choppy");
        try
        {
            while(ReferenceEquals(hud,currentHud))
            {
                if(sceneActive)
                {
                    var size=currentHud.RenderSize;var frame=(stage,size.Width,size.Height,currentHud.RenderScale,currentHud.MapViewRevision);
                    if(presented!=frame)
                    {
                        var map=stage<=2?grove:smith;var x=stage<=2?node.X-1:6;var y=stage<=2?node.Y+1:stage==3?8:9;
                        var actor=new WorldActor(1,"Preview",x,y,0,0,0,1,0,100,100,gear){Sitting=stage==3,ChairSitting=stage==3};
                        var now=Environment.TickCount64;
                        WorldActor[] actors=stage==4?[actor with {Emote=new(13,now-100)},actor with {Id=2,X=x-2,Emote=new(1,now-100)},actor with {Id=3,Y=y+2,Emote=new(7,now-100)}]:[actor];
                        if(stage==8)actors=Enumerable.Range(0,4).Select(i=>actor with {Id=i+1,X=x+i%2*2,Y=y+i/2*2,Gender=i/2,Direction=i%2==0?0:3,Emote=new(selectedEmote,now-150)}).ToArray();
                        if(stage==10)actors=[actor with {Hp=0,DeathStartedMilliseconds=now-300,AttackStartedMilliseconds=now-100}];
                        if(stage==11)actors=[actor with {Hp=0,Skin=7,DeathStartedMilliseconds=now-600}];
                        WorldRangedTrace[] traces=stage==9?[new(x-3,y,3,5,0,now-100),new(x-3,y+2,3,5,1,now-100),new(x-3,y+4,3,5,2,now-100)]:[];
                        WorldPlayerEffect[] playerFx=stage==12?[new(1,3,now-300,1000)]:[];
                        WorldGroundItem[] items=stage is 5 or 6?[new(7,gem,1,x-1,y){AppearedMilliseconds=now-(stage==5?100:500)}]:[];
                        var camera=new WorldCamera(x,y,size.Width,size.Height);
                        var resources=new Dictionary<int,int>{{node.Id,stage==1?0:3}};
                        var raster=WorldRenderer.Render(map,root,actors,camera,art,groundItems:items,scale:currentHud.RenderScale,resourceAmounts:resources,rangedTraces:traces,playerEffects:playerFx);
                        var old=currentHud.World.Image;currentHud.World.Image=NativeWorldImage.Create(raster);old?.Dispose();
                        currentHud.Update(actors[0],true);currentHud.UpdatePlayers(actors);currentHud.UpdateOverview(map,[]);
                        currentHud.UpdateActionState(true,false,null,false,null);currentHud.UpdateWorldMessage(emoteNotice??("Offline preview: "+labels[stage]));
                        currentHud.PresentCamera(camera,map,currentHud.RenderScale,1,0);presented=frame;
                    }
                    currentHud.World.AccessibilityValue=$"Presentation stage {stage}; sounds {sounds.Started}"+(extended?$"; music {music.Started}; advancing {music.Advancing}; session {AVFoundation.AVAudioSession.SharedInstance().Category}":"");
                }
                await Task.Delay(33);
            }
        }
        finally{currentHud.RemoveFromSuperview();currentHud.Dispose();if(ReferenceEquals(hud,currentHud))hud=null;ClientAssets.Release(root);}
    }
}
#endif
