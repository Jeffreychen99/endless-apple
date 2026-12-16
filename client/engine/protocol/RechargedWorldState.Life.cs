namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private readonly HashSet<int> lifeDeathNotices=[];
    // Current raw18/56 and26/56, normalized through the existing identifier table.
    private bool ApplyLifeNotice(ReadOnlySpan<byte> packet)
    {
        if(packet[1]!=150 || packet[0] is not (21 or 31))return false;
        try
        {
            if(packet[0]==21)
            {
                if(packet.Length is not (5 or 12))throw new InvalidDataException("Unsupported life notice.");
                var kind=EoWire.Number(packet.Slice(2,1));var id=EoWire.Number(packet.Slice(3,2));
                if(kind is not (1 or 2) || id<1)throw new InvalidDataException("Invalid life notice.");
                WorldDefeat cause=new(0,0,0);
                if(packet.Length==12)
                {
                    cause=new(EoWire.Number(packet.Slice(5,1)),EoWire.Number(packet.Slice(6,2)),EoWire.Number(packet.Slice(8,4)));
                }
                if(!actors.TryGetValue(id,out var actor))return true;
                if(kind==1)
                {
                    if(!lifeDeathNotices.Add(id))return true;
                    if(id==playerId){Defeat=cause;CancelMovementIntent();}
                    actors[id]=actor with {Downed=true,HealthPercent=0,DeathStartedMilliseconds=NowMilliseconds,
                        AttackStartedMilliseconds=null,CastStartedMilliseconds=null,Emote=null,Speech=null,RecoveryStartedMilliseconds=null};
                }
                QueueLifeSound(actor,kind==1?62:112,WorldSoundBank.Client);
            }
            else
            {
                if(packet.Length!=8)throw new InvalidDataException("Unsupported recovery notice.");
                var id=EoWire.Number(packet.Slice(2,2));var hp=EoWire.Number(packet.Slice(4,4));
                if(id<1)throw new InvalidDataException("Invalid recovery identity.");
                if(!actors.TryGetValue(id,out var actor))return true;
                lifeDeathNotices.Remove(id);if(id==playerId)Defeat=null;
                actors[id]=actor with {Downed=false,Hp=hp,HealthPercent=null,DeathStartedMilliseconds=hp>0?null:actor.DeathStartedMilliseconds,RecoveryStartedMilliseconds=NowMilliseconds,Faded=false};
                QueueLifeSound(actor,7,WorldSoundBank.Effect);
            }
        }
        catch(InvalidDataException){} // Optional life presentation cannot terminate the session.
        return true;
    }

    private void QueueLifeSound(WorldActor actor,int id,WorldSoundBank bank)
    {
        if(controlSounds.Count>=32 || Player is not {} listener)return;
        controlSounds.Enqueue(new(id,WorldSoundCue.DistanceGain(actor.X,actor.Y,listener.X,listener.Y)){Bank=bank});
    }
}
