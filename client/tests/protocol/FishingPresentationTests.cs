using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class FishingPresentationTests
{
    internal static int Run(string root,string? previews)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        var sheet=new EgfArchive(Path.Combine(root,"gfx/gfx003.egf")).Bitmap(5);
        Check(sheet is {Width:160,Height:87},"original Fishing atlas dimensions");
        (int X,int Y)[] floatPositions=[(-45,-30),(-45,-66),(33,-66),(33,-30)];
        (int X,int Y)[] rodPositions=[(-43,-32),(-43,-68),(3,-70),(6,-32)];
        foreach(var direction in Enumerable.Range(0,4))
        {
            var rod=FishingPresentation.Rod(direction);
            var bobber=FishingPresentation.Float(direction,0);
            var (dx,dy)=FishingPresentation.DesktopAdjustment;
            Check((bobber.Left+dx,bobber.Top+dy-WorldSpriteAnchor.PlayerHeight)==floatPositions[direction],
                "Windows rod float is normalized against the same floor diamond as its actor");
            var (rodX,rodY)=FishingPresentation.DesktopRodAdjustment(direction);
            Check((rod.Left+rodX,rod.Top+rodY-WorldSpriteAnchor.PlayerHeight)==rodPositions[direction],
                "Windows fishing rod uses the four distinct directional adjustments");
            Check(rod.SourceX+rod.Width<=sheet.Width && rod.SourceY+rod.Height<=sheet.Height,"native rod crop remains inside atlas");
            for(var tick=0;tick<=35;tick++)foreach(var kind in new[]{0,1,2,3})
            {
                var value=FishingPresentation.Float(direction,new(kind,100),100+tick*100);
                Check(value.SourceX+value.Width<=sheet.Width && value.SourceY+value.Height<=sheet.Height,"all native float crops fit");
            }
        }
        var caught=new WorldFishing(3,100,1,12);
        Check(FishingPresentation.Frame(caught,400)==10 && FishingPresentation.Frame(caught,800)==14 && FishingPresentation.Frame(caught,3200)==7,
            "catch assignment order matches original100ms handler");
        Check(FishingPresentation.Frame(new(1,100),200)==8 && FishingPresentation.Frame(new(1,100),600)==9,"reel preserves original overwritten early frames");
        Check(FishingPresentation.Catch(0,caught,499) is null && FishingPresentation.Catch(0,caught,500) is {} && FishingPresentation.Catch(0,caught,2600) is null,
            "catch item appears only on original ticks4 through24");
        Check(FishingPresentation.Frame(new(1,0),2100)==7 && FishingPresentation.Frame(new(1,0),2200)==0 &&
            FishingPresentation.Frame(new(3,0),3400)==9 && FishingPresentation.Frame(new(3,0),3500)==0,"native final event frame survives its reset tick");
        var idleClock=new DesktopFishingClock(_=>0);var idle=new WorldActor(9,"Idle fisher",5,5,0,0,0,1,0,100,100,new int[9]){Fishing=new(0,0)};
        Check(idleClock.Get(idle,0).Frame==0 && idleClock.Get(idle,1500).Frame==0,"float idle waits16 original ticks");
        var before=idleClock.Get(idle,1600);Check(idleClock.Get(idle,1699)==before,"drawing twice in one tick cannot advance the float");
        var dipping=new DesktopFishingClock(n=>n==8?1:0);dipping.Get(idle,0);dipping.Get(idle,1600);
        Check(dipping.Get(idle,1700) is {Frame:1,Ripple:1,RippleFrame:0},"native randomized float dip starts a ripple");
        Check(dipping.Get(idle,1800) is {Frame:0,Ripple:1,RippleFrame:1},"dip returns float before ripple settles");
        Check(dipping.Get(idle,2000).Ripple==0,"original ripple clears after three ticks");
        var definition=SkillCatalog.Load(root).Find(11);
        Check(definition is {Name:"Fishing",Use.Mode:WorldSkillUseMode.Fishing},"published Fishing uses its dedicated activation route");
        var field=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(40,1).CopyTo(field,10);
        var actor=WorldActor.ParseAppearance([13,224,.."Fisher"u8.ToArray(),255,..field,255]).Single();
        Check(actor is {Sitting:true,ChairSitting:false,Fishing:{Event:0}},"appearance bit32 is independent of floor-sitting bit8");
        var art=new WorldArtwork(root){DesktopLifeEffects=true};
        var map=new WorldMap("Fishing fixture",12,12,1,Enumerable.Repeat<IReadOnlyList<MapTile>>([],14).ToArray());
        var predicted=new PresentedActors();
        var calls=0;
        var predictionClock=new DesktopFishingClock(n=>{calls++;return n==8?1:0;});
        var sitting=idle with {Sitting=true};
        predicted.Set([sitting],sitting.Id,(6,5));
        predictionClock.BeginFrame(map,predicted);
        predictionClock.Get(sitting,1700);
        var originalCalls=calls;
        predicted.Set([sitting with {Fishing=null}],sitting.Id,(7,5));
        predictionClock.BeginFrame(map,predicted);
        predicted.Set([sitting],sitting.Id,(8,5));
        predictionClock.BeginFrame(map,predicted);
        Check(originalCalls>0 && predictionClock.Get(sitting,1700).Frame==1 && calls==2*originalCalls,
            "a reused prediction view resets the float when the source snapshot stops fishing");
        var camera=new WorldCamera(5,5,240,200);var pixels=new byte[960*400*4];
        for(var direction=0;direction<4;direction++)for(var row=0;row<2;row++)
        {
            var fisher=new WorldActor(42,"Fisher",5,5,direction,0,0,1,0,100,100,new int[9]){Sitting=true,Fishing=new(row==0?0:3,100)};
            var output=SceneCompositor.Render(map,root,[fisher],camera,art,presentationMilliseconds:900);
            var plain=SceneCompositor.Render(map,root,[fisher with{Fishing=null}],camera,art,presentationMilliseconds:900);
            Check(!output.Rgba.AsSpan().SequenceEqual(plain.Rgba),"visible original rod and float in all directions");
            for(var y=0;y<200;y++)output.Rgba.AsSpan(y*240*4,240*4).CopyTo(pixels.AsSpan(((row*200+y)*960+direction*240)*4));
        }
        if(previews is not null){Directory.CreateDirectory(previews);File.WriteAllBytes(Path.Combine(previews,"fishing-directions.png"),WorldRenderer.Png(new(960,400,pixels)));}
        return checks;
    }
}
