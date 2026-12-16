using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class TrainerTests
{
    private static byte[] N(int value,int width)=>EoWire.Number(value,width);
    internal static byte[] Offer(int id=5,int cost=100)=>[..N(id,2),..N(89,2),..N(12,2),..N(1,1),..N(cost,4),
        ..new[]{3,0,0,0,2,3,4,5,6,7}.SelectMany(n=>N(n,2))];
    internal static byte[] Listing()=>[36,103,..N(34,2),255,..Offer(),255];
    public static int Models()
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception("Trainer: "+why);checks++;}
        void Invalid(Action action){try{action();}catch(InvalidDataException){checks++;return;}throw new Exception("Invalid trainer data accepted");}
        var trainer=WorldSkillTrainer.Parse(Listing());var offer=trainer.Offers.Single();
        Check(WorldSkillTrainer.Parse([36,103,..N(34,2),.."Aeven Trainer"u8.ToArray(),255,..Offer(),255]).Title=="Aeven Trainer",
            "the official trainer title follows the context short");
        Check(trainer.Context==34 && offer is {SkillId:5,RequiredQuest:89,MinimumLevel:12,ClassId:1,Cost:100},"offer identity and cost");
        Check(offer.RequiredSkills.SequenceEqual([3,0,0,0]) && offer.MinimumAttributes is {Strength:2,Intelligence:3,Wisdom:4,Agility:5,Constitution:6,Charisma:7},"requirements are not skill points");
        Check(WorldSkillTrainer.Parse(Listing()[..^1]).Offers.Count==1,"optional final delimiter");
        Check(WorldSkillTrainer.Parse([36,103,..N(34,2),255]).Offers.Count==0,"confirmed empty offers");
        for(var length=1;length<31;length++)Invalid(()=>WorldSkillTrainer.Parse([36,103,..N(34,2),255,..Offer().AsSpan(0,length).ToArray()]));
        for(var i=0;i<31;i++){var bad=Offer();bad[i]=255;Invalid(()=>WorldSkillTrainer.Parse([36,103,..N(34,2),255,..bad,255]));}
        Invalid(()=>WorldSkillTrainer.Parse([36,103,..N(34,2),255,..Offer(),..Offer(),255]));
        Invalid(()=>WorldSkillTrainer.Parse([..Listing(),255]));
        var classes=new ClassCatalog();var header=Enumerable.Repeat((byte)1,13).ToArray();"ECF"u8.CopyTo(header);header[10]=5;header[11]=58;
        byte[] Class(string name,int parent)=>[..N(name.Length,1),..System.Text.Encoding.ASCII.GetBytes(name),..N(parent,1),..Enumerable.Repeat((byte)1,27)];
        classes.Append([..header,..Class("Base",0),..Class("Advanced",1),..Class("Cycle",3)]);
        Check(classes.Matches(2,1) && classes.Matches(2,2) && classes.Matches(null,0),"class ancestry and unrestricted class");
        Check(!classes.Matches(1,2) && !classes.Matches(3,1) && !classes.Matches(999,1),"cycles and unknown classes terminate");
        var skills=new WorldSkills([new(3,600)],0);var history=new WorldQuestHistory([89]);
        string? Unmet(WorldSkillOffer candidate,WorldSkills? known= null,WorldAttributes? stats=null,int? level=12,int? classId=2,WorldQuestHistory? completed=null)
            =>WorldSkillRules.Unmet(candidate,known??skills,stats??offer.MinimumAttributes,level,classId,classes,completed??history);
        Check(Unmet(offer) is null,"eligible descendant and prerequisite despite cooldown");
        Check(Unmet(offer,level:11) is not null && Unmet(offer,level:null) is not null,"level boundary and unknown level");
        Check(Unmet(offer,classId:1) is null && Unmet(offer,classId:null) is not null,"class availability");
        Check(Unmet(offer,stats:offer.MinimumAttributes with {Intelligence=2}) is not null,"attribute threshold");
        Check(Unmet(offer,known:new([],0)) is not null,"missing prerequisite");
        Check(Unmet(offer,known:new([new(3,0),new(5,0)],0))=="Already learned.","already learned");
        Check(Unmet(offer,completed:new([])) is not null,"required completed quest");
        Check(WorldSkillRules.Unmet(offer,null,null,null,null,classes,null) is not null,"unknown roster");
        Check(WorldSkillLearned.Parse([20,103,..N(5,2),..N(900,4)])==new WorldSkillLearned(5,900),"absolute currency result");
        Check(WorldSkillLearned.Parse([20,103,..N(5,2)]).Currency is null,"absent currency is not zero");
        Invalid(()=>WorldSkillLearned.Parse([20,103,..N(5,2),1]));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        byte[] Body(byte[] frame)=>RechargedSession.Transform(frame.AsSpan(2),9,false);
        var open=Body(session.OpenSkillTrainer(7));var learn=Body(session.LearnSkill(34,5));
        Check(open[0]==31 && open[1]==16 && open.AsSpan(3).SequenceEqual(N(7,2)),"current trainer open request");
        Check(learn[0]==17 && learn[1]==16 && learn.AsSpan(3).SequenceEqual([..N(34,4),..N(5,2)]),"learning uses distinct take opcode, trainer context int and skill; never stat-spend mode");
        return checks;
    }
}
