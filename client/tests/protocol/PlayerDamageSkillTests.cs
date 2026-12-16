using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class PlayerDamageSkillTests
{
    public static async Task<int> RunAsync(string? root)
    {
        var checks=0;
        if(root is not null)
        {
            var catalog=SkillCatalog.Load(root);
            foreach(var id in new[]{228,715})
            {
                if(catalog.Find(id) is not {Category:1,EffectKind:1,TargetQualifier:0,Use.Mode:WorldSkillUseMode.ActorDamage})
                    throw new Exception("Verified ordinary actor damage metadata changed.");
                checks++;
            }
        }
        // Same reviewed identity/single-write lifecycle as player support;
        // exercise it with the independently classified offensive definition.
        foreach(var scenario in new[]{"other","own","prepared","cancel","removed","reused","renamed","moved","appearance","dead","metadata","scene","wrong-scene","forged-presence","refusal","failed-write"})
            checks+=await PlayerHealSkillTests.Run(scenario,damage:true);
        foreach(var scenario in new[]{"other","prepared","non-pk","missing-pk","pk-changed","prepared-pk-changed"})
            checks+=await PlayerHealSkillTests.Run(scenario,damage:true,qualified:true);
        if(new SkillAppearance("Qualified","","",1){Category=1,EffectKind=1,TargetQualifier=1}.Use is not {Mode:WorldSkillUseMode.ActorDamage,RequiresPlayerCombatMap:true})
            throw new Exception("Qualified damage requires a distinct combat-map policy.");
        if(root is not null)
        {
            foreach(var (map,allowed) in new[]{(650,true),(1,false)})
            {
                if(WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data","maps",$"{map:00000}.emf"))).PlayerCombatAllowed!=allowed)
                    throw new Exception("Current EMF combat-map header differs from desktop decoding.");
                checks++;
            }
        }
        return checks+1;
    }
}
