using Endless.Apple.Protocol;

namespace Endless.Apple.World;

public enum WorldFrameScenarioKind { Idle,Walking,Crowded,Effects }

/// <summary>Offline synthetic workloads shared by CPU benchmarks and the native preview; no session or transport.</summary>
public sealed class WorldFrameScenario
{
    private readonly WorldActor[] actors;
    private readonly int effect;
    private readonly long effectDuration;
    public WorldFrameScenarioKind Kind {get;}
    public WorldFrameScenario(WorldFrameScenarioKind kind,WorldArtwork artwork)
    {
        if(!Enum.IsDefined(kind))throw new ArgumentOutOfRangeException(nameof(kind));
        Kind=kind;
        int Item(int type,int subtype=-1)=>Enumerable.Range(1,artwork.Items.Count).FirstOrDefault(id=>
            artwork.Items.Find(id) is {} item && item.Type==type && (subtype<0 || item.Subtype==subtype));
        var sword=Item(10,0);var bow=Item(10,1);var shield=Item(11,0);var back=Item(11,5);
        var count=kind is WorldFrameScenarioKind.Crowded or WorldFrameScenarioKind.Effects?24:1;
        actors=Enumerable.Range(0,count).Select(i=>new WorldActor(i+1,"Offline",38+i%6,38+i/6,i%4,i%2,0,1,0,100,100,
            [Item(14),Item(12),Item(13),i%2==0?sword:bow,i%2==0?shield:back])).ToArray();
        if(kind==WorldFrameScenarioKind.Effects)
        {
            effect=Enumerable.Range(1,artwork.Effects.Count).FirstOrDefault(id=>artwork.Effects.Find(id) is {DurationMilliseconds:>0} definition
                && Enumerable.Range(1,3).Any(layer=>definition.Layers[layer].Mode is >=1 and <=3
                    && artwork.Archive(27).HasVisibleBitmap(WorldEffectArtwork.Graphic(definition,layer))));
            if(effect==0)throw new InvalidDataException("Effects profile requires original supported effect artwork.");
            effectDuration=artwork.Effects.Find(effect)!.DurationMilliseconds;
        }
    }

    public WorldFrameInput Capture(WorldFrameInput template,double seconds,long now)
    {
        if(!double.IsFinite(seconds) || seconds<0)throw new ArgumentOutOfRangeException(nameof(seconds));
        var current=actors;
        var step=(int)(seconds/.26)%8;
        if(Kind==WorldFrameScenarioKind.Walking)
            current=[actors[0] with {X=38+(step<4?step:7-step),Direction=step<4?3:1}];
        else if(Kind==WorldFrameScenarioKind.Effects)
            current=actors.Select(a=>a with {AttackStartedMilliseconds=now-(long)(seconds*1000)%600}).ToArray();
        var effects=Kind==WorldFrameScenarioKind.Effects
            ?current.Select(a=>new WorldPlayerEffect(a.Id,effect,now-(long)(seconds*1000)%effectDuration,effectDuration)).ToArray():[];
        return template with {Actors=current,PlayerEffects=effects,AnimationFrame=(int)(seconds*4)%4};
    }
}
