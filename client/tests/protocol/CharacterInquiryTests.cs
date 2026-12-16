using Endless.Apple.Protocol;
internal static class CharacterInquiryTests
{
    internal static async Task<int> RunAsync()
    {
        int checks=0;void Check(bool v,string n){if(!v)throw new Exception(n);checks++;}
        Check(WorldChat.DesktopLocalCommand("#STATS")=="#stats" && WorldChat.DesktopSubmission("#st",WorldChatChannel.Guild,null,null).Channel==WorldChatChannel.Local,"both class commands recognized even from other chat tabs");
        foreach(int team in Enumerable.Range(0,4))
        foreach(int action in Enumerable.Range(0,4))
        {
            var flag=RechargedWorldState.ReadFlagEvent([14,(byte)(action+1),(byte)(team+1),255,.."Scout"u8.ToArray(),255]);
            Check(flag==new WorldEventMessage(action==3?707:708+action,4,"Scout",(action==3?650:711)+team),"capture, return, drop and score flag messages");
        }
        Check(RechargedWorldState.ReadFlagEvent([14,1,1]) is null,"truncated flag receipt");
        byte[] arena=[13,255,.."Scout"u8.ToArray(),255,.."Knight"u8.ToArray(),255,2,254,1,254,1,2,1,9,254,4,254];
        Check(WorldArenaResult.Read(46,arena) is {First:8,Second:3,Winner:null,Message:{Label:646,Prefix:"Knight",Suffix:"Scout"}},"freeze result and team scores");
        Check(WorldArenaResult.Read(3,arena) is {Winner:1,Message:{Label:649,SuffixLabel:651}},"blue team win");
        Check(WorldArenaResult.Read(46,arena[..^1]) is null,"truncated freeze result");
        arena[0]=12;
        Check(WorldArenaResult.Read(3,arena) is {First:null,Message:{Label:312,Prefix:"Scout"},Log:{Label:314,Prefix:"Knight ",Suffix:"Scout"}},"arena winner and elimination without altering team score");
        byte[] roster = [1, ..EoWire.Number(50,2), ..EoWire.Number(4,2), ..EoWire.Number(3,2),
            2, .."Knight"u8.ToArray(), 255, 1, ..EoWire.Number(4,2), ..EoWire.Number(0,2), 255];
        var firstScore = EventScore.Read(53,roster,null,1000)!;
        var renewedScore = EventScore.Read(53,roster,firstScore,2000)!;
        Check(ReferenceEquals(firstScore.Players,renewedScore.Players) && renewedScore.Until == firstScore.Until + 1000,
            "identical score snapshot renews expiry without invalidating roster");
        EoWire.Number(5,2).CopyTo(roster,16);
        var changedScore = EventScore.Read(53,roster,renewedScore,3000)!;
        Check(!ReferenceEquals(renewedScore.Players,changedScore.Players) && changedScore.Players is [EventScoreRow(0,"Knight",5)],
            "updated player points invalidate roster");
        var points = EventScore.Read(40,[1, 51,254, 6,254, 3,254],changedScore,4000)!;
        Check(points.FirstChange == new EventScoreChange(true,4000) &&
            points.SecondChange == new EventScoreChange(false,4000),"score increase and decrease select independent flashes");
        var percentage = EventScore.Read(25,[1, 51,254, 91,254, 91,254],points,4100)!;
        var afterPercentage = EventScore.Read(40,[1, 51,254, 6,254, 3,254],percentage,4200)!;
        Check(afterPercentage.FirstChange == points.FirstChange && afterPercentage.SecondChange == points.SecondChange,
            "percentage display does not replace the point baseline");
        byte[] unsorted = [1, 51,254, 1,254, 1,254, 3,
            .."Low"u8.ToArray(),255, 1,2,254,1,254,255,
            .."High"u8.ToArray(),255, 1,5,254,1,254,255,
            .."Tied"u8.ToArray(),255, 1,5,254,1,254,255];
        var counts = EventScore.Read(53,unsorted,null,5000)!;
        Check(counts.First == 3 && counts.Second == 0 && counts.FirstChange is null &&
            counts.Players is [EventScoreRow(0,"High",4), EventScoreRow(0,"Tied",4), EventScoreRow(0,"Low",1)],
            "headcount does not flash and roster is ranked with stable ties");
        var longerPoints = firstScore.WithPoints(8,5,9000,2000);
        Check(longerPoints.IsVisible(5999) && !longerPoints.IsVisible(6000),
            "new point update cannot extend the independent roster lifetime");
        var shorterPoints = firstScore.WithPoints(8,5,3000,2000);
        var resumedPoints = shorterPoints.WithPoints(8,5,14000,10000);
        Check(!shorterPoints.IsVisible(3000) && resumedPoints.IsVisible(12999) && !resumedPoints.IsVisible(13000),
            "hidden overlay pauses remaining roster time until shown again");
        var world=new RechargedWorldState(42);using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(6));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        void Send(byte[] message)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(message,world.Entered?20:6,true)));
        void Seed(byte a,byte f,byte[] body){var p=RechargedIdentifiers0459.Outgoing(a,f);Send([p.Action,p.Family,..body]);}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);EoWire.Number(100,3).CopyTo(actor,18);EoWire.Number(100,3).CopyTo(actor,21);
        Seed(13,224,[.."Preview"u8.ToArray(),255,..actor,255]);Seed(5,30,[3,4,1,254,254,1,254,254,1,255]);
        int stage=-3,modeReads=0,modeWrites=0,finds=0;world.MapBlocksFastTravel=()=>false;
        peer.Written=frame=>
        {
            var p=RechargedSession.Transform(frame.AsSpan(2),9,false);
            if(p[1]==49 && p[0]==3)
            {
                Check(p.AsSpan(3).SequenceEqual("scout"u8),"official presence request sends the plain character name");
                Send([231,49,.."wrong"u8.ToArray()]);
                Send([(byte)(230+(++finds)),49,.."scout"u8.ToArray()]);
            }
            if(p[1]==77 && p[0]==13)
            {
                Check(p.AsSpan(3).SequenceEqual([(byte)2,..EoWire.Number(3001,2)]),"quest poster acceptance on the session writer");
                Send([231,42,..EoWire.Number(200,2),3]);Send([232,42,2,3]);
            }
            if(p[1]==59 && p[0]==12)
            {
                Check(p.AsSpan(3).SequenceEqual(EoWire.Number(174,2)),"open only the offered loot box");
                Send([12,59,..EoWire.Number(1,2),..Enumerable.Repeat((byte)1,8),..EoWire.Number(25,4),..EoWire.Number(5,2),
                    ..EoWire.Number(120,2),2,..EoWire.Number(17,2),..Enumerable.Repeat((byte)1,8),..EoWire.Number(3,3)]);
            }
            if(p[1]==69 && p[0]==27)
            {
                Check(p.AsSpan(3).SequenceEqual(new byte[]{7,3}),"Bard sends instrument and note as two chars");
                Send([9,69,..EoWire.Number(42,2),1,2,7,3]);
            }
            else if(p[1]==69)
            {
                if(p[0]==28)
                {
                    Check(p.AsSpan(3).SequenceEqual(new byte[]{9,10}),"jukebox tile, no purchase");
                    Send([28,69,..EoWire.Number(55,2)]);
                }
                else
                {
                    Check(p[0]==9 && p.AsSpan(3).SequenceEqual((byte[])[1,1,..EoWire.Number(3,2)]),"selected zero-based jukebox song");
                    Send([27,69,..EoWire.Number(4,2)]);Send([17,69,..EoWire.Number(30,4)]);
                }
            }
            if(p[1]==73)
            {
                Check(p[0]==1 && p.AsSpan(3).SequenceEqual(new byte[]{2,9,10}),"dungeon board mode and tile coordinates");
                var header=Enumerable.Repeat((byte)1,16).ToArray();
                EoWire.Number(24,2).CopyTo(header,6);
                Send([28,73,..header,.."North Tower"u8.ToArray(),255,1,255,1,255,1,255,1,255]);
            }
            if(p[1]==25)
            {
                if(p[0]==5)
                {
                    Check(p.AsSpan(3).SequenceEqual(new byte[]{2}),"open original bounty board");
                    var row=(byte[])[..EoWire.Number(21,2),2,..EoWire.Number(4,2),..EoWire.Number(4,2),1,
                        ..EoWire.Number(400,4),..EoWire.Number(1,2),..EoWire.Number(55,3)];
                    Send([5,25,4,16,2,..row]);
                }
                else
                {
                    Check(p[0]==33 && p.AsSpan(3).SequenceEqual(new byte[]{1}),"claim exact bounty row");
                    Send([33,25,..EoWire.Number(1,2),..Enumerable.Repeat((byte)1,8),..EoWire.Number(55,3),1,..EoWire.Number(5,2),..EoWire.Number(120,2)]);
                }
            }
            if(p[1]==78)
            {
                Check(p[0]==5 && p.AsSpan(3).SequenceEqual(new byte[]{1}),"score inquiry wire");
                Send([53,78,1,..EoWire.Number(50,2),..EoWire.Number(4,2),..EoWire.Number(3,2),2,.."Knight"u8.ToArray(),255,1,..EoWire.Number(4,2),..EoWire.Number(0,2),255]);
            }
            if(p[1]==24 && p[0]==15)
            {
                var category=EoWire.Number(p.AsSpan(3,1));
                if(category==2)
                {
                    Check(EoWire.Number(p.AsSpan(4,2))==111,"NPC lookup ID");
                    Send([232,24,..EoWire.Number(10,2),..EoWire.Number(0,2)]);
                    Send([3,24,3,2,..EoWire.Number(8,2),..EoWire.Number(250,2),1,..EoWire.Number(2,2),..EoWire.Number(4,2),..EoWire.Number(17,2)]);
                }
                else
                {
                    Check(category==3 && p.AsSpan(4).SequenceEqual("Market"u8),"shop name without terminator");
                    Send([3,24,4,7,.."Market"u8.ToArray(),2,..EoWire.Number(14,2),4,5,4,.."Bob"u8.ToArray(),6,.."Aeven"u8.ToArray(),2,..EoWire.Number(8,2),..EoWire.Number(23,3),2,..EoWire.Number(16,2)]);
                }
                return;
            }
            if(p[1]==31)
            {
                Check(p[0]==28 && p.AsSpan(3).SequenceEqual(new byte[]{2}),"class training request");
                Send([28,31,1,..Enumerable.Range(1,7).SelectMany(i=>EoWire.Number(i,2).Concat(EoWire.Number(100*i,4)).Concat(EoWire.Number(i+1,2)).Concat(EoWire.Number(200*i,4)))]);
            }
            if(p[1]==51)
            {
                if(p[0]==5)
                {
                    Check(p.AsSpan(3).SequenceEqual(new byte[]{2}),"group settings read");
                    modeReads++;Send([55,51,1,3,2,2,(byte)(modeReads==1?1:2),1,.."Leader"u8.ToArray()]);
                }
                else{modeWrites++;Check(p[0]==55 && p.AsSpan(3).SequenceEqual(new byte[]{2,2,2}),"personal location edit preserves group options");}
            }
            if(p[1]==47 && p[0] is 30 or 26 or 27)
            {
                if(p[0]==30)
                {
                    Check(p.AsSpan(3).SequenceEqual(new byte[]{1}),"official waypoint button");
                    Send([30,47,2,4,..EoWire.Number(392,2),5,3,2]);
                }
                else
                {
                    Check(p.AsSpan(3).SequenceEqual(new byte[]{4}),"server waypoint ID");
                    Send([p[0],47,4,..EoWire.Number(392,2),..EoWire.Number(p[0]==26?4:2,3),..EoWire.Number(p[0]==26?6:4,3)]);
                }
                return;
            }
            if(p[1]==47){Check(p[0]==5 && p.AsSpan(3).SequenceEqual(new byte[]{1}),"spawn lookup request");Send([20,42,3,81,181,42]);Send([20,42,4,8,3]);Send([6,42,.."Aeven"u8.ToArray()]);}
            if(p[1]==24 && p[0]==5){Check(p[0]==5 && p.AsSpan(3).SequenceEqual(new byte[]{3}),"kill status request");Send([20,42,4,1,1]);Send([5,16,..EoWire.Number(987,4),..EoWire.Number(35,4)]);}
            if(p[1]==71){Check(p[0]==5 && p.AsSpan(3).SequenceEqual(new byte[]{1}),"reputation inquiry");Send([6,71,..Enumerable.Range(1,9).SelectMany(x=>EoWire.Number(x,3))]);}
            if(p[1]==30 && p[0]==28){Check(p[0]==28 && p.AsSpan(3).SequenceEqual((byte[])[..EoWire.Number(0,2),2]),"remote guide uses page one");if(p[0]==28){var hdr=Enumerable.Repeat((byte)1,13).ToArray();hdr[12]=3;Send([28,30,..hdr]);}}
            if(p[1]==30 && p[0]==40)
            {
                Check(p.AsSpan(3).SequenceEqual(new byte[]{2}),"guide roster request");Send([40,30,2,255,3,8,254,1,2,255,.."sample"u8.ToArray(),255]);
            }
            if(p[1]==30 && p[0]==30)
            {
                Check(p.AsSpan(3).SequenceEqual(new byte[]{2}),"guide log list uses page selector");
                Send([30,30,2,255,..EoWire.Number(93,2),2,..EoWire.Number(14,2),255,.."visitor"u8.ToArray(),255,.."guide"u8.ToArray(),255,.."incident"u8.ToArray(),255]);
            }
            if(p[1]==30 && p[0]==8)
            {
                Check(p.AsSpan(3).SequenceEqual((byte[])[3,..EoWire.Number(93,2)]),"guide selects server log ID");
                Send([8,30,..EoWire.Number(93,2),2,2,255,.."Incident"u8.ToArray(),255,.."Visitor"u8.ToArray(),255,.."Report"u8.ToArray(),255,
                    .."Local line"u8.ToArray(),255,.."Global line"u8.ToArray(),255]);
            }
            if(p[1]==30 && p[0]==15)
            {
                Check(p.AsSpan(3).SequenceEqual(new byte[]{255}),"read guide rules");Send([5,30,.."Review agreement"u8.ToArray()]);
            }
        };
        void Update(RechargedWorldState s)
        {
            if(stage==-3 && s.Entered)
            {
                stage=-2;
                Check(WorldChat.DesktopSubmission("#find scout",WorldChatChannel.Guild,null,null).Channel==WorldChatChannel.Local &&
                    !s.RequestPlayerPresence("abc") && !s.RequestPlayerPresence("scout other") && s.RequestPlayerPresence("scout") &&
                    !s.RequestPlayerPresence("other"),"player presence is a validated, single outstanding local command");
            }
            else if(stage==-2 && s.CharacterInquiryResult=="Scout was nowhere to be found.")
            {stage=-1;Check(s.RequestPlayerPresence("scout"),"absence is a settled result");}
            else if(stage==-1 && s.CharacterInquiryResult=="Scout is online and on the same map.")
            {stage=0;Check(s.RequestPlayerPresence("scout"),"same-map result permits a fresh read");}
            else if(stage==0 && s.CharacterInquiryResult=="Scout is online somewhere in this world.")
            {stage++;Check(finds==3 && s.RequestCharacterInquiry(CharacterInquiry.Spawn),"remote presence and subsequent spawn inquiry");}
            else if(stage==1 && s.LastInquiry==CharacterInquiry.Spawn)
            {stage++;Check(s.MapLight==new ServerMapLight(80,180,41) && s.Weather==new MapWeather(7,2) && s.Weather.Active && s.CharacterInquiryResult=="Current spawnpoint: Aeven" && s.RequestCharacterInquiry(CharacterInquiry.Kills),"spawn reply");}
            else if(stage==2 && s.LastInquiry==CharacterInquiry.Kills)
            {stage++;Check(!s.Weather.Active && s.CharacterInquiryResult=="Weekly kills: 35","weekly count uses second integer");Check(s.RequestCharacterInquiry(CharacterInquiry.Reputation),"request reputation");}
            else if(stage==3 && s.LastInquiry==CharacterInquiry.Reputation)
            {stage++;Check(s.CharacterInquiryResult?.Contains("Violation total: 7 (3 warnings, 4 crimes)")==true && s.RequestGuideOffice(),"server reputation and remote guide");}
            else if(stage==4 && s.OpenDesk is {Remote:true})
            {stage++;Check(s.Npcs.Count==0 && s.CanBrowseGuides && s.BrowseGuides(s.OpenDesk!,ShadowList.Guides),"remote guide with server role can list guides");}
            else if(stage==5 && s.ShadowRoster is {} roster)
            {
                stage++;Check(roster.Rows is [ShadowEntry(0,"Sample · Guide · 7")] && s.ReadGuideRules(s.OpenDesk!),"server roster data and explicit rules request");
            }
            else if(stage==6 && s.GuideRulesRevision>0)
            {stage++;Check(s.GuideRulesNote=="Review agreement" && s.RequestCharacterInquiry(CharacterInquiry.ClassProgress),"server agreement suffix and request class stats");}
            else if(stage==7 && s.ClassProgressRows is {} classes)
            {
                stage++;Check(classes.Count==7 && classes[6]==new ClassProgress(7,700,8,1400),"class training/knowledge record ordering");
                Send([17,31,4,..EoWire.Number(4321,4)]);
            }
            else if(stage==8 && s.ClassProgressRows?[2].KnowledgeTotal==4321)
            {
                stage++;Check(s.ClassProgressRows[2].TrainingTotal==300 && s.ClassProgressRows[1].KnowledgeTotal==400,"live knowledge update is isolated to its class");
                s.CloseClassProgress();Send([17,31,4,..EoWire.Number(1234,4)]);Check(s.RequestCharacterInquiry(CharacterInquiry.Score),"request current game score");
            }
            else if(stage==9 && s.VisibleEventScore is {} score)
            {
                stage++;Check(score.First==4 && score.Second==3 && score.Players is [EventScoreRow(0,"Knight",4)] && s.ClassProgressRows is null,"scoreboard snapshot while class window closed");Send([231,72,..EoWire.Number(827,2),..EoWire.Number(111,2),..EoWire.Number(50,3),74,1]);
            }
            else if(stage==10 && s.BossBars is [BossBar(827,111,73,false)])
            {
                stage=101;Send([23,46,..EoWire.Number(827,2)]);
            }
            else if(stage==101 && s.BossBars is [BossBar(827,111,73,false){FlashTicks:>0}])
            {
                stage=102;Send([231,72,..EoWire.Number(827,2),..EoWire.Number(111,2),..EoWire.Number(50,3),68,1]);
            }
            else if(stage==102 && s.BossBars is [BossBar(827,111,67,false){FlashTicks:0}])
            {
                stage=11;Send([231,72,..EoWire.Number(827,2),..EoWire.Number(111,2),..EoWire.Number(50,3),74,2]);
            }
            else if(stage==11 && s.BossBars is [BossBar(827,111,0,true){FlashTicks:0}])
            {stage++;Check(s.RequestNpcLookup(111),"boss health receipt, defeat, then NPC lookup");}
            else if(stage==12 && s.ReferenceLookupReply is {Kind:ReferenceKind.Npc} npc)
            {stage++;Check(s.DropHistory is {MapId:10,Entries.Count:0} && npc.Drops is [ReferenceItem(8,250)] && npc.Respawn==17 && s.RequestShopLookup("Market"),"NPC lookup survives unrelated drop-history packet");}
            else if(stage==13 && s.ReferenceLookupReply is {Kind:ReferenceKind.Shop} shop)
            {stage++;Check(shop.Shop=="Market" && shop.Locations is [ShopLocation(14,3,4,"Bob","Aeven")] && shop.Goods is [ReferenceItem(8,23)] && shop.Crafts is [16],"shop location, goods and crafts");
                Send([10,23,6,..EoWire.Number(358,2),11,12,2,..EoWire.Number(0,2)]);
                Send([10,20,5,9,2,12,13,..EoWire.Number(0,2),.."Camp"u8.ToArray(),255]);}
            else if(stage==14 && s.GroundDevices.Count==2)
            {
                stage++;Check(s.GroundDevices.Any(d=>d.Kind==GroundDeviceKind.Trap && d.Id==5 && d.Graphic==358 && d.X==10 && d.Y==11) &&
                    s.GroundDevices.Any(d=>d.Kind==GroundDeviceKind.Deployment && d.Graphic==8 && d.Label=="Camp"),"official trap batch and FF-delimited deployment");
                Send([36,23,6,11,12]);Send([22,20,5,12,13]);
            }
            else if(stage==15 && s.GroundDevices.Count==0)
            {stage++;Check(s.BrowseGuides(s.OpenDesk!,ShadowList.Logs),"browse guide logs");}
            else if(stage==16 && s.ShadowRoster is {Kind:ShadowList.Logs,Rows:[var row]})
            {stage++;Check(row.Id==93 && !s.ReadGuideLog(s.OpenDesk!,row with {}) && s.ReadGuideLog(s.OpenDesk!,row),"only current log row is selectable");}
            else if(stage==17 && s.GuideLog is {} log)
            {
                stage++;Check(log.Id==93 && log.Chat is ["Visitor> Local line"] && log.Global is ["Visitor> Global line"],"local and global transcripts decoded separately");
                s.CloseNpcDesk();Seed(241,226,[..EoWire.Number(4,2),..EoWire.Number(120,2)]);
                Check(s.OpenBounties(),"open bounty board");
            }
            else if(stage==18 && s.Bounties is {} board)
            {
                stage++;Check(board.ResetHours==3 && board.ResetMinutes==15 && board.Targets is [BountyTarget(21,1,4,4,false,400,1,55)],"bounty snapshot fields");
                Check(!s.ClaimBounty(board with {},0) && s.ClaimBounty(board,0) && !s.ClaimBounty(board,0),"claim current completed row once");
            }
            else if(stage==19 && !s.BountyPending && s.Bounties is {} paid)
            {
                stage++;Check(paid.Targets[0].Claimed && s.Inventory?.Entries is [InventoryEntry(1,55)] && !s.ClaimBounty(paid,0),"confirmed award and collected flag");
                Check(s.RequestDungeonBoard(8,9),"request dungeon board");
            }
            else if(stage==20 && s.DungeonBoard is {} dungeon)
            {
                stage++;Check(dungeon==new DungeonBoard("North Tower",24),"dungeon notice paints original name and level");
                s.CloseDungeonBoard();Check(s.RequestJukebox(8,9),"open jukebox without spending");
            }
            else if(stage==21 && s.Jukebox is {} box)
            {
                stage++;Check(box.Context==55 && s.CanBuySong && !s.RequestSong(box with {},3) && !s.RequestSong(box,20) &&
                    s.RequestSong(box,3) && !s.RequestSong(box,3),"only valid selected song spends once");
            }
            else if(stage==22 && s.Jukebox is null && !s.JukeboxPending)
            {
                stage++;Check(s.Inventory?.Entries is [InventoryEntry(1,30)] && s.MusicCue==new ServerMusicCue(4,true),"server MIDI cue and absolute wallet");
                Send([7,59,2,..EoWire.Number(174,2),..EoWire.Number(1,2),6,.."Bronze chest"u8.ToArray(),255,2,..EoWire.Number(17,2),..EoWire.Number(3,3),3]);
            }
            else if(stage==23 && s.LootBox is {} offer)
            {
                stage++;Check(offer is {Name:"Bronze chest",CostItem:1,Price:5,Prizes:[LootBoxPrize(17,3,2)]} &&
                    !s.RequestLootBox(offer with {}) && s.RequestLootBox(offer) && !s.RequestLootBox(offer),"preview possible prizes, explicit single purchase");
            }
            else if(stage==24 && s.LootBoxResult is {} result)
            {
                stage++;Check(result.Index==0 && result.Item.ItemId==17 && result.Amount==3 && s.Inventory?.Entries is [InventoryEntry(1,25)],
                    "cost receipt updates stack, reveal alone does not award an inventory item");
                s.ViewLootBoxPrizes();Check(s.CanOpenLootBox,"return to prize list");s.CloseLootBox();
                Send([5,76,..EoWire.Number(1501,2),2,2,..EoWire.Number(392,2),..EoWire.Number(100,4),.."Ocean event"u8.ToArray(),255]);
            }
            else if(stage==25 && s.UpcomingEvents is [var entry])
            {
                stage++;Check(entry==new ScheduledEvent("Ocean event",1501,1,true,392,100) && ScheduledEvent.Time(entry.StartsIn)=="1d 01h 01m","schedule uses relative minutes, map and server name");
                Send([23,76,2,..EoWire.Number(30,2),255,.."Ocean event"u8.ToArray()]);
            }
            else if(stage==26 && s.ChatStatus?.Contains("minimum level 30")==true)
            {
                stage++;Seed(241,226,[..EoWire.Number(5,2),..EoWire.Number(120,2),..EoWire.Number(2250,2),..Enumerable.Repeat((byte)1,8),..EoWire.Number(10,4)]);
                Check(s.OpenWaypoints(),"open fast travel");
            }
            else if(stage==27 && s.Waypoints?.Rows is [var locked])
            {
                stage++;Check(locked==new Waypoint(3,392,1,4,2) && !s.ChooseWaypoint(locked with {}) && s.ChooseWaypoint(locked),"review price and unlock current waypoint");
            }
            else if(stage==28 && s.Waypoints?.Rows is [{Unlocked:true} unlocked] && !s.WaypointPending)
            {
                stage++;Check(s.Waystones==6,"confirmed unlock debit");
                s.MapBlocksFastTravel=()=>true;Check(!s.ChooseWaypoint(unlocked),"map prohibits travel");
                s.MapBlocksFastTravel=()=>false;Check(s.ChooseWaypoint(unlocked),"travel with confirmed price");
            }
            else if(stage==29 && !s.WaypointPending)
            {
                stage++;Check(s.Waypoints is null && s.Waystones==4 && !s.OpenGroupSettings(),"travel settles without predicting a new map, no party settings outside party");
                byte[] Member(int key,int id,string name)=>[..EoWire.Number(key,2),..EoWire.Number(id,2),1,1,1,1,1,1,1,..System.Text.Encoding.ASCII.GetBytes(name)];
                Seed(241,225,[..Member(0,42,"Preview"),255,..Member(2,43,"Leader"),255]);
            }
            else if(stage==30 && s.Party?.Members.Count==2){stage++;Check(s.OpenGroupSettings(),"group member can inspect settings");}
            else if(stage==31 && s.GroupOptions is {} mode)
            {
                stage++;Check(!mode.Leader && !mode.CanEditGroup && mode.Limit==2 && !s.SaveGroupSettings(mode,mode.Modes with {SharedDrops=false}) &&
                    s.SaveGroupSettings(mode,mode.Modes with {ShareLocation=true}),"member may change own sharing only");
            }
            else if(stage==32 && !s.GroupSettingsPending)
            {stage++;Check(s.GroupOptions?.Modes.ShareLocation==true && modeReads==2 && modeWrites==1,"server readback confirms the single save");
                s.SkillStatusLookup=id=>id==42?new(2,10000):null;
                Send([30,12,..EoWire.Number(42,2),..EoWire.Number(3,3),3]);
                Send([30,11,6,..EoWire.Number(0,3)]);
            }
            else if(stage==33 && s.ActiveStatuses.Count==2)
            {
                stage++;var buff=s.ActiveStatuses.Single(v=>!v.Server);
                Check(buff.Id==42 && buff.Stacks==2 && buff.ExpiresAt<=s.NowMilliseconds+9700 &&
                    s.ActiveStatuses.Single(v=>v.Server) is {ServerName:"Free Travel",ExpiresAt:long.MaxValue},"skill timer, stack maximum and independent persistent world effect");
                Send([30,12,..EoWire.Number(42,2),..EoWire.Number(1,3),2,255]); // malformed snapshot must preserve both effects
                Send([31,76,4,..EoWire.Number(5,2)]);
            }
            else if(stage==34 && s.MapProgress is {Kind:3})
            {
                stage++;Check(s.ActiveStatuses.Count==2 && s.MapProgress.Title=="Rescued Turtle Hatchlings","reject incomplete status snapshot atomically");
                Send([17,12,..EoWire.Number(42,2),2]);Send([7,76,..EoWire.Number(7,2)]);
            }
            else if(stage==35 && s.MapProgress is {Current:5,Maximum:5})
            {
                stage++;Check(s.ActiveStatuses.Single(v=>!v.Server).Stacks==1,"authoritative stack reduction");
                Send([14,12,..EoWire.Number(42,2),..EoWire.Number(0,2)]);Send([22,11,6]);
            }
            else if(stage==36 && s.ActiveStatuses is [{Server:false,Stacks:2}])
            {
                stage++;Send([35,12]);Send([31,76,1,..EoWire.Number(0,2)]);
            }
            else if(stage==37 && s.ActiveStatuses.Count==0 && s.MapProgress is null)
            {
                stage++;s.SkillUseDefinition=id=>id==10?new(WorldSkillUseMode.Instrument,0):null;
                Seed(241,103,[..EoWire.Number(10,2),..EoWire.Number(0,2)]);
            }
            else if(stage==38 && s.Skills?.Entries.Any(x=>x.Id==10)==true)
            {
                stage++;
                Check(!s.RequestSkill(10),"Bard requires an equipped instrument");
                var conga=new WorldInstrument(6,true);s.EquippedInstrument=_=>conga;
                Check(s.RequestSkill(10) && s.Instrument==conga && !s.PlayInstrument(conga,1) && s.PlayInstrument(conga,2) && !s.PlayInstrument(conga,4),
                    "open percussion keys locally, validate notes, throttle duplicate tap");
            }
            else if(stage==39 && s.Player?.Emote?.Kind==15 && s.TakeInstrumentSounds() is {Length:>0} notes)
            {
                stage++;Check(notes.All(n=>n is {Id:6,Frequency:24600,Bank:WorldSoundBank.Instrument}),"Conga sample at the official second-note frequency");
                s.CloseInstrument();Check(!s.PlayInstrument(new(6,true),4),"closed keyboard rejects input");
                Send([16,4,13,16]);
            }
            else if(stage==40 && s.Player is {X:12,Y:15})
            {
                stage++;Send([231,4,..EoWire.Number(42,2),14,17,255]);
            }
            else if(stage==41 && s.Player is {X:13,Y:16})
            {
                stage++;Send([21,4,4]);
            }
            else if(stage==42 && s.Player is null && s.TransitionPending)
            {
                stage++;Check(s.DisplayPlayer is {X:13,Y:16} && s.GroundDevices.Count==0 && s.Inventory is not null,
                    "refresh discards world identities and preserves confirmed inventory and last display position");
                Seed(13,224,[.."Preview"u8.ToArray(),255,..actor,255]);
            }
            else if(stage==43 && !s.TransitionPending && s.Player is not null)
            {
                stage++;
                Send([10,57,2,6,7,1,..EoWire.Number(10,2),.."Preview"u8.ToArray(),255]);
                Send([10,39,3,2,8,9,1,..EoWire.Number(8,2),.."Ocean"u8.ToArray(),255]);
            }
            else if(stage==44 && s.GroundDevices.Count==2)
            {
                stage++;
                Check(s.GroundDevices.Any(d=>d.Kind==GroundDeviceKind.Portal && d.Graphic==1 && d.Label=="Ocean" && d.X==7 && d.Y==8) &&
                    s.GroundDevices.Any(d=>d.Kind==GroundDeviceKind.Grave && d.Label=="Preview" && d.Id==1 && d.X==5 && d.Y==6),"authoritative portal and grave positions");
                Send([14,39,3,3,8,9,1,..EoWire.Number(25,2),.."Changed"u8.ToArray()]);
                Send([22,39,8,9]);
            }
            else if(stage==45 && s.GroundDevices is [{Kind:GroundDeviceKind.Grave}])
            {
                stage++;Send([52,78,2,254]);Send([52,78,2,254]);Send([231,78,1,3]);Send([23,78,2,5]);Send([43,13,1]);
            }
            else if(stage==46 && s.Hazard is not null && s.EventMessage is {} message)
            {
                stage++;Check(message is {Label:657,SuffixLabel:658,Insert:"4",Seconds:4} && s.Hazard.Kind==0 &&
                    message.Format(id=>id==657?"We need ":" more player(s) to launch the game.")=="We need 4 more player(s) to launch the game.",
                    "minigame waiting count combines translated fragments without disturbing the hazard overlay");
                Check(s.MinigameActivityRevision==1,"activity notice uses raw 52 and throttles repeated announcements");
                Check(s.ArenaBoundaries.Count==12 && s.ArenaBoundaries.Contains(new(34,31,11)) &&
                    s.ArenaBoundaries.Contains(new(39,36,9)) && !s.ArenaBoundaries.Any(t=>t.Graphic==13),
                    "arena center layout omits side boundaries");
                Send([231,78,1,2]);
                Send([16,57,2,..EoWire.Number(42,2),..EoWire.Number(11,1),..EoWire.Number(0,2),..EoWire.Number(45,4)]);
            }
            else if(stage==47 && s.Defeat is {} cause)
            {
                stage++;Check(cause.Kind==11 && s.Player?.Downed==true,"own confirmed spike defeat");
                Check(s.ArenaBoundaries.Count==20 && s.ArenaBoundaries.Contains(new(18,32,13)) &&
                    !s.ArenaBoundaries.Any(t=>t.X>=34),"new arena layout replaces all earlier markers");
                Send([231,78,1,1]);
                Send([23,57,..EoWire.Number(42,2),..EoWire.Number(60,4)]);
            }
            else if(stage==48 && s.Defeat is null && s.Player is {Downed:false,Hp:60})
            {
                stage++;
                Check(s.ArenaBoundaries.Count==0,"arena clear removes every marker");
                s.Apply([21,150,2,..EoWire.Number(42,2)]);
                var appearance=(byte[])actor.Clone();
                appearance[11]=EoWire.Number(16,1)[0];
                s.Apply([13,224,.."Preview"u8.ToArray(),255,..appearance,255]);
                Check(s.Player is {Downed:true,DeathStartedMilliseconds:not null},"current appearance retains a confirmed defeat");
                appearance[11]=EoWire.Number(0,1)[0];
                s.Apply([13,224,.."Preview"u8.ToArray(),255,..appearance,255]);
                Check(s.Defeat is null && s.Player is {Downed:false,DeathStartedMilliseconds:null},
                    "current appearance can clear a defeat when its recovery notification was missed");
                s.QuestItemEligible=id=>id==3001;s.QuestSignAt=(x,y)=>x==40 && y==14?3001:null;
                s.Apply([38,57,2,..Enumerable.Repeat((byte)1,10)]);
                Check(!s.RequestSignQuest(3001,s.SceneRevision+1,40,14) && !s.RequestSignQuest(3001,s.SceneRevision,41,14),"stale poster cannot submit");
                Check(s.RequestSignQuest(3001,s.SceneRevision,40,14) && !s.RequestSignQuest(3001,s.SceneRevision,40,14),"poster submits once without repeat");
            }
            else if(stage==49 && s.MapSwitchValues.Span[200]==2 && s.MapSwitchValues.Span[1]==2)
            {
                stage++;
                s.TakeWorldEffectSoundCues();
                Send([27,70,6,2,254]); // Unknown bank.
                Send([27,70,3,2,254,2]); // Incomplete positional data.
                Send([27,70,3,2,254,3,2,5]);
            }
            else if(stage==50 && s.TakeWorldEffectSoundCues() is {Length:>0} sounds)
            {
                Check(sounds is [{Id:1,Bank:WorldSoundBank.Npc,Frequency:22400} cue] &&
                    Math.Abs(cue.Gain-WorldSoundCue.DistanceGain(2,1,s.Player!.X,s.Player.Y))<0.001,
                    "raw server sound uses the NPC bank, position and pitch");
                Check(s.TakeWorldEffectSoundCues().Length==0,"server sound is a one-shot event");
                stage++;stop.Cancel();
            }
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Update,stop.Token,tick:Update);}
        catch(OperationCanceledException)when(stage==51){}
        catch(OperationCanceledException error){throw new Exception($"Character interaction timed out at stage {stage}.",error);}
        Check(stage==51 && world.BossBars.Count==0 && world.VisibleEventScore is null && world.ClassProgressRows is null && world.OpenDesk is null && world.CharacterInquiryResult is null,"session cleanup");return checks;
    }
}
