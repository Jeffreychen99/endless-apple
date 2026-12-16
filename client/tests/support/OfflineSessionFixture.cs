using Endless.Apple.Protocol;

namespace Endless.Apple.Testing;

/// <summary>Shared synthetic identity and packet builders, not production protocol defaults.</summary>
internal static class OfflineSessionFixture
{
    public const int PlayerId=42;
    public static RechargedSession Session(RechargedWireVersion version)=>new(
        [255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,version);
    public static byte[] EntryPacket()=>[5,30,3,4,1,254,254,1,254,254,1,255];
    public static byte[] PlayerPacket(int x,int y,int hp=100,int maxHp=100,int? tp=null,int? maxTp=null,int direction=0)
    {
        var appearance=Enumerable.Repeat((byte)1,52).ToArray();
        EoWire.Number(PlayerId,2).CopyTo(appearance,0);EoWire.Number(x,1).CopyTo(appearance,2);EoWire.Number(y,1).CopyTo(appearance,3);
        EoWire.Number(direction,1).CopyTo(appearance,10);
        EoWire.Number(hp,3).CopyTo(appearance,18);EoWire.Number(maxHp,3).CopyTo(appearance,21);
        if(tp is {} current)EoWire.Number(current,3).CopyTo(appearance,24);
        if(maxTp is {} maximum)EoWire.Number(maximum,3).CopyTo(appearance,27);
        return [13,224,.."Preview"u8.ToArray(),255,..appearance,255];
    }
    public static byte[] SkillsPacket(int skillId)=>[241,103,..EoWire.Number(skillId,2),..EoWire.Number(0,2)];
    public static byte[] PositionPacket(int x,int y)=>[2,206,..EoWire.Number(x,1),..EoWire.Number(y,1),1];
    public static void SendCurrent(OfflineSessionPeer peer,byte[] body,int key)
    {
        // Fixed synthetic0.4.58 peer headers, transcribed from the verified adapter.
        // Keep fixture expectations independent of the production identifier mapper.
        var ids=(body[0],body[1]) switch
        {
            (13,224)=>(12,49),(5,30)=>(5,7),(241,103)=>(61,16),(2,206)=>(2,31),
            _=>throw new InvalidDataException("Unexpected fixture packet")
        };
        body[0]=(byte)ids.Item1;body[1]=(byte)ids.Item2;peer.Send(body,key);
    }
}
