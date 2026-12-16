namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public int? PlayerLevel=>ConfirmedLevel??(Experience is {} xp?WorldLevelProgress.FromTotal(xp.Total).Level:Paperdoll?.PlayerId==Player?.Id?Paperdoll?.Level:null);
    public int? ConfirmedLevel {get;private set;}
    public WorldPointBalances? Points {get;private set;}
    public string? ProgressionIssue {get;private set;}

    private bool ApplyProgression(ReadOnlySpan<byte> packet)
    {
        try
        {
            if(packet[0]==100)
            {
                var update=WorldPointUpdate.Parse(packet);
                Points=update.Points;
                if(update.MaxStamina>0)playerMaxStamina=update.MaxStamina;
                if(Player is {} actor)actors[playerId]=actor with {
                    MaxHp=update.MaxHp>0?update.MaxHp:actor.MaxHp,
                    MaxTp=update.MaxTp>0?update.MaxTp:actor.MaxTp,
                    MaxStamina=playerMaxStamina};
            }
            else if(packet[0] is 241 or 242 or 243)
            {
                // 0x50f254..0x50f439: independent absolute HP/TP/SP updates.
                var width=packet[0]==243?2:3;
                if(packet.Length!=width+2)throw new InvalidDataException("Unsupported vital update.");
                var value=EoWire.Number(packet.Slice(2,width));
                if(packet[0]==243)playerStamina=value;
                if(Player is {} actor)actors[playerId]=packet[0] switch {
                    241=>actor with {Hp=value},242=>actor with {Tp=value},
                    _=>actor with {Stamina=value}};
            }
            else
            {
                var update=WorldProgressionUpdate.Parse(packet);
                if(update.Level>(ConfirmedLevel??0) && Player is {} leveled)
                {actors[playerId]=leveled with {Emote=new(13,NowMilliseconds)};Sound(60);}
                ConfirmedLevel=update.Level;Points=update.Points;
                Experience=new(0,update.Experience,0);
                Attributes=update.Attributes;AttributeIssue=null;
                playerStamina=update.Stamina;playerMaxStamina=update.MaxStamina;
                if(Player is {} actor)actors[playerId]=actor with {
                    Hp=update.Hp,MaxHp=update.MaxHp,Tp=update.Tp,MaxTp=update.MaxTp,
                    Stamina=update.Stamina,MaxStamina=update.MaxStamina};
            }
            ProgressionIssue=null;
            if(packet[0] is 38 or 100)ObserveTraining(attributes:packet[0]==38,points:true);
        }
        catch(InvalidDataException){ProgressionIssue="Character progression could not be refreshed.";}
        return true;
    }
}
