namespace Endless.Apple.Protocol;

public sealed record WorldEmote(int Kind,long StartedMilliseconds)
{
    public const int DurationMilliseconds=800;
    public int? FrameAt(long now)=>now>=StartedMilliseconds && now-StartedMilliseconds<DurationMilliseconds
        ?(int)((now-StartedMilliseconds)/100%4):null;
    public static (int PlayerId,int Kind) Parse(ReadOnlySpan<byte> packet)
    {
        // Current51373f..513873: wire18/29, player short then emote char.
        if(packet.Length!=5 || packet[0]!=21 || packet[1]!=203)throw new InvalidDataException("Unsupported emote notice.");
        var id=EoWire.Number(packet.Slice(2,2));var kind=EoWire.Number(packet.Slice(4,1));
        if(id<=0 || kind is <1 or >19)throw new InvalidDataException("Invalid emote notice.");
        return(id,kind);
    }
    // Current5b3db0: original gfx003/7 row order, different from message IDs.
    public static int Row(int kind)=>kind switch {1=>0,3=>1,6=>2,5=>3,8=>4,4=>5,7=>6,2=>7,10=>8,9=>9,11=>10,12=>11,13=>12,14=>13,15=>14,16=>15,17=>16,18=>17,19=>18,_=>-1};
}
