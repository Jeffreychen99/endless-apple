using Endless.Apple.Protocol;
using Endless.Apple.World;
internal static class CoreAssetTests
{
 public static int QuestAssets(string root)
 {
  var passed=0;
  void Check(bool value,string name){if(!value)throw new Exception(name);passed++;}
    var quests=QuestCatalog.Load(root);
    var npcs=NpcCatalog.Load(root);
    // Pin both independently inspected official snapshots; an updated catalog
    // must be reviewed rather than silently weakening the count assertion.
    var fingerprint=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        File.ReadAllBytes(Path.Combine(root,"data","pub","dat_quest001.epf"))));
    var expectedCount=fingerprint switch
    {
        "EE9F4C3F4FA21F805427B04AD88869982BA803901BB2CCCE708C25465F29DCE4"=>228, // 0.4.57
        "AA2896A4D0D6D9D254A3D7AE54FEDF7D80BC23600412379B0A0EE4F5A97C16AF"=>232, // 0.4.58
        "2B78AE4119037694DF4D2DECE45841627E31CFD2D2E4375D1617912B8037D5CA"=>233, // 0.4.59:233 explicitly decoded quest records
        "86ACB4CCF22FE76FF77D87EFB8FCCF39D2E1B53AB00EBCA1135DDA4668B34853"=>234, // 0.4.60
        "5D4B1CCEB46597C1A981C0BD61FD884B4389752CEF8634B318D4B96A1C9955FF"=>237, // 0.4.61
        _=>throw new Exception("Quest asset fixture does not recognize this catalog snapshot. Review its version/count before updating the fixture.")
    };
    if(expectedCount>=234)Check(quests.Find(79)=="The Great Gnomini","theatre quest");
    if(expectedCount==237)Check(quests.Find(8011)=="Cold Toes" && quests.Find(9104)=="Swaggy Heist"
        && quests.Find(9105)=="Swaggy Heist","winter quests");
    Check(quests.Count==expectedCount && quests.Find(26)=="Training" && quests.Find(9804)=="Into Dark","versioned official quest catalog parses through final sparse ID");
    Check(quests.Rewards(85) is {Experience:25000},"Fix Billy reward matches official developer example");
    Check(quests.Rewards(46) is {Experience:5440,AdditionalExperience:2760},"official catalog keeps additional EXP distinct from currency");
    Check(quests.Rewards(47)!.PossibleItems.Contains(new QuestRewardItem(1,800)),"Shady currency reward is a catalog item");
    Check(quests.Rewards(35)!.PossibleItems.Count==0 && quests.Rewards(35)!.ChanceItems.Count==7,"chance-only costume rewards remain separate");
    Check(npcs.Name(661)=="Trainer Steve" && npcs.LinkedQuest(661)==26 && npcs.LinkedQuest(5) is null && npcs.LinkedQuest(99999) is null && npcs.CanTalk(661) && !npcs.CanTeachSkill(661)
        && NpcInteraction.Resolve(npcs,661,null).Kind==NpcInteractionKind.Conversation,"current Trainer Steve is a quest conversation, not the skill-trainer service");
    Check(npcs.IsCreature(5) && !npcs.CanTalk(5) && npcs.CanTalk(563),"original Sheep is a creature and Little Toby a quest NPC");
    var textile=new WorldNpc(142,173,59,41,0);
    var leather=new WorldNpc(121,175,72,40,0);
    Check(NpcInteraction.WorkshopAt(npcs,[textile,leather],59,41)==textile &&
        NpcInteraction.WorkshopAt(npcs,[textile,leather],72,40)==leather,"workshop floor taps select the exact shop instance");
    Check(NpcInteraction.WorkshopAt(npcs,[textile,leather],60,41) is null &&
        NpcInteraction.WorkshopAt(npcs,[textile,textile with {Id=9}],59,41) is null &&
        NpcInteraction.WorkshopAt(npcs,[textile with {DiedMilliseconds=1}],59,41) is null,
        "workshop floor fallback rejects adjacent, ambiguous and inactive instances");
  return passed;
 }
 public static int Assets(string root)
 {
  var passed=0;
  void Check(bool value,string name){if(!value)throw new Exception(name);passed++;}
    var art = new WorldArtwork(root);
    var archives = new[] {4,25,5,6,7,8,4,7,9,9,7,10,8,7};
    var referenced = new HashSet<(int Archive,int Graphic)>();
    var mapCount = 0;
    foreach (var path in Directory.GetFiles(Path.Combine(root,"data","maps"),"*.emf"))
    {
        var map = WorldMapCache.LoadBundled(root,int.Parse(Path.GetFileNameWithoutExtension(path)));
        for (var layer=0;layer<14;layer++)
            foreach (var tile in map.Layers[layer])
                if (tile.Graphic>0) referenced.Add((archives[layer],tile.Graphic));
        if (map.FillTile>0) referenced.Add((4,map.FillTile));
        var rendered = WorldRenderer.Render(map,root,camera:new WorldCamera((map.Width-1)/2.0,(map.Height-1)/2.0),artwork:art);
        Check(rendered.Rgba.Length==640*480*4,"cached map renders bounded viewport");
        mapCount++;
    }
    foreach (var (archive,graphic) in referenced)
        Check(art.Archive(archive).OptionalBitmap(graphic)!=null,$"cached map artwork exists in archive {archive} graphic {graphic}");
    Check(art.Items.Count>0 && art.Npcs.Count>0,"current equipment and NPC catalogs load");

Console.WriteLine($"Asset coverage: {mapCount} maps rendered; {referenced.Count} scenery resources checked.");
  return passed;
 }
 public static int WeaponAssets(string root)
 {
  var passed=0;
  void Check(bool value,string name){if(!value)throw new Exception(name);passed++;}
    var artwork=new WorldArtwork(root);
    foreach(var id in Enumerable.Range(1,artwork.Items.Count)
        .Where(i=>artwork.Items.Find(i) is {Type:10,Graphic:>0})
        .DistinctBy(i=>artwork.Items.Find(i)!.Graphic))
    foreach(var gender in new[]{0,1})foreach(var direction in new[]{0,1,2,3})foreach(var frame in new[]{0,1})
    {
        var actor=new WorldActor(1,"Fixture",0,0,direction,gender,0,0,0,10,10,new[]{0,0,0,id,0});
        bool Visible(CharacterLayer l)=>artwork.Archive(l.Archive).HasVisibleBitmap(l.Graphic);
        // No fallback can manufacture held art absent from a supplied asset pack.
        if (!CharacterAppearance.Standing(actor,artwork.Items).Any(l=>l.Archive is 20 or 21 && Visible(l))) continue;
        var pose=CharacterAppearance.Attacking(actor,frame,artwork.Items,Visible);
        Check(pose.Any(l=>l.Archive is 20 or 21 && Visible(l)),
            $"{artwork.Items.Find(id)!.Name}: visible weapon resource g{gender} d{direction} f{frame}");
    }
  return passed;
 }
 public static int ResourceReferenceAssets(string root)
 {
    if(!WorldMapCache.UsesResourceReferences(root))throw new InvalidDataException("Use a resource-reference asset set (0.4.60 or 0.4.61).");
    var maps=Directory.GetFiles(Path.Combine(root,"data","maps"),"*.emf");
    if(maps.Length==0)throw new InvalidDataException("Map files are missing.");
    foreach(var path in maps)
    {
        try { WorldMapCache.LoadBundled(root,int.Parse(Path.GetFileNameWithoutExtension(path))); }
        catch(InvalidDataException error)
        {throw new InvalidDataException($"Could not load {Path.GetFileName(path)}: {error.Message}",error);}
    }
    if(ItemCatalog.Load(root).Find(1191)?.Name!="Ice Quiver" ||
        NpcCatalog.Load(root).Name(694)!="Bird Warchief" ||
        SkillCatalog.Load(root).Count==0 || ClassCatalog.Load(root).Count==0 || QuestCatalog.Load(root).Count==0)
        throw new InvalidDataException("The resource-reference asset catalogs did not decode as expected.");
    var aeven=WorldMapCache.LoadBundled(root,15);
    if(aeven.ResourceAt(51,30) is not {Id:0,Type:0,ItemId:99,Capacity:1} ||
       aeven.ResourceAt(7,82) is not {Id:5,Type:1,ItemId:267,Capacity:2})
        throw new InvalidDataException("Missing Aeven egg or jute node.");
    var art=new WorldArtwork(root);
    var jute=art.Scenery(aeven).Single(e=>e.StockResourceId==5);
    if(jute.Frames!=1 || jute.Width*2!=jute.Sprite?.Width)
        throw new InvalidDataException("Jute stock should not animate.");
    // Crop to the node so neighboring foliage can animate independently.
    var camera=new WorldCamera(7,82,40,72);
    byte[] Stock(int amount,int frame)=>WorldRenderer.Render(aeven,root,camera:camera,artwork:art,
        animationFrame:frame,resourceAmounts:new Dictionary<int,int>{{5,amount}},presentationMilliseconds:0).Rgba;
    if(Stock(0,0).SequenceEqual(Stock(1,0)) || !Stock(1,0).SequenceEqual(Stock(1,1)))
        throw new InvalidDataException("Aeven jute frames must follow stock, not the clock.");
    if(File.ReadAllBytes(Path.Combine(root,"data","maps","00015.emf"))[9]!=62)return maps.Length+10;
    if(art.Npcs.TrackStyle(1)!=2 || art.Npcs.TrackStyle(5)!=1 ||
       WorldMapDirectory.Load(root).Name(15)!="Aeven" ||
       !WorldMapCache.LoadBundled(root,1336).Portals.Any(p=>p is {SharedKeyDoor:true,Key:14,Type:3}) ||
       !WorldMapCache.LoadBundled(root,161).Portals.Any(p=>p is {Type:5,Key:105}))
        throw new InvalidDataException("0.4.61 NPC tracks, destinations or doors were not decoded.");
    byte[] Tracks(int style)=>WorldRenderer.Render(aeven,root,camera:new WorldCamera(44,40,96,96),artwork:art,
        effects:[new WorldSceneEffect(0,44,40,0){FootprintKind=1,FootprintDirection=0,TrackStyle=style}],
        presentationMilliseconds:0).Rgba;
    var boots=Tracks(0);var paws=Tracks(1);var birds=Tracks(2);
    if(boots.SequenceEqual(paws) || boots.SequenceEqual(birds) || paws.SequenceEqual(birds))
        throw new InvalidDataException("Expected distinct snow tracks in Aeven.");
    return maps.Length+18;
 }
 public static int PickingAssets(string root)
 {
  var passed=0;
  void Check(bool value,string name){if(!value)throw new Exception(name);passed++;}
    var art=new WorldArtwork(root);
    // Entity glow intentionally changes non-pickable ground pixels. Isolate
    // body ownership in the same ambient field for both reference images.
    var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data","maps","00001.emf"))) with {EntityLightPercent=0};
    var actor=new WorldActor(42,"Fixture",map.Width/2,map.Height/2,0,0,0,1,0,10,10,new int[9]);
    foreach(var offset in new[]{0.0,.5,1.0})
    {
        var pickingCamera=new WorldCamera(actor.X+offset,actor.Y,320,320);
        var baseline=WorldRenderer.Render(map,root,camera:pickingCamera,artwork:art,presentationMilliseconds:10000);
        var ids=new WorldPicking();
        var visible=WorldRenderer.Render(map,root,[actor],pickingCamera,art,picking:ids,presentationMilliseconds:10000);
        var count=0;
        for(var y=0;y<320;y++)for(var x=0;x<320;x++)
        {
            var id=ids.ActorAt(x,y);if(id==42)count++;
            if(id==0 && !visible.Rgba.AsSpan((y*320+x)*4,4).SequenceEqual(baseline.Rgba.AsSpan((y*320+x)*4,4)))
                throw new Exception("Visible actor pixel missing from picking surface.");
        }
        Check(count>50,"visible actor pixels remain selectable through camera movement and scenery occlusion");
        WorldRenderer.Render(map,root,[actor,actor with {Id=43}],pickingCamera,art,picking:ids,presentationMilliseconds:10000);
        Check(!Enumerable.Range(0,320*320).Any(i=>ids.ActorAt(i%320,i/320)==42),"frontmost overlapping player owns the visible target");
        WorldRenderer.Render(map,root,[],pickingCamera,art,picking:ids,presentationMilliseconds:10000);
        Check(!Enumerable.Range(0,320*320).Any(i=>ids.ActorAt(i%320,i/320)!=0),"departed actor disappears from reused rendered hit surface");
    }
  return passed;
 }
}
