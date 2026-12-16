using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class WeatherSoundTests
{
    private sealed class LastChoiceRandom:Random
    {
        public override int Next(int maxValue)=>maxValue-1;
    }

    internal static int Run(string root)
    {
        var checks=0;void Check(bool value,string reason){if(!value)throw new Exception(reason);checks++;}
        MapWeather MapDefault(int id)=>WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data","maps",$"{id:00000}.emf"))).AuthoredWeather;
        Check(MapDefault(237)==new MapWeather(7,0) && MapDefault(250)==new MapWeather(6,1) &&
            MapDefault(252)==new MapWeather(4,0) && MapDefault(21)==default,"official map weather kind and level fields");
        var atlantis=MapDefault(392);
        Check(atlantis.Kind==DesktopWaterLight.WeatherKind,"Atlantis uses authored water lighting");
        var light=DesktopWaterLight.Load(root)??throw new Exception("Official EL2 texture is missing.");
        var bytes=File.ReadAllBytes(Path.Combine(root,"data","data","dat007.eds"));
        Check(light.Sample(0,0,0)==bytes[2] && light.Sample(0,1,0)==bytes[4] &&
            light.Sample(0,0,2)==bytes[2+450] && light.Sample(1,2,0)==bytes[3+225*450],
            "interleaved source samples preserve the original address order");
        Check(light.Sample(2,-1,-1)==light.Sample(2,899,899),"water light wraps continuously");
        Check(light.Sample(5,899,448)==bytes[3] && light.Sample(5,899,449)==bytes[4],
            "final interleaved pair wraps inside the shipped payload");
        // Compare the factored lookup against the recovered flat surface layout.
        for(int frame=0;frame<6;frame++)
        foreach(int x in new[]{0,1,2,447,448,449,450,897,898,899})
        foreach(int y in new[]{0,1,2,448,449,450,451,452,897,898,899})
        {
            int storage=(450*x+y)%405000;
            int column=storage%900;
            int sample=2+(frame*225+column%450/2)*450+storage/900+(column>=450?2:0)+(column&1);
            if(sample>=bytes.Length)sample=3+sample-bytes.Length;
            Check(light.Sample(frame,x,y)==bytes[sample],"factored water light lookup agrees with flat storage");
        }
        var camera=new WorldCamera(40,40,64,32);
        Raster Flat()=>new(64,32,Enumerable.Repeat((byte)240,64*32*4).ToArray());
        var initial=Flat();var later=Flat();
        light.Apply(initial,camera,1,0);light.Apply(later,camera,1,1000);
        Check(!initial.Rgba.SequenceEqual(later.Rgba) && initial.Rgba.Where((_,i)=>i%4==3).All(a=>a==240) &&
            initial.Rgba.Where((_,i)=>i%4!=3).All(c=>c<=240),"water light animates and preserves pixel alpha");
        var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data","maps","00392.emf")));
        var art=new WorldArtwork(root){DesktopEnvironmentEffects=true};
        var viewport=new WorldCamera(40,40,160,100);
        var withLight=WorldRenderer.Render(map,root,camera:viewport,artwork:art,presentationMilliseconds:0);
        var withoutLight=WorldRenderer.Render(map with {AuthoredWeather=default},root,camera:viewport,artwork:art,presentationMilliseconds:0);
        Check(!withLight.Rgba.SequenceEqual(withoutLight.Rgba) && art.AnimationInterval(map)<=100,
            "the Atlantis scene composes the shader and schedules animation without actors");
        var darkvoid=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data","maps","01332.emf")));
        var flicker=new DesktopLightFlicker(new LastChoiceRandom());
        var cues=new List<WorldSoundCue>();
        Check(DesktopLightFlicker.UsesClock(darkvoid) && !flicker.Update(darkvoid,0,cues) &&
            !flicker.Update(darkvoid,3099,cues),"Darkvoid waits 12–31 ticks for each burst");
        Check(flicker.Update(darkvoid,3100,cues) && flicker.Update(darkvoid,3799,cues) &&
            cues is [{Id:125,Bank:WorldSoundBank.Client}],"a long burst plays the official cue exactly once");
        Check(!flicker.Update(darkvoid,3800,cues) && !flicker.Update(map,4000,cues) &&
            !flicker.Update(darkvoid,5000,cues) && cues.Count==1,"flicker ends on its tick and resets across maps");
        Check(DesktopLightFlicker.Shade(0xffc89664,150,true)==0xff753a27 &&
            DesktopLightFlicker.Shade(0xffc89664,150,false)==0xff75573a &&
            File.Exists(Path.Combine(root,WorldSceneSound.RelativePath(125,WorldSoundBank.Client)!)),
            "burst shading preserves alpha and blue while reducing red and green");
        var cadence=new WeatherSoundCadence();
        Check(cadence.Sample(new(6,3),true,0) is null && cadence.Sample(new(4,0),true,0) is null,"snow and frost stay silent");
        for(var level=0;level<4;level++)
        {
            var at=100+level*1300;
            Check(cadence.Sample(new(7,level),true,at) is {Id:7,Gain:1,Bank:WorldSoundBank.Weather,Variant:var variant} && variant==level,
                "sample uses the authoritative rain intensity");
            Check(cadence.Sample(new(7,level),true,at+1299) is null,"native rain repeat interval");
            Check(File.Exists(Path.Combine(root,WorldSceneSound.RelativePath(7,WorldSoundBank.Weather,level)!)),"original sample is shipped");
        }
        Check(cadence.Sample(new(7,2),false,10000) is null && cadence.Sample(new(7,4),true,10000) is null,
            "inactive scenes and invalid levels cannot sound");
        Check(cadence.Sample(new(7,2),true,12000) is not null && cadence.Sample(new(7,2),true,12001) is null,
            "late ticks resume without repeating missed samples");
        var actualRandom=new Random(459);var expectedRandom=new Random(459);
        var now=0L;var heardThunder=false;
        for(var level=0;level<4;level++)
        {
            var rain=new MapWeather(7,level);
            for(var tick=0;tick<100;tick++)
            {
                var expected=expectedRandom.Next(30-5*level)==0?(int?)(131+expectedRandom.Next(3)):null;
                var cue=cadence.SampleThunder(rain,true,now,actualRandom);
                Check(cue?.Id==expected && cadence.SampleThunder(rain,true,now+99,actualRandom) is null,
                    "thunder rolls use the official intensity and do not repeat inside one weather tick");
                heardThunder|=cue is {Bank:WorldSoundBank.Client};
                now+=100;
            }
        }
        Check(heardThunder && cadence.SampleThunder(new(6,0),true,now,actualRandom) is null &&
            cadence.SampleThunder(new(7,0),false,now,actualRandom) is null,"only visible rain can play a client thunder cue");
        for(var id=131;id<=133;id++)
            Check(File.Exists(Path.Combine(root,WorldSceneSound.RelativePath(id,WorldSoundBank.Client)!)),"original thunder cue is shipped");
        return checks;
    }
}
