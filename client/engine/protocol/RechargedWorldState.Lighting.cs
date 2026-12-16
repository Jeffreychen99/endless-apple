namespace Endless.Apple.Protocol;

public readonly record struct ServerMapLight(int? Ambient,int? Bright,int EntityPercent,bool ApplyPhase=false);
public readonly record struct MapWeather(int Kind,int Level)
{
    public bool Active=>Kind==4 || Kind is 6 or 7 && Level is >=0 and <=3;
}
public sealed partial class RechargedWorldState
{
    public ServerMapLight? MapLight {get;private set;}
    private MapWeather? serverWeather;
    public Func<MapWeather>? AuthoredMapWeather {private get;set;}
    public MapWeather Weather=>serverWeather??AuthoredMapWeather?.Invoke()??default;
    public int WorldLightPhase {get;private set;}
    // Official52b0ae..52b171: raw27/19 supplies a server-selected ambient
    // variant. This is separate from the four daylight phases, not a local clock.
    public int AmbientVariant {get;private set;}
    // 52b171 arms eight of the nominal 100ms map ticks; 45b768 expires them.
    public bool TrapPhaseReceived {get;private set;}
    public long TrapPulseUntil {get;private set;}
    private bool ExpireTrapPulse(long now)
    {
        if(TrapPulseUntil==0 || now<TrapPulseUntil)return false;
        TrapPulseUntil=0;return true;
    }
    public Func<int,WorldSoundCue[]>? AmbientVariantSounds {get;set;}
    private bool ApplyAmbientVariant(ReadOnlySpan<byte> packet)
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459 || packet[0]!=35 || packet[1]!=106)return false;
        if(packet.Length<3)return true;
        try
        {
            AmbientVariant=EoWire.Number(packet.Slice(2,1));
            if(AmbientVariantSounds is not null && !TransitionPending)
            {TrapPhaseReceived=true;TrapPulseUntil=NowMilliseconds+800;}
            if(!TransitionPending && AmbientVariantSounds?.Invoke(AmbientVariant) is {Length:>0} cues)
                foreach(var cue in cues)
                {
                    if(mechanismSounds.Count>=32)break;
                    mechanismSounds.Enqueue(cue);
                }
        }
        catch(InvalidDataException){}
        return true;
    }
    private bool ApplyWorldLighting(ReadOnlySpan<byte> packet)
    {
        // Current54dcd8..54dddd: raw23/40, environment kind0/1 and phase0..3.
        if(packet[0]!=26 || packet[1]!=216)return false;
        if(packet.Length<4)return true;
        try
        {
            var kind=EoWire.Number(packet.Slice(2,1));var phase=EoWire.Number(packet.Slice(3,1));
            if(kind<=1 && packet.Length==4 && phase<4)
            {
                WorldLightPhase=phase;
                if(MapLight is {} previous)MapLight=previous with {ApplyPhase=true};
            }
            if(worldWireVersion==RechargedWireVersion.Current0459 && kind==2 && packet.Length>=6)
            {
                int bright=EoWire.Number(packet.Slice(4,1)),percent=Math.Min(100,EoWire.Number(packet.Slice(5,1)));
                MapLight=phase<=250 && bright<=250?new(phase,bright,percent):new(null,null,percent);
            }
            if(worldWireVersion==RechargedWireVersion.Current0459 && kind==3 && packet.Length>=5)serverWeather=new(phase,EoWire.Number(packet.Slice(4,1)));
        }
        catch(InvalidDataException){}
        return true;
    }
}
