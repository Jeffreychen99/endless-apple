using Endless.Apple.Protocol;
using Endless.Apple.World;
internal static class P3Tests
{
    private static byte[] N(int n,int width)=>EoWire.Number(n,width);
    public static async Task<int> RunAsync(string root,string? previews)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("P3: "+why);checks++;}
        byte[] reply=[2,230,2,3,4,1,1,1,1,..N(1488,2),..N(250,2)];
        var charm=WorldLuckyCharm.Parse(reply);Check(charm.ItemId==1488 && charm.Charge==250 && charm.UsesLeft==3,"Lucky Charm uses current fixed status response");
        for(var i=0;i<reply.Length;i++){try{WorldLuckyCharm.Parse(reply.AsSpan(0,i));throw new Exception("Truncated charm accepted");}catch(InvalidDataException){checks++;}}
        Check(WorldChat.Validate(new(WorldChatChannel.AdminCommand,"mute Preview")) is not null && WorldChat.Validate(new(WorldChatChannel.AdminCommand,"$mute Preview")) is null,"moderation commands retain the official dollar prefix");
        var quests=QuestCatalog.Load(root);
        var rule=quests.Eligibility.First(q=>q.MinimumLevel>0 && q.Prerequisite>0);
        var journal=new WorldQuestJournal([]);var history=new WorldQuestHistory([rule.Prerequisite]);
        Check(WorldQuestItemRules.CanUse(rule.QuestId,quests,rule.MinimumLevel,journal,history),"quest item accepts known eligible level and prerequisite");
        Check(!WorldQuestItemRules.CanUse(rule.QuestId,quests,rule.MinimumLevel-1,journal,history) && !WorldQuestItemRules.CanUse(rule.QuestId,quests,rule.MinimumLevel,journal,new WorldQuestHistory([])) && !WorldQuestItemRules.CanUse(rule.QuestId,quests,rule.MinimumLevel,null,history),"quest items require level and loaded prerequisite/journal context");
        Check(!WorldQuestItemRules.CanUse(rule.QuestId,quests,rule.MinimumLevel,new WorldQuestJournal([new(rule.QuestId,1,"Active",0,0,0,0,0)]),history),"active quests cannot be restarted from an item");
        var catalog=ItemCatalog.Load(root);Check(catalog.Find(1488)?.LuckyCharmSelectable==true && catalog.Find(1860)?.LuckyCharmSelectable==false && catalog.Find(1)?.LuckyCharmSelectable==false,"Lucky Charm targets use the official catalog field, excluding currency and the charm itself");var cache=new CharacterPoseCache(catalog);
        var actor=new WorldActor(42,"Preview",5,5,0,0,0,1,0,100,100,new int[9]);
        var plain=cache.Get(actor,CharacterPose.Standing);
        var styled=actor with {Equipment=new[]{0,1488,1749,0,1205,2113,2112,2326,0}};
        var cosmetics=cache.Get(styled,CharacterPose.Standing);
        Check(cosmetics.Count(l=>l.Archive==29)==4 && !ReferenceEquals(cosmetics,plain),"server cosmetic appearance contributes original wing and companion layers");
        Check(ReferenceEquals(cosmetics,cache.Get(styled,CharacterPose.Standing)),"cosmetic composition remains cached");
        var mounted=cache.Get(styled with {Mounted=true},CharacterPose.Standing);
        Check(mounted.Any(l=>l.Archive==11 && l.Graphic==8 && l.Width==22),"confirmed riding uses the original mounted body");
        Check(MountCatalog.Load(root).Find(1)==new MountPlacement(-2,11,15),"current mount offsets decode independently from item IDs");
        var original=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00001.emf")));
        var ground=original.Layers[0].First(t=>t.Graphic>0).Graphic;
        var layers=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray();
        layers[0]=Enumerable.Range(0,144).Select(i=>new MapTile(i%12,i/12,ground)).ToArray();
        var map=new WorldMap("Cosmetics fixture",12,12,0,layers);var art=new WorldArtwork(root);
        if(previews is not null)Directory.CreateDirectory(previews);
        foreach(var direction in Enumerable.Range(0,4))
        foreach(var riding in new[]{false,true})
        {
            var visible=styled with {Direction=direction,Mounted=riding};
            var image=WorldRenderer.Render(map,root,[visible],new WorldCamera(5,5,320,260),art);
            Check(image.Rgba.Any(b=>b!=0),"cosmetic/mount render completes using bundled original assets");
            if(previews is not null)File.WriteAllBytes(Path.Combine(previews,$"p3-cosmetics-d{direction}-mount{riding}.png"),WorldRenderer.Png(image));
        }
        return checks+await LuckySession()+await LuckySession(true);
    }
    private static async Task<int> LuckySession(bool highCharge=false)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Lucky Charm: "+why);checks++;}
        var world=new RechargedWorldState(42,equipmentType:id=>id==1860?46:0){LuckyCharmItemAllowed=id=>id==1488};
        using var peer=new ChatTests.Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(4));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        void Send(byte[] body){var ids=RechargedIdentifiers.Outgoing(body[0],body[1]);body[0]=ids.Action;body[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(body,world.Entered?20:6,true)));}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        var item=ItemDescriptor.Parse([..N(1860,2),1,1,1,1,1,1,1,1]);
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);Send([241,226,..N(1,2),..N(70,2),..item.ToArray(),..N(1,4)]);Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var stage=0;var writes=0;var done=false;
        peer.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);if(body[1]!=53)return;
            writes++;Check(writes==1?body[0]==1 && body.Length==4 && body[3]==2:body[0]==18 && body.Length==5 && EoWire.Number(body.AsSpan(3,2))==1488,"query and selection use verified separate builders");
            Check(world.Inventory!.Entries.Single().Amount==1,"configuration never consumes the charm locally");
            if(writes==2)world.DismissLuckyCharm();
            Send([2,230,2,3,4,1,1,1,1,..N(writes==1?0:1488,2),..N(highCharge?900:250,2)]);
        };
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
            {
                if(!w.Entered || w.Inventory is null)return;
                if(stage==0){stage=1;Check(w.RequestUse(item) && !w.RequestUse(item) && w.LuckyCharmVisible && w.LuckyCharmPending,"one query queues once and exposes loading state");}
                else if(stage==1 && w.LuckyCharmVisible && !w.LuckyCharmPending)
                {stage=2;if(highCharge)Check(!w.RequestLuckyCharmSelection(1488),"high charge requires review of the current snapshot");Check(!w.RequestLuckyCharmSelection(1) && w.RequestLuckyCharmSelection(1488,highCharge?w.LuckyCharm:null) && !w.RequestLuckyCharmSelection(1488),"selection validates catalog and prevents duplicates");}
                else if(stage==2 && !w.LuckyCharmPending)
                {Check(w.LuckyCharm?.ItemId==1488 && !w.LuckyCharmVisible && !w.InventoryUnsupported && w.Inventory.Entries.Single().Amount==1,"late selection cannot reopen dismissed window or mutate inventory");done=true;stop.Cancel();}
            },stop.Token);
        }
        catch(OperationCanceledException)when(done){}
        Check(done && writes==2 && world.LuckyCharm is null,"disconnect clears configuration state without retries");return checks;
    }
}
