using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class QuestTests
{
    public static int Run()
    {
        var count=0;
        void Check(bool value,string message){if(!value)throw new Exception(message);count++;}
        void Reject(Action action){try{action();}catch(InvalidDataException){count++;return;}throw new Exception("Malformed quest update accepted.");}
        var tileWorld=new RechargedWorldState(42);
        var layers=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)new[]{new MapTile(2,0,7),new MapTile(3,0,8)}).ToArray();
        var originalMap=new WorldMap("Secret",5,5,1,layers){RestrictedTiles=new HashSet<(int,int)>{(2,0),(3,0)},TileTypes=new Dictionary<(int,int),int>{{(2,0),10},{(3,0),10}}};
        var effectiveMap=originalMap;var clears=0;
        tileWorld.SceneTileCleared+=(x,y)=>{effectiveMap=effectiveMap.ClearSceneTile(x,y);clears++;};
        byte[] clear=[15,57,..EoWire.Number(2,1),..EoWire.Number(0,1)];
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        Check(session.Decode(RechargedSession.Transform([14,78,..clear[2..]],6,true)).SequenceEqual(clear),"official secret tile-clear header normalization");
        Check(tileWorld.Apply(clear) && clears==1 && effectiveMap.CanWalk(2,0),"server command opens exactly its scene coordinate");
        Check(!originalMap.CanWalk(2,0) && !effectiveMap.CanWalk(3,0),"cached map and adjacent walls stay unchanged");
        Check(Enumerable.Range(0,14).All(i=>effectiveMap.Layers[i].Count==(i is 4 or 8 or 9?1:2)),"only official object and two wall layers clear");
        Check(effectiveMap.CanStep(2,1,2,0,new WorldDoors()) && effectiveMap.TileTypes.GetValueOrDefault((2,0))==0,"shared route edge uses opened collision");
        var opened=effectiveMap;
        Check(tileWorld.Apply([..clear,1,1]) && clears==2 && ReferenceEquals(opened,effectiveMap),"observed six-byte variant ignores official-unused trailer");
        Check(tileWorld.Apply(clear) && ReferenceEquals(opened,effectiveMap),"duplicate clear preserves immutable map identity");
        foreach(var badClear in new byte[][]{clear[..^1],[..clear,1],[15,57,0,1],[15,57,255,1],[15,57,..EoWire.Number(250,1),1]})
            Check(!tileWorld.Apply(badClear) && clears==3 && ReferenceEquals(effectiveMap,opened),"malformed tile-clear cannot change map");
        Check(ReferenceEquals(opened,opened.ClearSceneTile(10,0)) && ReferenceEquals(originalMap,originalMap.ClearSceneTile(-1,0)),"map bounds checked before clone");
        Check(!originalMap.CanWalk(2,0),"loading the cached map for a new scene restores its original restrictions");
        var unnamed=new WorldQuestDialog(1,85,1,1,1,[new(85,"")],[],[]);
        Check(unnamed.Title(_=>"Pocket repair")=="Pocket repair","empty server title uses matching quest catalog name");
        Check(unnamed.Title(_=>null)=="Quest 85","unknown quest title keeps explicit identity");
        Check((unnamed with {Titles=[new(85,"Server title")]}).Title(_=>"Catalog title")=="Server title","nonempty server title takes precedence");
        var personalized=new WorldQuestDialog(1,85,2,3,4,[new(85,"%NAME%'s errand")],["Hello %NAME%, welcome %name%!"],[new(7,"I am %NAME%.")]).ForCharacter("NumberDevil");
        Check(personalized.Pages.Single()=="Hello NumberDevil, welcome NumberDevil!" && personalized.Titles.Single().Title=="NumberDevil's errand" && personalized.Choices.Single()==new QuestChoice(7,"I am NumberDevil."),"character tokens expand across all dialogue text");
        Check(personalized is {NpcDefinitionId:1,QuestId:85,DialogId:2,SessionId:3,ContextId:4},"personalization preserves all reply identities");
        Check(ReferenceEquals(unnamed,unnamed.ForCharacter(null)),"unknown name does not fabricate character identity");
        byte[] journal=[38,57,2,1,1,1,1,1,1,1,1,255,255,
            8,254,4,254,2,11,254,4,254,.."Collect %RITEM_VALNAME%"u8.ToArray(),255,
            4,254,3,254,4,254,255];
        var parsed=WorldQuestJournal.Parse(journal);
        Check(parsed.Entries.Count==1 && parsed.Entries[0] is {QuestId:7,StateId:3,Current:2,Target:3,RequiredItemId:10,RequiredAmount:3},"quest journal retains IDs, objective counts and requirements");
        Check(WorldQuestText.ForCharacter("%NAME%, %GENDER2% and %GENDER% of %CLASS%","Preview",0,"Witch")=="Preview, Missy and Ma'am of Witch","female and class tokens");
        Check(WorldQuestText.ForCharacter("%gender2% / %gender%","Preview",1)=="Mister / Sir","male and case insensitive tokens");
        Check(WorldQuestText.ForCharacter("%CLASS% %GENDER%",null)=="%CLASS% %GENDER%","unknown profile is not invented");
        var kill=parsed.Entries[0] with {Text="%NAME%: Defeat %RKILL_VALNAME% (%rkill_val% %RKILL_NAME%)",RequiredItemId=5,RequiredAmount=9};
        Check(kill.DisplayText(_=>"Wrong item",_=>"Hedgehog","Preview")=="Preview: Defeat 9 Hedgehog (9 Hedgehog)","kill requirement resolves NPC definitions");
        Check(parsed.Entries[0].DisplayText(_=>"Logs")=="Collect 3 Logs","quest journal resolves item text from catalog");
        var requirements=new WorldQuestDialog(2,7,3,123,9,[new(7,"Collect %RITEM_NAME%"),new(8,"Other %RITEM_NAME%")],["%NAME%: bring %RITEM_VALNAME%, defeat %RKILL_VALNAME%."],[new(1,"I have %ritem_val% %ritem_name%.")]);
        var expanded=requirements.ForCharacter("Preview").ForRequirements(parsed.Entries[0],_=>"Logs",_=>"Goats");
        Check(expanded.Pages.Single()=="Preview: bring 3 Logs, defeat 3 Goats." && expanded.Choices.Single().Text=="I have 3 Logs.","NPC dialogue expands current quest requirements by their correct catalog");
        Check(expanded.Titles[0].Title=="Collect Logs" && expanded.Titles[1].Title=="Other %RITEM_NAME%","different offered quest titles never inherit active requirement");
        Check(expanded is {NpcDefinitionId:2,QuestId:7,DialogId:3,SessionId:123,ContextId:9} && expanded.Choices[0].Id==1,"requirement expansion preserves server consent/reply tokens");
        Check(ReferenceEquals(requirements,requirements.ForRequirements(parsed.Entries[0] with {QuestId=8},_=>"Wrong")),"unrelated quest requirement rejected");
        Check(ReferenceEquals(requirements,requirements.ForRequirements(null,_=>"Wrong")),"unknown objective never fabricates required items");
        Check(requirements.ForRequirements(parsed.Entries[0],_=>null).Choices[0].Text=="I have 3 %ritem_name%.","unknown catalog name does not invent requirement identity");
        Reject(()=>WorldQuestJournal.Parse(journal[..^3]));
        Check(WorldQuestJournal.Parse(journal[..13]).Entries.Count==0,"empty server journal clears active quests");
        var objectives=new WorldQuestJournal([new(7,1,"Talk to Creative Caroline.",0,0,0,0,0)]);
        Check(objectives.QuestForNpc("Creative Caroline")==7,"active quest objective selects merchant conversation");
        Check(objectives.QuestForNpc("Creative Carol") is null,"NPC objective match respects name boundaries");
        Check(objectives.QuestForNpc("Danny Dressup") is null,"unrelated merchant keeps normal shop route");
        Check(NpcInteraction.Resolve(false,false,true,"Creative Caroline",objectives)==new NpcInteraction(NpcInteractionKind.Conversation,7),"active merchant objective takes priority over shop");
        Check(NpcInteraction.Resolve(false,true,false,"Creative Caroline",objectives)==new NpcInteraction(NpcInteractionKind.Conversation),
            "quest NPC opens server-selected dialogue instead of guessing a quest from objective text");
        Check(NpcInteraction.Resolve(false,false,true,"Danny Dressup",objectives).Kind==NpcInteractionKind.Shop,"unrelated merchant opens shop");
        Check(NpcInteraction.Resolve(true,true,true,"Creative Caroline",objectives).Kind==NpcInteractionKind.None,"creature never opens quest or shop even with matching objective");
        var state=new RechargedWorldState(42);
        state.Apply(journal);var previous=state.QuestJournal;state.Apply(journal[..^3]);
        Check(ReferenceEquals(previous,state.QuestJournal) && state.QuestJournalStatus is not null,"invalid journal preserves last confirmed entries");
        byte[] descriptor=[2,254,1,1,1,1,1,1,1,1];
        state.Apply([241,226,1,254,71,254,..descriptor,..EoWire.Number(50,4)]);
        byte[] gold=[14,100,..descriptor,..EoWire.Number(100,3),1,254,71,254];
        state.Apply(gold);
        Check(state.Inventory!.Entries.Single().Amount==150,"server gold award adds to confirmed gold stack");
        var item=(byte[])descriptor.Clone();item[0]=11;
        state.Apply([14,100,..item,..EoWire.Number(3,3),4,254,71,254]);
        Check(state.Inventory.Entries.Count==2 && state.Inventory.Entries.Single(e=>e.ItemId==10).Amount==3 && state.Inventory.Weight==3,"quest item award creates stack with confirmed quantity and weight");
        Reject(()=>WorldItemAward.Parse(gold[..^1]));
        var inventory=state.Inventory;
        state.Apply([30,100,..descriptor,..EoWire.Number(150,4),4,254]);
        Check(state.Inventory.Entries.Single(e=>e.ItemId==1).Amount==150,"absolute follow-up does not add gold reward twice");
        byte[] exp=[21,231,3,1,1,1,1,2,..EoWire.Number(100,4),1,1];
        state.Apply(exp);state.Apply(exp);
        Check(state.Experience is {Total:4097152081L,Award:100},"five-byte EXP exceeds Int32 and repeated total never compounds reward");
        byte[] questExp=[21,231,..EoWire.Number(3,1),2,1,1,1,1,..EoWire.Number(25000,4),1,1,..EoWire.Number(85,2),..EoWire.Number(99,3),..EoWire.Number(2,2)];
        var completed=WorldExperience.Parse(questExp);
        Check(completed.QuestId==85 && completed.Notification(id=>id==85?"Example errand":null)=="Quest completed: Example errand · 25,000 EXP","completion reason and explicit quest identity produce notification");
        var awarded=completed with {Reason=2};Check(awarded.Notification(_=>"Example errand")=="Gained 25,000 EXP from Example errand","quest award stays distinct from completion");
        Check((completed with {Award=0}).Notification(_=>"Example errand")=="Quest completed: Example errand","zero EXP completion still notifies without invented reward");
        Check(completed.Notification(_=>null)=="Quest completed: Quest 85 · 25,000 EXP","unknown catalog uses explicit quest identity");
        var noContext=WorldExperience.Parse(questExp[..14]);Check(noContext.QuestId is null && noContext.Notification()=="Quest completed · 25,000 EXP","missing context never assigns a different quest");
        var ordinary=questExp.ToArray();ordinary[2]=EoWire.Number(1,1)[0];Check(WorldExperience.Parse(ordinary).QuestId is null,"non-quest context is not treated as a quest ID");
        var activeBefore=state.QuestJournal;state.Apply(questExp);var first=state.Experience;state.Apply(questExp);
        Check(state.Experience==first && state.Experience!.Total==1 && ReferenceEquals(activeBefore,state.QuestJournal) && state.QuestHistory is null,"quest notice assigns EXP only and never invents completion/history/objective removal");
        Reject(()=>WorldExperience.Parse(questExp[..^1]));
        var prior=state.Experience;Reject(()=>state.Apply(exp[..^1]));
        Check(ReferenceEquals(prior,state.Experience),"invalid EXP update is atomic");
        var bad=(byte[])exp.Clone();bad[3]=254;Reject(()=>WorldExperience.Parse(bad));
        var empty=new RechargedWorldState(42);empty.Apply(gold);
        Check(empty.Inventory is null && empty.InventoryUnsupported,"award never fabricates a missing inventory snapshot");
        state.Apply([38,57,2,1,1,1,1,1,1,1,1,255,255]);
        Check(state.QuestJournal!.Entries.Count==0,"completed quest disappears on confirmed empty journal");
        byte[] header=[.."EQF"u8.ToArray(),1,1,1,1,1,1,1,5,56,1];
        byte[] Record(int id,string name)=>[(byte)(name.Length+1),..System.Text.Encoding.Latin1.GetBytes(name),
            ..EoWire.Number(id,2),..Enumerable.Repeat((byte)1,24),2,2,254,2,254,254,254,1,2,254,2,254,2,16,3,254];
        var catalog=new QuestCatalog();
        catalog.Append([..header,..Record(900,"A distant quest"),..Record(7,"Another quest")]);
        Check(catalog.Count==2 && catalog.Find(900)=="A distant quest" && catalog.Find(7)=="Another quest",
            "quest names use explicit sparse IDs and skip reward/state lists");
        Check(catalog.Rewards(900) is {Experience:0,AdditionalExperience:0} && catalog.Rewards(900)!.PossibleItems.Single()==new QuestRewardItem(1,1),"catalog reads possible rewards independently of state links");
        var rewardRecord=Record(901,"Reward fixture");var meta=1+"Reward fixture".Length;
        EoWire.Number(25000,4).CopyTo(rewardRecord,meta+18);EoWire.Number(1200,4).CopyTo(rewardRecord,meta+22);
        catalog.Append([..header,..rewardRecord]);
        Check(catalog.Rewards(901) is {Experience:25000,AdditionalExperience:1200},"EXP and additional EXP use distinct catalog fields");
        Check(catalog.Rewards(901)!.Describe(_=>"Gold").Contains("Possible: 1× Gold"),"currency resolves through item catalog without treating extra EXP as gold");
        Check(new QuestRewards(1,0,[],[new(2,1)]).Describe(_=>"Hat").Contains("Chance: 1× Hat"),"chance rewards retain their conditional label");
        Check(catalog.Find(1) is null,"unknown quest never borrows another record's name");
        Reject(()=>catalog.Append([..header,..Record(8,"Valid prefix"),..Record(9,"Cut off")[..^1]]));
        Check(catalog.Count==3 && catalog.Find(8) is null,"truncated catalog append is atomic");
        Reject(()=>catalog.Append([..header,..Record(7,"Duplicate")]));
        state.Apply([36,3,.."Come closer to talk."u8.ToArray()]);
        Check(state.ServerNotice=="Come closer to talk." && state.ServerNoticeRevision==1,"server warning retains actual reason without fabricating no-dialogue state");
        state.Apply([36,3,0]);
        Check(state.ServerNoticeRevision==1,"malformed warning does not replace prior notice");
        return count+ConversationDiagnosticTests.Run();
    }
}
