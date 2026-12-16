using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class SkillsTests
{
    public static async Task<int> RunAsync(string? root)
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception(why);checks++;}
        byte[] N(int n,int w)=>EoWire.Number(n,w);
        byte[] roster=[241,103,..N(1,2),..N(12,2),..N(4,2),..N(0,2)];
        var skills=WorldSkills.Parse(roster);Check(skills.Entries[0]==new WorldSkill(1,12),"roster fields");
        Check(skills.Remaining(skills.Entries[0],skills.ReceivedMilliseconds+3500)==9,"cooldown monotonic seconds");
        Check(skills.Remaining(skills.Entries[0],skills.ReceivedMilliseconds+90000)==0,"cooldown floor");
        Check(WorldSkills.Parse([241,103]).Entries.Count==0,"confirmed empty");
        var world=new RechargedWorldState(42);Check(world.Skills is null && !world.RequestSkills(),"unknown is not empty / pre-entry request blocked");
        world.Apply(roster);var before=world.Skills;
        foreach(var bad in new byte[][]{[241,103,1],roster[..^1],[241,103,1,1,1,1],[241,103,..N(1,2),1,1,..N(1,2),1,1],[241,103,255,1,1,1]})
        {world.Apply(bad);Check(ReferenceEquals(before,world.Skills) && world.SkillsStatus is not null,"invalid roster atomic");}
        var catalog=new SkillCatalog();byte[] header=[69,83,70,1,1,1,1,1,1,1,5,58,1];
        var numeric=Enumerable.Repeat((byte)1,119).ToArray();N(21,2).CopyTo(numeric,0);
        byte[] record=[..header,..N(4,1),..N(4,1),..N(2,1),.."HealSelfGo"u8.ToArray(),..numeric];
        catalog.Append(record);Check(catalog.Find(1)==new SkillAppearance("Heal","Self","Go",21),"three strings and icon");
        for(var i=14;i<record.Length;i++)
        {try{catalog.Append(record.AsSpan(0,i));throw new Exception("partial record accepted");}catch(InvalidDataException){checks++;}}
        Check(catalog.Count==1,"append atomic");
        if(root is not null)
        {
            catalog=SkillCatalog.Load(root);Check(catalog.Count==718,"all current ESF records");
            Check(catalog.Find(351) is {Name:"Backstab",CombatGroup:CombatSlotGroup.Attack} &&
                catalog.Find(435) is {Name:"Explosive Arrows",CombatGroup:CombatSlotGroup.Attack},
                "published combat skill group differs from ordinary casting category");
            Check(catalog.Find(1) is {Name:"Tiny Selfheal",Icon:21} && catalog.Find(4)?.Description=="Regen health over time","current catalog fields");
            var archive=new EgfArchive(Path.Combine(root,"gfx","gfx002.egf"));
            foreach(var id in new[]{1,4,6})
            {
                var icon=SkillIconArt.Read(archive,catalog.Find(id)!.Icon)!;
                Check(icon is {Width:30,Height:30},"current atlas icon dimensions");
                Check(Enumerable.Range(0,900).Any(p=>icon.Rgba[p*4+3]>0 && icon.Rgba[p*4]!=icon.Rgba[p*4+1]),"official spell icon has colored artwork");
            }
            Check(catalog.Find(6) is {Name:"Dash",Icon:17} && catalog.Find(7) is {Name:"Double Dash",Icon:16},"original Dash icon metadata");
            // Independent official447918 crop: Dash17 is30x30 at516,10.
            var dash=SkillIconArt.Read(archive,17)!;var atlas=archive.Bitmap(6);
            for(var y=0;y<30;y++)for(var x=0;x<30;x++)
            {
                var source=((y+10)*atlas.Width+x+516)*4;var dest=(y*30+x)*4;
                Check(dash.Rgba.AsSpan(dest,3).SequenceEqual(atlas.Rgba.AsSpan(source,3)),"Dash matches the official running-person crop, not creature artwork");
                Check(dash.Rgba[dest+3]==(atlas.Rgba[source]==0 && atlas.Rgba[source+1]==0 && atlas.Rgba[source+2]==0?0:atlas.Rgba[source+3]),"Official icon black transparency");
            }
            Check(SkillIconArt.Read(archive,0) is null && SkillIconArt.Read(archive,161) is null,"unknown icon bounds");
        }
        foreach(var mode in new[]{"success","stale","replacement","timeout"})
        // A queued request from an old scene must not cancel a newer refresh.
        {
            using var scenario=ScenarioTiming.Measure("SkillsTests/"+mode,(mode=="timeout")?"virtual":"real");
            var stale=mode is "stale" or "replacement";
            var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
            var clock=mode=="timeout"?new ManualTimeProvider():null;
            world=new RechargedWorldState(42,timeProvider:clock);using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(mode=="timeout"?12:3));
            void Receive(byte[] body,int key){var ids=RechargedIdentifiers.Outgoing(body[0],body[1]);body[0]=ids.Action;body[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));}
            var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
            Receive([13,224,.."Preview"u8.ToArray(),255,..actor,255],6);Receive([5,30,3,4,1,254,254,1,254,254,1,255],6);
            var requested=false;var sent=0;var done=false;var dispatched=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            peer.Written=data=>
            {
                var body=RechargedSession.Transform(data.AsSpan(2),9,false);if(body[0]!=61 || body[1]!=16)return;sent++;dispatched.TrySetResult();
                Check(body.Length==4 && body[3]==2,"current roster request is mode char1 only");if(mode!="timeout")Receive(roster.ToArray(),20);
            };
            try
            {
                var running=world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
                {
                    if(!w.Entered || w.Player is null)return;
                    if(!requested){requested=true;Check(w.RequestSkills() && !w.RequestSkills(),"one pending refresh");if(stale)
                        {
                            w.Apply([3,216,..N(0,1)]);
                            if(mode=="replacement")
                            {w.Apply([22,216,..N(0,1)]);w.Apply([13,224,.."Preview"u8.ToArray(),255,..actor,255]);Check(w.RequestSkills(),"new scene refresh");}
                        }
                        return;}
                    if((!stale || mode=="replacement") && !w.SkillsPending && w.Skills is not null){Check(sent==1 && w.Skills.Entries.Count==2,"confirmed roster");done=true;stop.Cancel();}
                },stop.Token,tick:w=>{if(mode=="timeout" && requested && !w.SkillsPending){Check(sent==1 && w.Skills is null && w.SkillsStatus is not null,"bounded timeout without retry or invented empty");done=true;stop.Cancel();}
                    if(mode=="stale" && requested && !w.SkillsPending){Check(sent==0,"stale scene sent refresh");done=true;stop.Cancel();}});
                if(clock is not null)
                {
                    await dispatched.Task.WaitAsync(stop.Token);
                    clock.AdvanceTo(9900);await clock.WaitForTimerDueAsync(10000,stop.Token);
                    clock.AdvanceTo(9999);Check(world.SkillsPending && sent==1,"roster remains pending just before expiry");
                    clock.AdvanceTo(10000);
                }
                await running;
            }
            catch(OperationCanceledException)when(done){}
            Check(done,"bounded refresh lifecycle");
        }
        return checks;
    }
}
