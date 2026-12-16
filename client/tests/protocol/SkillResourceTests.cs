using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class SkillResourceTests
{
    public static int Run(string? root)
    {
        var count=0;void Check(bool value,string why){if(!value)throw new Exception("Skill resources: "+why);count++;}
        var definition=new WorldSkillUse(WorldSkillUseMode.Self,0){TpCost=10,StaminaCost=10};
        var world=new RechargedWorldState(42){SkillUseDefinition=id=>id==1?definition:null};
        var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);EoWire.Number(100,3).CopyTo(actor,18);EoWire.Number(100,3).CopyTo(actor,21);
        void Appearance()=>world.Apply([13,224,.."Preview"u8.ToArray(),255,..actor,255]);
        void Vital(int mode,int current,int maximum=100)=>world.Apply([2,59,..EoWire.Number(mode,1),..EoWire.Number(0,2),..EoWire.Number(current,3),..EoWire.Number(maximum,3)]);
        Appearance();Check(world.SkillResourceRestriction(1)=="Requires 10 TP","confirmed zero TP cannot pay a positive cost");
        Vital(0,10);Check(world.SkillResourceRestriction(1)=="Stamina unavailable","unknown is distinct from confirmed zero");
        Vital(1,0);Check(world.SkillResourceRestriction(1)=="Requires 10 stamina" && world.Player is {Stamina:0,MaxStamina:100},"zero available stamina is not inverted or filled locally");
        Vital(1,9);Check(world.SkillResourceRestriction(1)=="Requires 10 stamina","insufficient stamina blocked");
        Vital(1,10);Check(world.SkillResourceRestriction(1) is null,"exact TP and stamina cost is affordable");
        Check(world.Player is {Stamina:10,Tp:10} && world.Inventory is null,"eligibility checks do not spend or regenerate resources");
        Appearance();Check(world.Player is {Stamina:10,MaxStamina:100},"own appearance cannot restore stale welcome stamina");
        Vital(0,10);world.Apply([243,232,..EoWire.Number(0,2)]);Check(world.SkillResourceRestriction(1)=="Requires 10 stamina","independent zero-SP update revokes affordability");
        world.Apply([243,232,255,255]);Check(world.Player!.Stamina==0,"malformed stamina preserves last confirmed value");
        definition=definition with {TpCost=0,StaminaCost=0};Check(world.SkillResourceRestriction(1) is null,"zero-cost abilities do not require a full stamina meter");
        Check(!(definition with {TpCost=-1}).Valid && !(definition with {StaminaCost=-1}).Valid,"invalid negative model costs cannot authorize a cast");
        if(root is not null)
        {
            var catalog=SkillCatalog.Load(root);
            SkillAppearance Find(string name)=>Enumerable.Range(1,catalog.Count).Select(id=>catalog.Find(id)!).Single(s=>s.Name==name);
            Check(Find("Double Dash") is {TpCost:10,StaminaCost:10},"independent original double-dash TP/SP metadata");
            Check(Find("Minor Heal") is {TpCost:10,StaminaCost:0},"heal does not require stamina");
            Check(Find("Warcry") is {TpCost:50,StaminaCost:0},"area spell uses the same TP-cost fields");
            Check(Find("Boulders") is {TpCost:200,StaminaCost:1},"coordinate spell stamina cost");
            foreach(var id in Enumerable.Range(1,catalog.Count))
            {var data=catalog.Find(id)!;if(data.Use is {} use)Check(use.TpCost==data.TpCost && use.StaminaCost==data.StaminaCost,"all supported activation routes retain costs");}
        }
        return count;
    }
}
