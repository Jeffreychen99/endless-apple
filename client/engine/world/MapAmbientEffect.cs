namespace Endless.Apple.World;

/// <summary>Official sixteen-byte sparse map emitter, before its per-scene animation state.</summary>
public readonly record struct MapAmbientEffect(int X,int Y,int Kind,int Parameter,int Size,int Strength,
    int FirstPhase,int LastPhase,int Condition,int ConditionValue,int ConditionRange,int OffsetX,int OffsetY,
    int Placement,int SecondaryKind,int SecondarySize,int SecondaryStrength)
{
    // 46b79c clamps the primary draw pass to0..4; bit zero is independent.
    public int DrawPass=>Placement/2<=4?Placement/2:0;
    public bool AlternatePlacement=>(Placement&1)!=0;

    // Shared by official light5bf7b0 and graphical5bfcb8 dispatchers. Positions
    // are the stored players' discrete presentation tiles, never NPC positions.
    internal bool ConditionMatches(WorldMap map,ReadOnlySpan<(int X,int Y)> players)
    {
        switch(Condition)
        {
            case 1:
                if(ConditionValue==0)return true;
                var definitions=MapMechanismIndex.For(map.Mechanisms).WithId(ConditionValue);
                if(definitions.Count==0)return false;
                return map.MechanismStates.GetValueOrDefault(ConditionValue).Active!=definitions[0].InvertActivation;
            case 2:return ((map.AmbientVariant-ConditionValue+16)&15)<=ConditionRange;
            case 3:
                foreach(var player in players)
                    if(Math.Abs((long)player.X-X)+Math.Abs((long)player.Y-Y)<=ConditionRange)return true;
                return players.IsEmpty && ConditionRange>=1000;
            case 5:return map.EnabledAmbientGroups.Contains(ConditionValue);
            case 6:return (uint)ConditionValue<(uint)map.SwitchValues.Length && map.SwitchValues.Span[ConditionValue]!=0;
            default:return true;
        }
    }
}
