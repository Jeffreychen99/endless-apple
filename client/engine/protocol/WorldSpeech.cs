namespace Endless.Apple.Protocol;

/// <summary>Ephemeral local-world speech; no persisted text or message diagnostics.</summary>
public sealed record WorldSpeech([property:System.Text.Json.Serialization.JsonIgnore] string Message,long StartedMilliseconds)
{
    public const int SpeakerLimit=32,DisplayLimit=160;
    public bool IsParty {get;init;}
    public long? DurationOverrideMilliseconds {get;init;}
    public static long ChantDuration(int preparation)=>((long)Math.Clamp(preparation,0,32767)*4+1)*100;
    // Desktop ChatBubble: (24 + text.Length / 3) * 120ms, bounded for mobile.
    public long DurationMilliseconds=>DurationOverrideMilliseconds is {} duration?Math.Clamp(duration,1,ChantDuration(32767)):Math.Min(10000,(24+Math.Min(Message.Length,DisplayLimit)/3)*120L);
    public bool Active(long now)=>now>=StartedMilliseconds && now-StartedMilliseconds<DurationMilliseconds;
    public override string ToString()=>nameof(WorldSpeech);
}
