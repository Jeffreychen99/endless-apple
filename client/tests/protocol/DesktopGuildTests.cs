using Endless.Apple.Protocol;

internal static class DesktopGuildTests
{
    internal static async Task<int> RunAsync()
    {
        int checks=0;
        void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
        byte[] header=[..EoWire.Number(348,3),..EoWire.Number(7,3),11,3];
        Check(WorldGuildWelcome.Parse(header) is { Ticket:348,Text:"",ActorRank:2,RequiredMembers:10 },"empty guild welcome");
        foreach(var invalid in new[]{header[..7],new byte[]{0},header.Concat(new byte[]{127}).ToArray()})
        {
            try{WorldGuildWelcome.Parse(invalid);throw new Exception("Malformed guild welcome accepted");}
            catch(InvalidDataException){checks++;}
        }
        Check(WorldGuildInformation.ParseMembers([..header,255,1]).Count==0,"empty member list");
        try{WorldGuildInformation.ParseMembers([..header,255,2,255,1,255,65]);throw new Exception("Accepted truncated member row");}
        catch(InvalidDataException){checks++;}
        var unsorted=new List<byte>(header){255,5,255};
        foreach(var (order,name) in new[]{(4,"Bay"),(2,"Rex"),(2,"Rae"),(2,"Ada")})
        {
            unsorted.AddRange(EoWire.Number(order,1));unsorted.Add(255);
            unsorted.AddRange(System.Text.Encoding.ASCII.GetBytes(name));unsorted.AddRange(new byte[]{255,1,255,255});
        }
        Check(WorldGuildInformation.ParseMembers(unsorted.ToArray()).Select(m=>m.Name).SequenceEqual(new[]{"Ada","Rex","Rae","Bay"}),
            "Windows member list orders by server field then first letter, preserving ties");
        byte[] Profile(byte[] metadata)=>[..header,255,.."EOA"u8.ToArray(),255,.."Explorers"u8.ToArray(),255,
            .."Marin"u8.ToArray(),255,.."2026-09-12"u8.ToArray(),255,.."Ocean guild"u8.ToArray(),255,..metadata,255,.."Captain"u8.ToArray(),255];
        var details=WorldGuildInformation.Parse(Profile([..EoWire.Number(3,1),..EoWire.Number(45200,4),..EoWire.Number(17,2),..EoWire.Number(0,4),4,2,1]));
        Check(details.Banner==new WorldGuildBanner(3,1,0) &&
            WorldGuildInformation.Parse(Profile([1,1,1,1,1,1,1,1,1,1,1,41,2,1])).Banner is null,
            "guild profile decodes the three banner choices and rejects out-of-range values");
        Check(details is {Founder:"Marin",Since:"2026-09-12",Level:3,LevelProgress:45200,BankRating:0} && details.Ranks[0].Title=="captain","guild profile fields and true zero bank rating");
        Check(WorldGuildInformation.Parse(Profile([])) is {Level:null,LevelProgress:null,BankRating:null},"missing metadata stays unknown");
        Check(WorldGuildInformation.Parse(Profile([3,2])) is {Level:2,LevelProgress:null,BankRating:null},"truncated numeric fields stay unknown");
        var clock=new ManualTimeProvider();
        var world=new RechargedWorldState(42,timeProvider:clock){EnableGuildRecruiterPrompts=true,CanVisitGuildMaster=definition=>definition==16};
        using var peer=new SyntheticPeerStream();
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        void Send(byte[] p)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(p,world.Entered?20:6,true)));
        void Seed(byte a,byte f,byte[] payload){var id=RechargedIdentifiers0459.Outgoing(a,f);Send([id.Action,id.Family,..payload]);}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);EoWire.Number(100,3).CopyTo(actor,18);EoWire.Number(100,3).CopyTo(actor,21);
        Seed(13,224,[.."Preview"u8.ToArray(),255,..actor,255]);
        Seed(241,226,[..EoWire.Number(0,2),..EoWire.Number(70,2)]);
        Seed(13,220,[..EoWire.Number(7,2),..EoWire.Number(16,2),5,5,1,255]);
        Send([28,68,..header,.." unsolicited"u8.ToArray(),255]);
        Seed(5,30,[3,4,1,254,254,1,254,254,1,255]);
        int stage=0,opens=0,memberRequests=0,applications=0,approvals=0,departures=0,descriptionReads=0,descriptionWrites=0,rankReads=0,rankWrites=0,assignments=0,invitationAccepts=0,registrations=0,registrationPayments=0,ownershipWrites=0,deposits=0,removals=0,bannerWrites=0;
        peer.Written=frame=>
        {
            var packet=RechargedSession.Transform(frame.AsSpan(2),9,false);
            if(packet[1]!=68)return;
            if(packet[0] is 15 or 17 && EoWire.Number(packet.AsSpan(7,2))==2)
            {
                Check(EoWire.Number(packet.AsSpan(3,4))==348,"rank settings use verified master ticket");
                var text=System.Text.Encoding.Latin1;
                if(packet[0]==17)
                {
                    Check(text.GetString(packet,9,packet.Length-9)=="CaptainÿÿPathfinderÿÿÿÿÿÿRecruitÿÿ","nine titles in place plus terminated empty tenth field");
                    rankWrites++;Send([2,68,..EoWire.Number(19,2)]);
                }
                else
                {
                    Check(packet.AsSpan(9).SequenceEqual("EOA"u8),"rank read uses own tag");
                    if(++rankReads==1)Send([2,68,..EoWire.Number(14,2)]);
                    else Send([53,68,..text.GetBytes(rankWrites==0?"CaptainÿÿScoutÿÿÿÿÿÿRecruitÿ":"CaptainÿÿPathfinderÿÿÿÿÿÿRecruitÿ")]);
                }
                return;
            }
            if(packet[0]==15)
            {
                Check(EoWire.Number(packet.AsSpan(3,4))==348 && EoWire.Number(packet.AsSpan(7,2))==1 && packet.AsSpan(9).SequenceEqual("EOA"u8),"description access uses current ticket and own tag");
                if(++descriptionReads==1)Send([2,68,..EoWire.Number(14,2)]);
                else Send([15,68,..(descriptionWrites==0?"Original"u8.ToArray():descriptionWrites==1?"Retained"u8.ToArray():"Revised"u8.ToArray())]);
                return;
            }
            if(packet[0]==17)
            {
                Check(EoWire.Number(packet.AsSpan(3,4))==348 && EoWire.Number(packet.AsSpan(7,2))==1 && packet.AsSpan(9).SequenceEqual("Revised"u8),"description save has exact official payload");
                descriptionWrites++;Send([2,68,..EoWire.Number(18,2)]);return;
            }
            if(packet[0]==21)
            {
                Check(packet.Length==10 && EoWire.Number(packet.AsSpan(3,4))==348 && packet.AsSpan(7).SequenceEqual("EOA"u8),"official departure uses own guild tag and current ticket");
                if(++departures==1)Send([2,68,..EoWire.Number(1,2)]);else clock.AdvanceTo(100000);return;
            }
            if(packet[0]==27)
            {
                Check(packet.Length==5 && EoWire.Number(packet.AsSpan(3,2))==71,"Windows recruiter accepts only the applicant ID");
                approvals++;
                if(approvals==1)Send([2,68,..EoWire.Number(15,2)]);
                else if(approvals==2)
                {
                    Send([2,68,..EoWire.Number(24,2),1]);
                    Send([2,68,..EoWire.Number(24,2),..EoWire.Number(75,2)]);
                }
                else clock.AdvanceTo(60000);
                return;
            }
            if(packet[0]==22 && stage>=1720)
            {
                Check(EoWire.Number(packet.AsSpan(3,4))==348 && packet.AsSpan(7).SequenceEqual("Reed"u8),"official removal ticket and plain member name");
                removals++;Send([2,68,..EoWire.Number(22,2),.."Other"u8.ToArray()]);
                Send([2,68,..EoWire.Number(removals==1?20:22,2),.."Reed"u8.ToArray()]);return;
            }
            if(packet[0]==22)
            {
                Check(packet.Length==12 && EoWire.Number(packet.AsSpan(3,4))==348 && packet.AsSpan(7).SequenceEqual("Marin"u8),"official join sends ticket and the recruiter name without a terminator");
                if(++applications==1)Send([2,68,..EoWire.Number(10,2)]);
                else if(applications==2)Send([2,68,..EoWire.Number(23,2)]);
                else Send([4,68,..EoWire.Number(42,2),255,.."OLD"u8.ToArray(),255,.."Other"u8.ToArray(),255,.."scout"u8.ToArray(),255]);
                return;
            }
            if(packet[0]==26)
            {
                Check(packet.Length==11 && EoWire.Number(packet.AsSpan(3,4))==348 && EoWire.Number(packet.AsSpan(7,4))==1200,"official deposit uses ticket and four-byte amount");
                if(++deposits==1)Send([25,68,..EoWire.Number(11200,4)]);
                else Send([26,68,..EoWire.Number(2000,4)]);
                return;
            }
            if(packet[0]==12)
            {
                Check(EoWire.Number(packet.AsSpan(3,4))==348 && packet.AsSpan(7).SequenceEqual("Marin"u8),"official transfer ticket and recipient without terminator");
                if(++ownershipWrites==1)Send([2,68,..EoWire.Number(25,2)]);
                else clock.AdvanceTo(250000);
                return;
            }
            if(packet[0] is 1 or 13)
            {
                var paid=packet[0]==13;
                Check(EoWire.Number(packet.AsSpan(3,4))==348 && System.Text.Encoding.Latin1.GetString(packet.AsSpan(7))==
                    (paid?"ÿSEAÿSeafarersÿOcean explorationÿ":"ÿSEAÿseafarersÿ"),"Windows founder packet and field separators");
                if(!paid)
                {
                    registrations++;
                    if(registrations==2){Send([231,68]);Send([2,68,..EoWire.Number(8,2),.."Reed"u8.ToArray()]);}
                    else Send([2,68,..EoWire.Number(registrations==1?5:7,2),..(registrations==1?Array.Empty<byte>():"Members present"u8.ToArray())]);
                }
                else
                {
                    registrationPayments++;Send([2,68,..EoWire.Number(8,2),.."Waiting for members."u8.ToArray()]);
                    Send([13,68,..EoWire.Number(42,2),255,.."SEA"u8.ToArray(),255,.."Seafarers"u8.ToArray(),255,.."Captain"u8.ToArray(),255,..EoWire.Number(976,4),255]);
                }
                return;
            }
            if(packet[0]==3)
            {
                Check(packet.Length==9 && EoWire.Number(packet.AsSpan(3,4))==0x4eea && EoWire.Number(packet.AsSpan(7,2))==71,"invitation acceptance matches Windows builder");
                invitationAccepts++;Send([2,68,..EoWire.Number(16,2)]);clock.AdvanceTo(150000);return;
            }
            if(packet[0]==53)
            {
                Check(EoWire.Number(packet.AsSpan(3,4))==348 && EoWire.Number(packet.AsSpan(7,1))==9 && packet.AsSpan(8).SequenceEqual("Bay"u8),"official rank assignment payload");
                assignments++;return;
            }
            if(packet[0]==40)
            {
                if(packet.AsSpan(7).SequenceEqual("SEA"u8))
                {
                    if(removals<2)Send([40,68,..header,255,3,255,2,255,.."Marin"u8.ToArray(),255,1,255,.."Captain"u8.ToArray(),255,
                        4,255,.."Reed"u8.ToArray(),255,1,255,.."Scout"u8.ToArray(),255]);
                    else Send([40,68,..header,255,2,255,2,255,.."Marin"u8.ToArray(),255,1,255,.."Captain"u8.ToArray(),255]);
                    return;
                }
                Check(packet.Length==10 && EoWire.Number(packet.AsSpan(3,4))==348 && packet.AsSpan(7).SequenceEqual("EOA"u8),"official member-list request");
                memberRequests++;
                if(memberRequests==2){clock.AdvanceTo(20000);return;}
                if(memberRequests==3){Send([40,68,..header,255,1]);return;}
                Send([40,68,..header,255,3,255,2,255,.."Marin"u8.ToArray(),255,1,255,.."captain"u8.ToArray(),255,
                    ..EoWire.Number(assignments>1?9:4,1),255,.."Bay"u8.ToArray(),255,5,255,..(assignments>0?"apprentice"u8.ToArray():"scout"u8.ToArray()),255]);
                return;
            }
            if(packet[0]==7)
            {
                Check(packet.Length==10 && EoWire.Number(packet.AsSpan(3,4))==348 &&
                    packet.AsSpan(7).SequenceEqual(new byte[]{40,24,6}),"Windows banner write contains ticket and three zero-based values");
                bannerWrites++;return;
            }
            if(packet[0]==42)
            {
                if(packet.AsSpan(7).SequenceEqual("SEA"u8))
                {
                    byte[] BannerProfile(string tag,byte letter,byte shape,byte color)=>
                        [42,68,..header,255,..System.Text.Encoding.ASCII.GetBytes(tag),255,.."Seafarers"u8.ToArray(),255,
                        .."Preview"u8.ToArray(),255,255,255,1,1,1,1,1,1,1,1,1,1,1,letter,shape,color,255,.."Captain"u8.ToArray(),255,255,.."Scout"u8.ToArray(),255];
                    if(bannerWrites>0)Send(BannerProfile("OLD",40,24,6));
                    Send(bannerWrites>1?BannerProfile("SEA",40,24,6):BannerProfile("SEA",1,1,1));
                    return;
                }
                if(packet.AsSpan(7).SequenceEqual("ZZZ"u8)){Send([2,68,..EoWire.Number(17,2)]);return;}
                Check(packet.Length==10 && EoWire.Number(packet.AsSpan(3,4))==348 && packet.AsSpan(7).SequenceEqual("EOA"u8),"ticket and plain tag in official lookup");
                foreach(var tag in new[]{"OLD","EOA"})
                    Send([42,68,..header,255,..System.Text.Encoding.ASCII.GetBytes(tag),255,.."Explorers"u8.ToArray(),255,255,255,.."Ocean guild"u8.ToArray(),255,1,254,2,255,.."CAPTAIN"u8.ToArray(),255,255,.."Scout"u8.ToArray(),255,255,255,255,255,255,.."Apprentice"u8.ToArray(),255,.."ignored"u8.ToArray()]);
                return;
            }
            Check(packet[0]==28 && packet.Length==5 && EoWire.Number(packet.AsSpan(3,2))==7,"official guild open uses instance short");
            if(++opens==2){Send([2,68,..EoWire.Number(1,2)]);return;}
            var visitHeader=header.ToArray();if(stage>=172)visitHeader[7]=1;
            Send([28,68,..visitHeader,.."Welcome"u8.ToArray(),255,.."other"u8.ToArray(),255]);
        };
        WorldGuildWelcome? priorGuild=null;
        void Update(RechargedWorldState s)
        {
            if(!s.Entered)return;
            if(stage==0)
            {
                stage=1;Check(s.GuildWelcome is null && !s.RequestGuildMaster(12),"unsolicited response and unknown NPC ignored");
                Check(s.RequestGuildMaster(7) && !s.RequestGuildMaster(7),"open once");
            }
            else if(stage==1 && s.GuildWelcome is {} reply)
            {
                Check(reply is {Ticket:348,Text:"Welcome"} && opens==1,"matched response consumes only first text field");
                stage=2;Check(!s.RequestGuildInformation("LONG") && s.RequestGuildInformation("eoa") && !s.RequestGuildInformation("NEW"),"valid tag and single outstanding query");
            }
            else if(stage==2 && s.GuildInformation is {} info)
            {
                Check(info is {Tag:"EOA",Name:"Explorers",Description:"Ocean guild"},"reply matches queried tag");
                Check(info.Ranks is [{Position:1,Title:"captain"},{Position:3,Title:"scout"},{Position:9,Title:"apprentice"}],"rank slots, case and nine-slot limit");
                stage=3;Check(s.RequestGuildMembers() && !s.RequestGuildMembers(),"single member request for the current profile");
            }
            else if(stage==3 && s.GuildInformation?.Members is {} members)
            {
                Check(members is [{Name:"Marin",Rank:"captain",Activity:0},{Name:"Bay",Rank:"scout",Activity:4}],"member names, ranks and activity");
                stage=4;Check(s.RequestGuildMembers(),"refresh open roster");
            }
            else if(stage==4 && !s.GuildLookupPending)
            {
                Check(!s.RequestGuildMembers(),"timed-out untagged roster must drain");
                stage=5;Send([40,68,..header,255,1]);
            }
            else if(stage==5 && s.GuildIssue is null)
            {
                Check(s.GuildInformation?.Members?.Count==2 && s.RequestGuildMembers(),"late reply discarded before new lookup");
                stage=6;
            }
            else if(stage==6 && s.GuildInformation?.Members?.Count==0)
            {
                var profile=s.GuildInformation!;
                Check(!s.RequestGuildRecruitment(profile,"Bo") && !s.RequestGuildRecruitment(profile with {Name="Other"},"Marin"),"invalid recruiter and outdated confirmation discarded");
                stage=61;Check(s.RequestGuildRecruitment(profile,"Marin") && !s.RequestGuildRecruitment(profile,"Marin"),"one deliberate application only");
            }
            else if(stage==61 && s.GuildApplicationStatus=="The recruiter must be in the same room.")
            {
                Check(applications==1 && s.CanApplyToGuild,"explicit server refusal permits a new request");
                stage=621;Check(s.RequestGuildRecruitment(s.GuildInformation!,"Marin"),"player submits again");
            }
            else if(stage==621 && s.GuildApplicationStatus=="The guild could not accept the application. Check with the recruiter.")
            {
                Check(applications==2 && s.CanApplyToGuild,"server cannot-accept response clears the applicant review");
                stage=62;Check(s.RequestGuildRecruitment(s.GuildInformation!,"Marin"),"player can apply again after a confirmed refusal");
            }
            else if(stage==62 && s.GuildApplicationStatus?.StartsWith("Request sent to Marin.")==true)
            {
                stage=622;Check(!s.CanApplyToGuild && !s.RequestGuildRecruitment(s.GuildInformation!,"Marin"),"a request awaiting admission cannot replay");
                clock.AdvanceTo(clock.GetTimestamp()+12000);
            }
            else if(stage==622 && s.GuildApplicationStatus?.StartsWith("Guild application is unconfirmed.")==true)
            {
                Check(applications==3 && s.OwnGuildTag is null && !s.CanApplyToGuild,"an unanswered application remains pending without resend or membership");
                stage=63;
                Send([4,68,..EoWire.Number(42,2),255,.."EOA"u8.ToArray(),255,.."Explorers"u8.ToArray(),255,.."scout"u8.ToArray(),255]);
            }
            else if(stage==63 && s.GuildApplicationStatus=="Accepted into Explorers [EOA].")
            {
                Check(applications==3 && !s.CanApplyToGuild,"confirmed admission cannot be sent again");
                stage=631;Check(s.RequestGuildMembers(),"load own guild members after joining");
            }
            else if(stage==631 && s.GuildInformation?.Members?.Count==2)
            {
                stage=632;Send([233,68,.."Bay"u8.ToArray(),255,1,.."invalid"u8.ToArray(),255]);
                Send([233,68,.."bay"u8.ToArray(),255,..EoWire.Number(2,1),.."Navigator"u8.ToArray(),255]);
            }
            else if(stage==632 && s.GuildInformation?.Members?.Last() is {Rank:"Navigator",RankPosition:2})
            {
                Check(s.GuildInformation.Members.Last() is {Name:"Bay",Activity:4},"live rank update preserves member identity and activity");
                stage=633;Send([232,68,.."MARIN"u8.ToArray()]);
            }
            else if(stage==633 && s.GuildInformation?.Members?.Count==1)
            {
                Check(s.GuildInformation.Members.Single().Name=="Bay","live removal only removes matching member");
                stage=7;Check(s.RequestGuildInformation("ZZZ"),"missing guild lookup");
            }
            else if(stage==7 && s.GuildIssue is not null)
            {
                Check(!s.GuildLookupPending && s.GuildIssue=="No guild found for ZZZ." && s.GuildInformation is null,"official no-result reply releases lookup immediately");
                priorGuild=s.GuildWelcome;stage=71;Send([29,68,1]);
            }
            else if(stage==71 && s.GuildWelcome is {} reset && !ReferenceEquals(reset,priorGuild))
            {
                Check(reset.Ticket==priorGuild?.Ticket && s.GuildInformation is null && s.OwnGuildTag=="EOA",
                    "reset keeps the server visit and membership, discards previous view");
                stage=72;Send([29,68,2]);
            }
            else if(stage==72 && s.GuildWelcome is null)
            {
                Check(!s.RequestGuildInformation("EOA") && s.GuildInformation is null && s.OwnGuildTag=="EOA",
                    "server close invalidates only the interaction ticket");
                stage=8;Check(s.RequestGuildMaster(7),"new Guild Master interaction");
            }
            else if(stage==8 && s.GuildIssue is not null)
            {
                Check(s.GuildWelcome is null && s.GuildIssue=="Guild Master is busy. Try again shortly.","busy guild reply is reported");
                stage=9;Send([2,68,..EoWire.Number(13,2),..EoWire.Number(70,2),0]);
                Send([2,68,..EoWire.Number(13,2),..EoWire.Number(69,2),.."First"u8.ToArray()]);
            }
            else if(stage==9 && s.RecruiterOffer is {} first)
            {
                Check(first is {ApplicantId:69,Name:"First"} && !s.DecideRecruitment(first with {},true),"stale review rejected");
                Check(s.DecideRecruitment(first,false) && s.RecruiterOffer is null && approvals==0,"decline does not send");
                stage=10;Send([2,68,..EoWire.Number(13,2),..EoWire.Number(71,2),.."Visitor"u8.ToArray()]);
            }
            else if(stage==10 && s.RecruiterOffer is {} offer)
            {
                Check(s.DecideRecruitment(offer,true) && !s.DecideRecruitment(offer,true),"only one approval");
                stage=11;
            }
            else if(stage==11 && s.RecruiterStatus=="The guild account has insufficient funds.")
            {
                Check(approvals==1,"server refusal did not replay approval");
                stage=12;Send([2,68,..EoWire.Number(13,2),..EoWire.Number(71,2),.."Visitor"u8.ToArray()]);
            }
            else if(stage==12 && s.RecruiterOffer is {} renewed)
            {
                Check(s.DecideRecruitment(renewed,true),"new explicit review after refusal");stage=121;
            }
            else if(stage==121 && s.RecruiterStatus=="The guild has reached its capacity of 75 members.")
            {
                Check(approvals==2,"server capacity releases the approval without replay");
                stage=122;Send([2,68,..EoWire.Number(13,2),..EoWire.Number(71,2),.."Visitor"u8.ToArray()]);
            }
            else if(stage==122 && s.RecruiterOffer is {} afterCapacity)
            {
                Check(s.DecideRecruitment(afterCapacity,true),"a fresh offer can be reviewed after capacity refusal");stage=13;
            }
            else if(stage==13 && s.RecruiterStatus?.Contains("unconfirmed")==true)
            {
                Check(approvals==3 && s.RecruiterOffer is null,"timeout does not resend or assume success");
                stage=131;Send([2,68,..EoWire.Number(16,2)]);
            }
            else if(stage==131 && s.RecruiterStatus=="Visitor was accepted into the guild.")
            {
                Check(approvals==3 && s.RecruiterOffer is null,"server confirmed the accepted applicant");stage=14;
                Check(s.RequestGuildMaster(7),"open Guild Master for departure");
            }
            else if(stage==14 && s.GuildWelcome is not null)
            {
                stage=141;Check(s.RequestGuildDescription() && !s.RequestGuildDescription(),"one description access check");
            }
            else if(stage==141 && s.DescriptionStatus=="Your guild rank does not allow editing the description.")
            {
                stage=142;Check(s.DescriptionDraft is null && descriptionWrites==0 && s.RequestGuildDescription(),"no editor on refusal, explicit retry");
            }
            else if(stage==142 && s.DescriptionDraft is {} draft)
            {
                Check(draft.Text=="Original" && !s.SaveGuildDescription(draft with {}, "Revised") &&
                    !s.SaveGuildDescription(draft,new string('x',241)) && !s.SaveGuildDescription(draft,"bad\u00ff"),"stale, oversized or delimiter-containing changes rejected");
                stage=143;Check(s.SaveGuildDescription(draft,"Revised") && !s.SaveGuildDescription(draft,"Revised"),"single reviewed save");
            }
            else if(stage==143 && s.DescriptionStatus=="The server returned a different guild description.")
            {
                Check(descriptionWrites==1 && s.RequestGuildDescription(),"acknowledgment alone cannot confirm save");
                stage=144;
            }
            else if(stage==144 && s.DescriptionDraft is {} retained)
            {
                s.CancelGuildDescription(retained);
                Check(retained.Text=="Retained" && !s.SaveGuildDescription(retained,"Revised") && s.RequestGuildDescription(),"canceled draft cannot save");
                stage=145;
            }
            else if(stage==145 && s.DescriptionDraft is {} retry)
            {
                Check(s.SaveGuildDescription(retry,"Revised"),"player can save a freshly opened draft");
                stage=146;
            }
            else if(stage==146 && s.DescriptionStatus=="Guild description saved.")
            {
                Check(s.RequestGuildRanks(),"request rank settings");stage=147;
            }
            else if(stage==147 && s.DescriptionStatus=="Your guild rank does not allow editing the rank titles.")
            {
                Check(s.RanksDraft is null && rankWrites==0 && s.RequestGuildRanks(),"refused read cannot open rank editor");stage=148;
            }
            else if(stage==148 && s.RanksDraft is {} ranks)
            {
                Check(ranks.Titles.Count==9 && ranks.Titles[1]=="" && ranks.Titles[8]=="Recruit","sparse rank slots kept");
                var edited=ranks.Titles.ToArray();edited[2]=new string('x',17);
                Check(!s.SaveGuildRanks(ranks,edited) && !s.SaveGuildRanks(ranks,ranks.Titles),"oversize and unchanged drafts rejected");
                edited[2]="Pathfinder";
                Check(!s.SaveGuildRanks(ranks with {},edited) && s.SaveGuildRanks(ranks,edited) && !s.SaveGuildRanks(ranks,edited),"single explicit write for reviewed ranks");stage=149;
            }
            else if(stage==149 && s.DescriptionStatus=="Guild rank titles saved." && s.GuildWelcome is not null)
            {
                stage=1500;Check(s.RequestGuildInformation("EOA"),"read own guild for assignment");
            }
            else if(stage==1500 && s.GuildInformation is not null){stage=1501;Check(s.RequestGuildMembers(),"load current guild roster");}
            else if(stage==1501 && s.GuildInformation is {Members:not null} profile)
            {
                Check(!s.RequestMemberRank(profile,"Bay",1) && !s.RequestMemberRank(profile,"Bay",4) && !s.RequestMemberRank(profile,"Marin",9) &&
                    !s.RequestMemberRank(profile,"Absent",9) && !s.RequestMemberRank(profile with {},"Bay",9),"rank restrictions and roster identity checked");
                stage=1502;Check(s.RequestMemberRank(profile,"bay",9) && !s.RequestMemberRank(profile,"Bay",9),"single reviewed assignment");
            }
            else if(stage==1502 && s.DescriptionStatus=="Roster shows Bay at rank 4 (apprentice). Rank 9 unconfirmed.")
            {
                Check(assignments==1 && s.GuildInformation?.Members?.Last() is {RankPosition:4,Rank:"apprentice"},"a matching title cannot confirm an unchanged numeric rank");
                stage=1503;Check(s.RequestMemberRank(s.GuildInformation!,"Bay",9),"player reviews a fresh attempt");
            }
            else if(stage==1503 && s.DescriptionStatus=="Bay now holds rank 9 (apprentice)." && s.GuildWelcome is {} master)
            {
                Check(assignments==2,"assignment verified by a fresh roster");
                Check(descriptionWrites==2 && descriptionReads==6,"save checked against fresh server text");
                Check(s.OwnGuildTag=="EOA" && s.CanLeaveGuild && !s.RequestGuildDeparture(master,"XYZ") &&
                    !s.RequestGuildDeparture(master with {}, "EOA"),"membership and original review must match");
                stage=15;Check(s.RequestGuildDeparture(master,"EOA") && !s.RequestGuildDeparture(master,"EOA"),"single explicit departure");
            }
            else if(stage==15 && s.DepartureStatus=="Guild Master is busy. Try again shortly.")
            {
                Check(descriptionWrites==2 && descriptionReads==6,"save checked against fresh server text");
                Check(s.OwnGuildTag=="EOA" && s.CanLeaveGuild && s.RequestGuildDeparture(s.GuildWelcome!,"EOA"),"server refused departure, fresh confirmation allowed");stage=151;
            }
            else if(stage==151 && s.DepartureStatus?.Contains("unconfirmed")==true)
            {
                Check(departures==2 && s.OwnGuildTag=="EOA" && !s.CanLeaveGuild,"timeout preserves membership without replay");
                stage=16;Send([21,68]);
            }
            else if(stage==16 && s.DepartureStatus=="You left EOA.")
            {
                Check(departures==2 && s.OwnGuildTag is null && !s.CanLeaveGuild,"server departure clears membership");
                stage=160;Send([1,68,..EoWire.Number(42,2),.."Self"u8.ToArray()]);
                Send([1,68,..EoWire.Number(70,2),0]);
                Send([1,68,..EoWire.Number(71,2),.."Visitor"u8.ToArray()]);
            }
            else if(stage==160 && s.RecruiterOffer is {} invite)
            {
                Check(invite is {IsInvitation:true,ApplicantId:71,Name:"Visitor"} && s.DecideRecruitment(invite,false) && invitationAccepts==0,"decline an invitation locally");
                stage=161;Send([1,68,..EoWire.Number(71,2),.."Visitor"u8.ToArray()]);
            }
            else if(stage==161 && s.RecruiterOffer is {} next)
            {
                stage=162;Check(s.DecideRecruitment(next,true) && !s.DecideRecruitment(next,true),"only the reviewed invitation is accepted once");
            }
            else if(stage==162 && s.RecruiterStatus?.StartsWith("Guild membership remains unconfirmed.")==true)
            {
                Check(s.OwnGuildTag is null && invitationAccepts==1,"sending and unrelated recruiter success cannot confirm admission");
                stage=164;Send([2,68,..EoWire.Number(8,2),.."Waiting for more members."u8.ToArray()]);
            }
            else if(stage==164 && s.GuildApplicationStatus=="Waiting for more members.")
            {
                Check(s.OwnGuildTag is null,"formation progress is not admission");
                stage=163;Send([13,68,..EoWire.Number(71,2),255,.."SEA"u8.ToArray(),255,.."Seafarers"u8.ToArray(),255]);
            }
            else if(stage==163 && s.OwnGuildTag=="SEA")
            {
                Check(s.RecruiterStatus=="Accepted into Seafarers [SEA]." && invitationAccepts==1,"delayed admission confirms invitation without resending");
                stage=165;Send([13,68,..EoWire.Number(42,2),255,.."BAD"u8.ToArray(),255,.."Incomplete"u8.ToArray(),255,.."Captain"u8.ToArray(),255]);
                Send([2,68,..EoWire.Number(8,2),.."Founding confirmation."u8.ToArray()]);
            }
            else if(stage==165 && s.GuildApplicationStatus=="Founding confirmation.")
            {
                Check(s.OwnGuildTag=="SEA" && s.Inventory?.Entries.All(x=>x.ItemId!=1)==true,"incomplete founder balance cannot change membership or inventory");
                stage=166;Send([13,68,..EoWire.Number(42,2),255,.."BAY"u8.ToArray(),255,.."Bay Guild"u8.ToArray(),255,.."Captain"u8.ToArray(),255,..EoWire.Number(983,4),255]);
            }
            else if(stage==166 && s.GuildApplicationStatus=="Founded Bay Guild [BAY].")
            {
                Check(s.OwnGuildTag=="BAY" && s.Inventory?.Entries.Single(x=>x.ItemId==1).Amount==983 && invitationAccepts==1,"founder receipt installs absolute balance");
                stage=167;Send([21,68]);
            }
            else if(stage==167 && s.OwnGuildTag is null && s.GuildWelcome is {} founderMaster)
            {
                var founderDraft=new GuildRegistration(founderMaster,"SEA","seafarers","Ocean exploration");
                Check(founderMaster.RegistrationFee==7 && !s.BeginRegistration(founderDraft with {Tag="A"}) && !s.BeginRegistration(founderDraft with {Name="Other"}) &&
                    !s.BeginRegistration(founderDraft with {Master=founderMaster with {}}),"invalid application and stale visit rejected");
                stage=168;Check(s.BeginRegistration(founderDraft) && !s.BeginRegistration(founderDraft),"single application");
            }
            else if(stage==168 && s.GuildApplicationStatus=="That guild name or tag already exists.")
            {
                stage=169;Check(s.BeginRegistration(new(s.GuildWelcome!,"SEA","seafarers","Ocean exploration")),"server refusal permits a fresh form");
            }
            else if(stage==169 && s.FormationWait is {Updates.Count:2} waiting)
            {
                Check(waiting is {Name:"seafarers",RequiredMembers:10} && waiting.Updates.SequenceEqual(new[]{s.Player!.Name,"Reed"}) &&
                    s.OwnGuildTag is null && registrationPayments==0,"server wait and participant text never spend funds or grant membership");
                stage=1691;Send([2,68,..EoWire.Number(7,2),.."Members present"u8.ToArray()]);
            }
            else if(stage==1691 && s.RegistrationQuote is {} quote)
            {
                Check(quote.ConfirmationText=="Members present" && registrationPayments==0 && !s.DecideRegistration(quote with {},true) && s.DecideRegistration(quote,false) &&
                    !s.DecideRegistration(quote,true),"stale quote rejected and cancel does not pay");
                stage=170;Check(s.FormationWait is null && s.BeginRegistration(quote),"new explicit application after cancel");
            }
            else if(stage==170 && s.RegistrationQuote is {} quote2)
            {
                stage=171;Check(s.DecideRegistration(quote2,true) && !s.DecideRegistration(quote2,true),"pay once after fee review");
            }
            else if(stage==171 && s.GuildApplicationStatus=="Founded Seafarers [SEA].")
            {
                Check(registrations==3 && registrationPayments==1 && s.Inventory?.Entries.Single(x=>x.ItemId==1).Amount==976 &&
                    s.OwnGuildTag=="SEA" && !s.CanRegisterGuild,"formation reconciles founder payment and membership");
                Check(!s.CanTransferGuildOwnership,"prior non-founder visit cannot transfer");
                stage=172;s.CloseGuildMaster();Check(s.RequestGuildMaster(7),"refresh rank at the Guild Master");
            }
            else if(stage==172 && s.GuildWelcome is {} ownerMaster)
            {
                Check(s.MustTransferBeforeLeaving && !s.CanLeaveGuild && !s.RequestGuildDeparture(ownerMaster,"SEA") && departures==2,"founder cannot send a leave request");
                Check(s.CanTransferGuildOwnership && !s.RequestGuildOwnershipTransfer(ownerMaster with {},"SEA","Marin") &&
                    !s.RequestGuildOwnershipTransfer(ownerMaster,"XYZ","Marin") && !s.RequestGuildOwnershipTransfer(ownerMaster,"SEA","Preview"),
                    "current founder, tag and distinct recipient required");
                stage=1720;Check(s.RequestGuildInformation("SEA"),"load founder's own profile");
            }
            else if(stage==1720 && s.GuildInformation is {Tag:"SEA"})
            {
                stage=1721;Check(s.RequestGuildMembers(),"load removal candidates");
            }
            else if(stage==1721 && s.GuildInformation is {Members.Count:2} list)
            {
                Check(s.CanRemoveGuildMember && !s.RequestGuildRemoval(list,"Marin") && !s.RequestGuildRemoval(list,"Preview") &&
                    !s.RequestGuildRemoval(list,"Other") && !s.RequestGuildRemoval(list with {},"Reed"),"protect founder, leaders and stale roster review");
                Check(s.CanAssignMemberRank,"founder has assignment authority");
                var replacement=new WorldGuildBanner(39,23,5);
                Check(s.CanEditGuildBanner && !s.RequestGuildBanner(list with {},replacement) &&
                    !s.RequestGuildBanner(list,new(40,0,0)) && !s.RequestGuildBanner(list,new(0,0,0)),
                    "banner editing requires current own profile and changed choices in range");
                stage=17211;
                Check(s.RequestGuildBanner(list,replacement) && !s.RequestGuildBanner(list,replacement),"one explicit banner write");
            }
            else if(stage==17211 && s.DescriptionStatus=="The server did not confirm the selected guild banner.")
            {
                Check(bannerWrites==1 && s.GuildInformation is {Tag:"SEA",Banner:{Letter:0},Members.Count:2},"unrelated or unchanged profile never confirms banner");
                stage=17212;Check(s.RequestGuildBanner(s.GuildInformation!,new(39,23,5)),"new review after confirmed unchanged profile");
            }
            else if(stage==17212 && s.DescriptionStatus=="Guild banner updated.")
            {
                Check(bannerWrites==2 && s.GuildInformation is {Tag:"SEA",Banner:{Letter:39,Shape:23,Color:5},Members.Count:2},
                    "confirmed banner matches all choices and keeps the roster");
                stage=1800;
                var doll=Enumerable.Repeat((byte)1,301).ToArray();EoWire.Number(42,2).CopyTo(doll,0);
                Seed(2,227,[.."Preview"u8.ToArray(),255,255,255,255,255,.."Previous"u8.ToArray(),255,255,255,..doll]);
                Send([3,68,..EoWire.Number(6,1),.."Scout"u8.ToArray()]);
            }
            else if(stage==1800 && s.OwnGuildRankTitle=="Scout")
            {
                Check(s.Paperdoll is {PlayerId:42,Rank:"Scout"} && s.OwnGuildRank==6 && !s.CanAssignMemberRank && !s.CanTransferGuildOwnership && !s.CanRemoveGuildMember && !s.CanEditGuildBanner,"demotion takes effect in open guild window");
                stage=1801;Send([3,68,0,65]);Send([3,68,..EoWire.Number(2,1),.."Navigator"u8.ToArray()]);
            }
            else if(stage==1801 && s.OwnGuildRankTitle=="Navigator")
            {
                Check(s.CanAssignMemberRank && !s.CanTransferGuildOwnership && !s.CanRemoveGuildMember,"promotion restores only the allowed controls");
                stage=1802;Send([3,68,..EoWire.Number(1,1),.."Captain"u8.ToArray()]);
            }
            else if(stage==1802 && s.OwnGuildRankTitle=="Captain")
            {
                Check(s.CanLeaveGuild && !s.MustTransferBeforeLeaving && s.CanAssignMemberRank && s.CanRemoveGuildMember && !s.CanTransferGuildOwnership,"leader may remove members but cannot transfer ownership");
                stage=1803;Send([3,68,..EoWire.Number(0,1),.."Founder"u8.ToArray()]);
            }
            else if(stage==1803 && s.OwnGuildRankTitle=="Founder" && s.GuildInformation is {} listAgain)
            {
                Check(s.CanTransferGuildOwnership,"server founder rank restores ownership control");
                stage=1722;Check(s.RequestGuildRemoval(listAgain,"Reed") && !s.RequestGuildRemoval(listAgain,"Reed"),"single reviewed removal");
            }
            else if(stage==1722 && s.DescriptionStatus=="Reed is a guild leader and cannot be removed.")
            {
                Check(removals==1 && s.GuildInformation?.Members?.Count==2,"unrelated success and server refusal preserve roster");
                stage=1723;Check(s.RequestGuildRemoval(s.GuildInformation!,"Reed"),"new explicit request after refusal");
            }
            else if(stage==1723 && s.DescriptionStatus=="Reed was removed from the guild." && s.GuildInformation?.Members?.Count==1)
            {
                Check(removals==2 && s.GuildInformation.Members[0].Name=="Marin","authoritative named confirmation and refreshed roster");
                var confirmedMaster=s.GuildWelcome!;
                stage=173;Check(s.RequestGuildOwnershipTransfer(confirmedMaster,"SEA","Marin") &&
                    !s.RequestGuildOwnershipTransfer(confirmedMaster,"SEA","Marin"),"explicit ownership request sends once");
            }
            else if(stage==173 && s.DescriptionStatus=="Marin must already be a guild leader.")
            {
                stage=174;Check(ownershipWrites==1 && s.RequestGuildOwnershipTransfer(s.GuildWelcome!,"SEA","Marin"),"refusal keeps ownership with founder");
            }
            else if(stage==174 && s.DescriptionStatus?.Contains("ownership transfer request is unconfirmed")==true)
            {
                Check(ownershipWrites==2 && !s.CanTransferGuildOwnership,"uncertain ownership cannot be replayed");
                stage=175;Send([2,68,..EoWire.Number(26,2)]);
            }
            else if(stage==175 && s.DescriptionStatus=="Guild ownership transferred to Marin.")
            {
                Check(!s.CanTransferGuildOwnership && s.OwnGuildTag=="SEA" && ownershipWrites==2,"late receipt confirms transfer without leaving guild");
                stage=176;Seed(241,226,[..EoWire.Number(0,2),..EoWire.Number(70,2),..EoWire.Number(1,2),1,1,1,1,1,1,1,1,..EoWire.Number(4500,4)]);
            }
            else if(stage==176 && !s.GuildLookupPending && s.GuildWallet==4500 && s.GuildWelcome is {} bankMaster)
            {
                Check(s.CanDepositGuildEons && !s.RequestGuildDeposit(bankMaster,"SEA",999,4500) && !s.RequestGuildDeposit(bankMaster,"SEA",4501,4500)
                    && !s.RequestGuildDeposit(bankMaster,"SEA",1200,4499) && !s.RequestGuildDeposit(bankMaster with {},"SEA",1200,4500),"funds, reviewed wallet, ticket and minimum checked");
                stage=1761;Send([25,68,..EoWire.Number(0,4)]);
            }
            else if(stage==1761 && s.GuildBankBalance==0 && s.GuildWelcome is {} currentBankMaster)
            {
                Check(s.GuildWallet==4500 && deposits==0,"zero guild bank report is independent of personal wallet and sends no deposit");
                stage=177;Check(s.RequestGuildDeposit(currentBankMaster,"SEA",1200,4500) && !s.RequestGuildDeposit(currentBankMaster,"SEA",1200,4500),"deposit once");
            }
            else if(stage==177 && s.GuildBankBalance==11200)
            {
                Check(s.GuildWallet==4500 && !s.CanDepositGuildEons,"bank balance alone cannot confirm deposit");
                stage=178;Send([26,68,0]);Send([26,68,..EoWire.Number(3300,4)]);
            }
            else if(stage==178 && s.GuildWallet==3300)
            {
                Check(deposits==1 && s.CanDepositGuildEons && s.DescriptionStatus=="Deposited 1,200 Eons. Wallet: 3,300 Eons.","matching absolute wallet confirms deposit without replay");
                stage=179;Check(s.RequestGuildDeposit(s.GuildWelcome!,"SEA",1200,3300),"explicit new deposit");
            }
            else if(stage==179 && s.GuildWallet==2000)
            {
                Check(deposits==2 && s.DescriptionStatus=="Wallet: 2,000 Eons. The requested deposit could not be verified.","wallet mismatch never claims success");
                stage=181;Send([21,68]);Send([3,68,..EoWire.Number(0,1),.."Unrelated"u8.ToArray()]);
                Send([2,68,..EoWire.Number(8,2),.."Session ready"u8.ToArray()]);
            }
            else if(stage==181 && s.GuildApplicationStatus=="Session ready")
            {
                Check(s.OwnGuildRank is null && s.Paperdoll is {Guild:"",Rank:""} && !s.CanTransferGuildOwnership,"departure clears own sheet and later unrelated rank cannot restore authority");
                var visitor=actor.ToArray();EoWire.Number(71,2).CopyTo(visitor,0);
                stage=182;Seed(38,223,[..EoWire.Number(1,2),255,.."Marin"u8.ToArray(),255,255,1,1,.."OLD"u8.ToArray(),255]);
                Seed(13,224,[.."Marin"u8.ToArray(),255,..visitor,255]);
                var remoteSheet=Enumerable.Repeat((byte)1,301).ToArray();EoWire.Number(71,2).CopyTo(remoteSheet,0);
                Seed(2,227,[.."Marin"u8.ToArray(),255,255,255,255,1,1,1,.."Prior"u8.ToArray(),255,.."Captain"u8.ToArray(),255,255,255,..remoteSheet]);
                Send([17,68,..EoWire.Number(71,2),255,.."SEA"u8.ToArray(),255,.."Seafarers"u8.ToArray(),255]);
            }
            else if(stage==182 && s.Paperdoll is {PlayerId:71,Guild:"Seafarers"})
            {
                Check(s.Actors.Single(a=>a.Id==71).DisplayName=="Marin [SEA]" && s.Paperdoll.Rank=="" && s.OwnGuildTag is null && s.OnlinePlayers?.GuildFor("Marin")=="SEA",
                    "nearby notice updates matching hover and paperdoll without inheriting rank or local membership");
                var visitor=actor.ToArray();EoWire.Number(71,2).CopyTo(visitor,0);visitor[2]=10;
                stage=183;Seed(13,224,[.."Marin"u8.ToArray(),255,..visitor,255]);
            }
            else if(stage==183 && s.Actors.Single(a=>a.Id==71).X==9)
            {
                Check(s.Actors.Single(a=>a.Id==71).GuildTag=="SEA","refresh of the same player retains known guild");
                stage=184;Send([17,68,..EoWire.Number(71,2),255,255,255]);
            }
            else if(stage==184 && s.Paperdoll is {PlayerId:71,Guild:"",Rank:""})
            {
                Check(s.Actors.Single(a=>a.Id==71).DisplayName=="Marin" && s.OnlinePlayers?.GuildFor("Marin") is null && s.OwnGuildTag is null,"remote departure removes that player’s tag");
                var replacement=actor.ToArray();EoWire.Number(71,2).CopyTo(replacement,0);
                stage=185;Send([17,68,..EoWire.Number(71,2),255,.."SEA"u8.ToArray(),255,.."Seafarers"u8.ToArray(),255]);
                Seed(13,224,[.."Reed"u8.ToArray(),255,..replacement,255]);
            }
            else if(stage==185 && s.Actors.Single(a=>a.Id==71).Name=="Reed")
            {
                Check(s.Actors.Single(a=>a.Id==71).GuildTag is null,"replacement actor cannot inherit the old guild");
                stage=186;Send([17,68,..EoWire.Number(71,2),255,.."NEW"u8.ToArray(),255,.."New Guild"u8.ToArray(),255]);
            }
            else if(stage==186 && s.Actors.Single(a=>a.Id==71).GuildTag=="NEW")
            {
                Check(s.Paperdoll is {Name:"Marin",Guild:"Seafarers"},"recycled ID cannot update another character's cached sheet");
                stage=17;stop.Cancel();
            }
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Update,stop.Token,tick:Update);}
        catch(OperationCanceledException)when(stage==17){}
        Check(stage==17 && world.GuildWelcome is null,"session cleanup");return checks;
    }
}
