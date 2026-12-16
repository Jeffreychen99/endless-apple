namespace Endless.Apple.Protocol;

public sealed record WorldNpc(int Id, int DefinitionId, int X, int Y, int Direction)
{
    internal bool MapLocal {get;init;}
    // The current client addresses the instance's numeric key directly.
    // Zero is a valid key and must remain distinct from an absent pixel target.
    internal static bool IsAddressableInstance(int id,RechargedWireVersion? version)=>
        id is >=0 and <=64008 && (id>0 || version==RechargedWireVersion.Current0459);
    [System.Text.Json.Serialization.JsonIgnore]
    public WorldSpeech? Speech {get;init;}
    // Only local scene copies carry this pose; server actor state is untouched.
    [System.Text.Json.Serialization.JsonIgnore]
    public WorldNpcScenePose? ScenePose {get;init;}
    [System.Text.Json.Serialization.JsonIgnore]
    public WorldNpcAlert? Alert {get;init;}
    public long AnimationStartedMilliseconds {get;init;}
    public int StatusMode {get;init;}
    public long StatusStartedMilliseconds {get;init;}
    public long? AttackStartedMilliseconds { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public bool DesktopAttackTiming {get;init;}
    public int AttackPhase(long now)
    {
        if(AttackStartedMilliseconds is not {} started || now<started)return -1;
        if(!DesktopAttackTiming)return now-started<160?(int)((now-started)/80):-1;
        var tick=now/RechargedWorldState.ActorTickMilliseconds-started/RechargedWorldState.ActorTickMilliseconds;
        return tick switch {1=>0,>=2 and <=4=>1,_=>-1};
    }
    // Server-observed attack recipient; independent of whether this hit animates.
    public int? AttackTargetKind { get; init; }
    public int? AttackTargetId { get; init; }
    public long? AttackObservedMilliseconds { get; init; }
    internal const byte HealthFeedbackAction=250;
    [System.Text.Json.Serialization.JsonIgnore]
    public long? HealthBarUntilMilliseconds {get;init;}
    public int? HealthPercent { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    internal bool UncreditedDeath {get;init;}
    public long? DiedMilliseconds { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public bool DesktopDeathTiming {get;init;}
    public long DeathDeadline(long started)=>DesktopDeathTiming
        ?RechargedWorldState.ActorTickDeadline(started,14*RechargedWorldState.ActorTickMilliseconds):started+700;
    internal long DeathSoundDeadline(long started)=>DesktopDeathTiming
        ?RechargedWorldState.ActorTickDeadline(started,7*RechargedWorldState.ActorTickMilliseconds):started+300;
    public int DeathOpacity(long now)
    {
        if(DiedMilliseconds is not {} started || now<started)return 255;
        var end=DeathDeadline(started);
        if(now>=end)return 0;
        if(!DesktopDeathTiming)return 255-(int)((now-started)*255/700);
        var remaining=(end-RechargedWorldState.ActorTickDeadline(now,0))/RechargedWorldState.ActorTickMilliseconds;
        return remaining>=10?255:(int)remaining*25+1;
    }
    public IReadOnlyList<CombatHit> Hits { get; init; } = [];
    internal const byte SingleAppearanceAction=249;
    internal static IReadOnlyList<WorldNpc> ParseSingleAppearance(ReadOnlySpan<byte> packet)
    {
        if(packet.Length!=9 || packet[0]!=SingleAppearanceAction || packet[1]!=220)
            throw new InvalidDataException("Unsupported single NPC appearance layout.");
        return ParseAppearance([13,220,..packet[2..],255]);
    }

    public static IReadOnlyList<WorldNpc> ParseAppearance(ReadOnlySpan<byte> packet)
    {
        if (packet.Length < 2 || packet[0] != 13 || packet[1] != 220)
            throw new InvalidDataException("Unexpected NPC appearance packet.");
        var result = new List<WorldNpc>();
        var rest = packet[2..];
        while (!rest.IsEmpty)
        {
            var end = rest.IndexOf((byte)255);
            if (end != 7) throw new InvalidDataException("Unsupported NPC appearance layout.");
            var id = EoWire.Number(rest[..2]);
            var definition = EoWire.Number(rest.Slice(2,2));
            var x = EoWire.Number(rest.Slice(4,1));
            var y = EoWire.Number(rest.Slice(5,1));
            var packed = EoWire.Number(rest.Slice(6,1));
            var direction = packed % 10;
            if (x > 249 || y > 249 || direction > 3) throw new InvalidDataException("Invalid NPC position.");
            // Current63571c stores packed/10 separately from packed%10 direction.
            result.Add(new(id,definition,x,y,direction){AnimationStartedMilliseconds=Environment.TickCount64,StatusMode=packed/10,StatusStartedMilliseconds=packed/10==0?0:Environment.TickCount64});
            rest = rest[(end+1)..];
            if (result.Count > 1024) throw new InvalidDataException("Too many NPCs.");
        }
        return result;
    }
}
