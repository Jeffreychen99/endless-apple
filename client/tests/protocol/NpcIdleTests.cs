using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class NpcIdleTests
{
    public static int Run(string? root)
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception("Occasional NPC idle: "+why);checks++;}
        WorldMap Map()=>new("Fixture",8,8,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        var map=Map();var npc=new WorldNpc(0,1,3,4,0){AnimationStartedMilliseconds=1};
        var continuous=new WorldNpcIdleAnimation(_=>throw new Exception("Continuous style rolled randomness."));
        void Continuous(long time,bool walking=false)=>continuous.Update(map,[npc],_=>1,time,_=>walking);
        Continuous(0);Continuous(100);Check(!continuous.AlternateFrame(npc),"continuous starts with two standing ticks without random rolls");
        Continuous(200);Check(continuous.AlternateFrame(npc),"continuous reaches the alternate body on the second tick");
        Continuous(300,true);Continuous(1800,true);Continuous(1900);
        Check(continuous.AlternateFrame(npc),"continuous walking freezes phase instead of following unpaused wall-clock age");
        Continuous(2000);Continuous(2100);Check(continuous.AlternateFrame(npc),"continuous resumes the retained original three-tick alternate pose");
        Continuous(2200);Check(!continuous.AlternateFrame(npc),"continuous returns to standing after resumed phase completion");
        Continuous(2400);continuous.Update(map,[npc],_=>2,2400);Check(!continuous.AlternateFrame(npc),"changed idle metadata resets rather than inherits another style's phase");
        var late=new WorldNpcIdleAnimation();late.Update(map,[npc with {AnimationStartedMilliseconds=1750}],_=>1,2000);
        Check(late.AlternateFrame(npc with {AnimationStartedMilliseconds=1750}),"initial continuous snapshot retains its known monotonic appearance phase");
        var many=Enumerable.Range(0,1025).Select(id=>npc with {Id=id,AnimationStartedMilliseconds=0}).ToArray();
        continuous.Update(map,many,_=>1,3000);continuous.Update(map,many,_=>1,3200);
        Check(many.Take(1024).All(continuous.AlternateFrame) && !continuous.AlternateFrame(many[^1]),"all idle styles share one bounded1024-instance clock");
        foreach(var (style,chance) in new[]{(2,10),(3,25),(4,50)})
        {
            var draws=0;var hit=true;
            var clock=new WorldNpcIdleAnimation(n=>{Check(n==chance,"current style uses its own probability denominator");draws++;return hit?0:1;});
            void Update(long now,WorldNpc? actor=null,bool walking=false)=>clock.Update(map,[actor??npc],_=>style,now,_=>walking);
            Update(0);Check(!clock.AlternateFrame(npc) && draws==0,"appearance begins standing without an invented past animation");
            Update(99);Update(99);Check(draws==0,"draw frequency cannot roll extra starts");
            Update(100);Check(draws==1 && !clock.AlternateFrame(npc),"random start retains the first standing tick");
            Update(200);Check(clock.AlternateFrame(npc) && draws==1,"second tick switches to alternate pose");
            clock.Update(map with {LightPhase=2,AmbientVariant=3},[npc],_=>style,200);
            Check(clock.AlternateFrame(npc) && draws==1,"environment snapshot preserves the occasional idle phase");
            Update(300);Update(400);Check(clock.AlternateFrame(npc) && draws==1,"alternate pose lasts three original ticks");
            Update(500);Check(!clock.AlternateFrame(npc) && draws==1,"fifth tick returns to standing without random reroll");
            hit=false;Update(600);Update(900);Check(draws==5 && !clock.AlternateFrame(npc),"failed starts remain standing at fixed100ms intervals");
            hit=true;Update(1100);Check(clock.AlternateFrame(npc),"skipped ordinary frames retain the same fixed-step result");
            Update(1200,walking:true);Update(2200,walking:true);Update(2300);
            Check(clock.AlternateFrame(npc),"walking pauses rather than advances or resets the idle phase");
            Update(2400);Check(clock.AlternateFrame(npc),"first resumed tick advances the retained phase");
            Update(2500);Check(clock.AlternateFrame(npc),"resumed phase keeps original duration");
            Update(2600);Check(!clock.AlternateFrame(npc),"resumed sequence reaches standing");
            Update(2800);Check(clock.AlternateFrame(npc),"new idle can start after motion");
            Update(2900,npc with {AttackStartedMilliseconds=2850});Update(3000,npc with {AttackStartedMilliseconds=2850});Update(3100);
            Check(clock.AlternateFrame(npc),"attack animation pauses the idle clock without a burst on release");
            Update(3200,npc with {StatusMode=4});Update(4200,npc with {StatusMode=4});Update(4300);
            Check(clock.AlternateFrame(npc),"sleeping pauses occasional idle independently of body selection");
            Update(100000);Check(clock.AlternateFrame(npc),"long hidden gap does not roll a backlog of random starts");
            var refreshed=npc with {Direction=2,X=4};Update(100000,refreshed);Check(clock.AlternateFrame(refreshed),"unchanged presence survives facing/appearance updates");
            Update(100100,npc with {AnimationStartedMilliseconds=2});Check(!clock.AlternateFrame(npc),"replacement presence cannot inherit an old phase");
            Update(100300);Check(!clock.AlternateFrame(npc),"original presence also starts over when reintroduced");
            Update(100500);Check(clock.AlternateFrame(npc),"replacement can animate normally");
            clock.Update(map,[],_=>style,100500);Check(!clock.AlternateFrame(npc),"removal discards the clock");
            Update(100600);Update(100800);Check(clock.AlternateFrame(npc),"reappearance has an independent clock");
            Update(100900,npc with {DiedMilliseconds=100850});Check(!clock.AlternateFrame(npc),"death removes the clock immediately");
            Update(101000);Update(101200);clock.Update(Map(),[npc],_=>style,101200);Check(!clock.AlternateFrame(npc),"map identity clears clocks even when coordinates and instance IDs match");
            Update(101200);Update(101400);clock.Update(map,[npc],_=>0,101500);Check(!clock.AlternateFrame(npc),"unsupported metadata cannot keep a prior animation");
        }
        if(root is not null)
        {
            var artwork=new WorldArtwork(root,new(_=>0));var camera=new WorldCamera(3,4,180,180);
            foreach(var style in new[]{2,3,4})
            {
                var definitions=Enumerable.Range(1,artwork.Npcs.Count).Where(id=>artwork.Npcs.IdleStyle(id)==style).ToArray();
                Check(definitions.Length>0,"current original catalog contains each occasional idle style");
                bool Distinct(int id)
                {
                    var graphic=(artwork.Npcs.Graphic(id)-1)*40+1;
                    return artwork.Archive(24).HasVisibleBitmap(graphic+1) && artwork.Archive(24).HasVisibleBitmap(graphic+3)
                        && !artwork.Archive(24).Bitmap(graphic).Rgba.SequenceEqual(artwork.Archive(24).Bitmap(graphic+1).Rgba)
                        && !artwork.Archive(24).Bitmap(graphic+2).Rgba.SequenceEqual(artwork.Archive(24).Bitmap(graphic+3).Rgba);
                }
                var id=definitions.First(Distinct);
                foreach(var direction in new[]{0,2})
                {
                    npc=new(0,id,3,4,direction){AnimationStartedMilliseconds=1};var now=Environment.TickCount64/100*100;
                    artwork.NpcIdle.Update(map,[],artwork.Npcs.IdleStyle,now);
                    var standing=WorldRenderer.Render(map,root,camera:camera,artwork:artwork,npcs:[npc]);
                    artwork.NpcIdle.Update(map,[],artwork.Npcs.IdleStyle,now-200);
                    artwork.NpcIdle.Update(map,[npc],artwork.Npcs.IdleStyle,now-200);
                    artwork.NpcIdle.Update(map,[npc],artwork.Npcs.IdleStyle,now);
                    var alternate=WorldRenderer.Render(map,root,camera:camera,artwork:artwork,npcs:[npc]);
                    Check(!standing.Rgba.SequenceEqual(alternate.Rgba),$"shared renderer uses distinct original front/rear idle art (style {style}, definition {id}, direction {direction}, alternate {artwork.NpcIdle.AlternateFrame(npc)})");
                }
                Console.WriteLine($"Occasional idle style {style}: {definitions.Length} original definitions.");
            }
        }
        return checks;
    }
}
