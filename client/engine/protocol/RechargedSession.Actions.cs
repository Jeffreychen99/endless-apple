namespace Endless.Apple.Protocol;

public sealed partial class RechargedSession
{

    // Official0.4.58 Refresh(F12) menu408b4e ->4fddf0: raw1/4, FF payload.
    public byte[] RequestWorldRefresh()
    {
        if(wireVersion is not (RechargedWireVersion.Current0458 or RechargedWireVersion.Current0459))throw new InvalidDataException("Unsupported refresh dialect.");
        return Packet(1,4,[255]);
    }

    // Current 0x5048f8..0x5049e8: server challenge int followed by resource index char.
    public byte[] ConfirmHarvest(int challenge,int resourceId)
    {
        if(challenge<0 || resourceId is <0 or >252)throw new ArgumentOutOfRangeException();
        return Packet(3,237,[..EoWire.Number(challenge,4),..EoWire.Number(resourceId,1)]);
    }
    // Current0.4.58 ordinary dispatch4e4619 ->4fd6dc: raw30/15,
    // one facing char. Range/target selection and outcomes remain server-owned.
    public byte[] Attack(int direction)
    {
        if (direction is < 0 or > 3) throw new ArgumentOutOfRangeException(nameof(direction));
        return PacketChar(35,102,direction);
    }

    // Current0.4.58 independent facing4fd09c: raw18/30, one char.
    // Ordinary attack facing changes also use it at4e4313.
    public byte[] Face(int direction)
    {
        if(direction is < 0 or > 3)throw new ArgumentOutOfRangeException(nameof(direction));
        return PacketChar(21,204,direction);
    }
    public byte[] UseTileSkill(int id,int x,int y)
    {
        if(wireVersion is not (RechargedWireVersion.Current0458 or RechargedWireVersion.Current0459))throw new InvalidDataException("Unsupported coordinate-skill dialect.");
        if(id is <1 or >64008 || x is <0 or >249 || y is <0 or >249)throw new ArgumentOutOfRangeException(nameof(id));
        return Packet(251,59,[..EoWire.Number(id,2),..EoWire.Number(x,1),..EoWire.Number(y,1)]);
    }

    public byte[] Emote(int kind)
    {
        if(kind is <1 or >11 && kind!=14)throw new ArgumentOutOfRangeException(nameof(kind));
        // Current4fcbf4..4fcca0: wire45/29, one emote char.
        return Packet(53,203,EoWire.Number(kind,1));
    }
    public byte[] SetSitting(bool sitting,int x,int y,bool chair=false)
    {
        if(x is <0 or >249 || y is <0 or >249)throw new ArgumentOutOfRangeException(nameof(x));
        // Official 0.4.58 0x4fd8c4 and 0x4fdcf0: sit=1,x,y; stand=2.
        return Packet(21,(byte)(chair?211:210),sitting?[..EoWire.Number(1,1),..EoWire.Number(x,1),..EoWire.Number(y,1)]:EoWire.Number(2,1));
    }
    public byte[] CollectResource(int resource)
    {
        // Official4ae116..4ae1bc ->504874, resource kinds0/1/2.
        if(resource is <0 or >252)throw new ArgumentOutOfRangeException(nameof(resource));
        return Packet(20,237,EoWire.Number(resource,1));
    }

    // Current NPC click 0x4af220 -> 0x50038c: NPC instance short, quest short (zero initially).
    // Official 0x4fedc8: active quest journal, page 1.
    public byte[] RequestSkills() => Packet(241,103,EoWire.Number(1,1));

    public byte[] Dash(int skill,int direction,int x,int y,int distance)
    {
        if(wireVersion is not (RechargedWireVersion.Current0458 or RechargedWireVersion.Current0459) || skill is <1 or >64008 || direction is <0 or >3 || x is <0 or >249 || y is <0 or >249 || distance is <1 or >10)throw new ArgumentOutOfRangeException();
        // Current6bdeb2 ->4fba74: direction, origin X/Y, skill short, clear distance; raw20/31.
        return Packet(24,206,[..EoWire.Number(direction,1),..EoWire.Number(x,1),..EoWire.Number(y,1),..EoWire.Number(skill,2),..EoWire.Number(distance,1)]);
    }
    // Current507358 /507518: accept request0 or invitation1, session short.
    // Current507198/507278: mode char and target session short.
    public byte[] RequestParty(int kind,int id)
    {
        if(kind is not (0 or 1) || id<=0)throw new ArgumentOutOfRangeException();
        return Packet(1,225,[..EoWire.Number(kind,1),..EoWire.Number(id,2)]);
    }
    // Current party-panel leave control63ab52 ->503f18: char1 only.
    public byte[] LeaveParty()=>Packet(7,225,EoWire.Number(1,1));
    // Current63ac38..63ac70 sends raw24/50 with the roster key short.
    public byte[] RemovePartyMember(int key)
    {
        if(wireVersion is not (RechargedWireVersion.Current0458 or RechargedWireVersion.Current0459))throw new InvalidOperationException("Party removal requires the current protocol.");
        if(key is <0 or >64008)throw new ArgumentOutOfRangeException(nameof(key));
        return Packet(27,225,EoWire.Number(key,2));
    }
    public byte[] AcceptPartyInvitation(int kind,int id)
    {
        if(kind is not (0 or 1) || id is <=0 or >64008)throw new ArgumentOutOfRangeException(nameof(id));
        return Packet(3,225,[..EoWire.Number(kind,1),..EoWire.Number(id,2)]);
    }
    public byte[] UseSelfSkill(int id)
        =>UseSkill(id,WorldSkillUseMode.Self);
    public byte[] UsePlayerSkill(int id,int targetId)
    {
        if(wireVersion is not (RechargedWireVersion.Current0458 or RechargedWireVersion.Current0459) || id is <1 or >64008 || targetId is <1 or >64008)throw new ArgumentOutOfRangeException(nameof(targetId));
        // Current6bf440 ->4fd444: raw51/80, skill short, player kind2, player short.
        return Packet(90,59,[..EoWire.Number(id,2),..EoWire.Number(2,1),..EoWire.Number(targetId,2)]);
    }
    public byte[] UseNpcSkill(int id,int targetId)
    {
        if(wireVersion is not (RechargedWireVersion.Current0458 or RechargedWireVersion.Current0459) || id is <1 or >64008 || !WorldNpc.IsAddressableInstance(targetId,wireVersion))throw new ArgumentOutOfRangeException(nameof(targetId));
        // Current6bf256 ->4fd558: same raw51/80, NPC kind1 instead of player kind2.
        return Packet(90,59,[..EoWire.Number(id,2),..EoWire.Number(1,1),..EoWire.Number(targetId,2)]);
    }
    public byte[] UseSkill(int id,WorldSkillUseMode mode)
    {
        if(wireVersion is not (RechargedWireVersion.Current0458 or RechargedWireVersion.Current0459) || id is <1 or >64008)throw new ArgumentOutOfRangeException(nameof(id));
        // Current6be5b4/6be6e5/6be8f5 ->4fd120/4fd1a4/4fd228; category8 uses6bea20 ->4fd2ac.
        // All four carry only the skill short; no guessed target/cost fields.
        byte action=mode switch {WorldSkillUseMode.Self=>80,WorldSkillUseMode.Area=>13,WorldSkillUseMode.Party=>100,WorldSkillUseMode.Special=>53,_=>throw new ArgumentOutOfRangeException(nameof(mode))};
        return Packet(action,59,EoWire.Number(id,2));
    }

    public byte[] InteractPortal(int x,int y)
    {
        ValidateChestPosition(x,y);
        // Type7 closed-portal branch4e8d20 ->503a60: wire22/35.
        return Packet(25,213,[..EoWire.Number(x,1),..EoWire.Number(y,1)]);
    }
    public byte[] OpenDoor(int x,int y)
    {
        if (x is <0 or >249 || y is <0 or >249) throw new ArgumentOutOfRangeException(nameof(x));
        // Current official 0x5041e0: open request, then await 36/213 confirmation.
        return Packet(36,213,[..EoWire.Number(x,1),..EoWire.Number(y,1)]);
    }

    public byte[] Walk(int direction, int x, int y)
    {
        if (direction is < 0 or > 3 || x is < 0 or > 249 || y is < 0 or > 249)
            throw new ArgumentOutOfRangeException(nameof(direction));
        return PacketCoordinates(21,206,direction,x,y);
    }

    // Current4fb708..4fb803: raw39/31, direction/x/y chars; no classic timestamp.
    public byte[] GhostWalk(int direction,int x,int y)
    {
        if(wireVersion is not (RechargedWireVersion.Current0458 or RechargedWireVersion.Current0459))throw new NotSupportedException("Ghost walking requires the current protocol.");
        if(direction is <0 or >3 || x is <0 or >249 || y is <0 or >249)
            throw new ArgumentOutOfRangeException(nameof(direction));
        return PacketCoordinates(46,206,direction,x,y);
    }

}
