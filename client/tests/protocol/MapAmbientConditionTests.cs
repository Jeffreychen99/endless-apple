using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class MapAmbientConditionTests
{
    public static int Run()
    {
        var checks=0;void Check(bool value,string reason){if(!value)throw new Exception(reason);checks++;}
        var map=new WorldMap("Ambient",4,4,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        var effect=new MapAmbientEffect(2,2,1,0,10,50,0,6,0,0,0,0,0,0,0,0,0);
        foreach(var condition in new[]{0,4,7,252})Check((effect with {Condition=condition}).ConditionMatches(map,[]),"unconditional/unknown dispatcher condition");
        var lever=effect with {Condition=1,ConditionValue=7};
        Check(!lever.ConditionMatches(map,[]),"missing physical ID is inactive");
        Check((lever with {ConditionValue=0}).ConditionMatches(map,[]),"zero physical ID bypasses condition");
        foreach(var active in new[]{false,true})foreach(var inverted in new[]{false,true})
        {
            var linked=map with {Mechanisms=[new(1,1,7,1,inverted?8:0,0,0,0)],MechanismStates=new Dictionary<int,MapMechanismState>{{7,new(active,0,0)}}};
            Check(lever.ConditionMatches(linked,[])==(active!=inverted),"physical condition honors first matching ID inversion");
        }
        for(var variant=0;variant<32;variant++)for(var value=0;value<16;value++)for(var range=0;range<16;range++)
            Check((effect with {Condition=2,ConditionValue=value,ConditionRange=range}).ConditionMatches(map with {AmbientVariant=variant},[])==((variant%16-value+16)%16<=range),"wrapped server variant range");
        var near=effect with {Condition=3,ConditionRange=2};
        Check(!near.ConditionMatches(map,[]),"no stored players");
        Check(near.ConditionMatches(map,[(100,100),(3,3)]),"any stored player at inclusive Manhattan boundary");
        Check(!near.ConditionMatches(map,[(4,3)]),"outside Manhattan boundary");
        var groups=new WorldAmbientGroups();groups.Set(4,true);
        Check((effect with {Condition=5,ConditionValue=4}).ConditionMatches(map with {EnabledAmbientGroups=groups.Enabled},[]),"scene-controlled group enabled");
        Check(!(effect with {Condition=5,ConditionValue=4}).ConditionMatches(map,[]),"scene-controlled groups start disabled");
        var numeric=effect with {Condition=6,ConditionValue=3};
        Check(!numeric.ConditionMatches(map,[]),"missing numeric value is zero");
        Check(numeric.ConditionMatches(map with {SwitchValues=new byte[]{0,0,0,2}},[]),"nonzero numeric switch condition");
        return checks;
    }
}
