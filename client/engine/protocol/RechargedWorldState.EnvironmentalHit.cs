namespace Endless.Apple.Protocol;

public sealed record WorldEnvironmentalTint(int Kind,long Started)
{
    public const int DurationMilliseconds=1200;
}

public sealed partial class RechargedWorldState
{
    private WorldEnvironmentalTint? environmentalTint;
    public WorldEnvironmentalTint? EnvironmentalTint=>environmentalTint is {} tint &&
        NowMilliseconds-tint.Started<WorldEnvironmentalTint.DurationMilliseconds?tint:null;
    public long? FrostPulseMilliseconds=>EnvironmentalTint is {Kind:3} tint && Weather.Kind==4?tint.Started:null;

    private bool ReceiveEnvironmentalHit(ReadOnlySpan<byte> body)
    {
        // Windows 52b68e: target short, kind char, damage three, percent char.
        // The extended receipt adds the local character's absolute HP and TP.
        if(body.Length is not (7 or 13))return false;
        int id,kind,damage,percent;int? hp=null,tp=null;
        try
        {
            var reader=new EoSpanReader(body);
            id=reader.ReadNumber(2);kind=reader.ReadNumber(1);damage=reader.ReadNumber(3);percent=reader.ReadNumber(1);
            if(body.Length==13){hp=reader.ReadNumber(3);tp=reader.ReadNumber(3);}
            if(id==0)return false;
        }
        catch(InvalidDataException){return false;}

        var now=NowMilliseconds;
        if(!TransitionPending && actors.TryGetValue(id,out var actor))
            actors[id]=actor with
            {
                Hits=RecentHits(actor.Hits,damage,now,displayZero:kind==3),HealthPercent=percent,
                HealthBarUntilMilliseconds=DesktopActorTiming?ActorTickDeadline(now,800):null,
            };
        if(hp is int absolute && tp is int mana && (Player??(TransitionPending?transitionPlayer:null)) is {} own)
        {
            if(absolute<own.Hp)ReleaseCutsceneForCombat();
            var updated=own with {Hp=absolute,Tp=mana};
            if(Player is null)transitionPlayer=updated;
            else actors[playerId]=updated;
        }
        if(!TransitionPending)
        {
            if(kind is 1 or 3)
            {
                environmentalTint=new(kind,now);
                Sound(kind==1?58:89);
            }
        }
        return true;
    }
}
