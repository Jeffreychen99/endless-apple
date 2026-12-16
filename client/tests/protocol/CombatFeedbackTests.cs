using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class CombatFeedbackTests
{
    public static int Run(string? root,string? previews)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        Raster Draw(int damage,bool critical=false,long time=1000,Raster? sprites=null,int? health=null)
        {
            var result=new Raster(120,100,new byte[120*100*4]);
            CombatOverlay.Draw(result,new WorldNpc(1,2,3,4,0){HealthPercent=health,Hits=[new(damage,1000,critical)]},60,60,time,sprites);
            return result;
        }
        var miss=Draw(0);var zero=Draw(0,true);var hit=Draw(125);
        Check(miss.Rgba.Any(x=>x!=0) && !miss.Rgba.SequenceEqual(zero.Rgba) && !miss.Rgba.SequenceEqual(hit.Rgba),"ordinary miss is visibly distinct from numeric zero and positive damage");
        Check(Draw(0,time:999,health:50).Rgba.All(x=>x==0),"a future hit cannot show a label or health bar");
        Check(Draw(0,time:2200).Rgba.All(x=>x==0),"miss label expires at the existing feedback deadline");
        Check(Draw(0,time:2199).Rgba.Any(x=>x!=0),"miss remains visible until its deadline");
        var atlas=new Raster(162,56,new byte[162*56*4]);
        void Pixel(int x,int y,byte red){var i=(y*atlas.Width+x)*4;atlas.Rgba[i]=red;atlas.Rgba[i+3]=255;}
        Pixel(132,28,177);Pixel(161,38,188);Pixel(40,28,99);
        var originalMiss=Draw(0,sprites:atlas);
        Check(originalMiss.Rgba[(39*120+45)*4]==177 && originalMiss.Rgba[(49*120+74)*4]==188,"original MISS uses the complete30x11 crop centered above the actor");
        Check(Draw(0,true,sprites:atlas).Rgba[(39*120+56)*4]==99,"critical zero keeps the numeric crop");
        Check(Draw(0,time:999,sprites:atlas,health:50).Rgba.All(x=>x==0),"original artwork path also rejects future health-bar timing");
        Pixel(0,28,201);Pixel(0,35,202);
        var meter=new WorldNpc(1,2,3,4,0){HealthPercent=50,HealthBarUntilMilliseconds=1400};
        var meterRaster=new Raster(120,100,new byte[120*100*4]);
        CombatOverlay.Draw(meterRaster,meter,60,60,1399,atlas);
        Check(meterRaster.Rgba[(53*120+40)*4]==202,"the original health bar draws without a damage label");
        Array.Clear(meterRaster.Rgba);
        CombatOverlay.Draw(meterRaster,meter,60,60,1400,atlas);
        Check(meterRaster.Rgba.All(x=>x==0),"the health-only overlay clears at its authoritative deadline");
        // Exercise the real state adapter: a zero outcome is feedback, never
        // local damage, a kill or a changed NPC location.
        var world=new RechargedWorldState(42);
        byte[] N(int n,int width)=>EoWire.Number(n,width);
        world.Apply([13,220,..N(7,2),..N(2,2),..N(3,1),..N(4,1),1,255]);
        world.Apply([46,220,..N(42,2),..N(7,2),..N(60,1),..N(0,4),1,1]);
        Check(world.Npcs.Single() is {X:3,Y:4,HealthPercent:60,DiedMilliseconds:null} npc && npc.Hits.Single() is {Damage:0,Critical:false},"confirmed miss retains authoritative health, position and lifecycle");
        if(previews is not null)
        {
            Directory.CreateDirectory(previews);
            File.WriteAllBytes(Path.Combine(previews,"feedback-miss-fallback.png"),WorldRenderer.Png(miss));
            File.WriteAllBytes(Path.Combine(previews,"feedback-damage-fallback.png"),WorldRenderer.Png(hit));
        }
        if(root is null)return checks;
        var art=new WorldArtwork(root);var sprites=art.CombatSprites;
        if(sprites is null)return checks;
        var original=Draw(0,sprites:sprites);
        Check(original.Rgba.Any(x=>x!=0) && !original.Rgba.SequenceEqual(Draw(0,true,sprites:sprites).Rgba),"retained desktop MISS artwork is visible and distinct");
        if(previews is null)return checks;
        File.WriteAllBytes(Path.Combine(previews,"feedback-miss-original.png"),WorldRenderer.Png(original));
        File.WriteAllBytes(Path.Combine(previews,"feedback-damage-original.png"),WorldRenderer.Png(Draw(125,sprites:sprites)));
        var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data","maps","00021.emf")));
        var actor=new WorldActor(42,"Preview",9,8,0,0,0,1,0,100,100,new int[9]){HealthPercent=100,Hits=[new(0,1000,false),new(125,1100,false)]};
        File.WriteAllBytes(Path.Combine(previews,"feedback-world.png"),WorldRenderer.Png(WorldRenderer.Render(map,root,[actor],new WorldCamera(9,8,390,500),art,presentationMilliseconds:1100)));
        return checks;
    }
}
