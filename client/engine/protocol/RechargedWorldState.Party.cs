namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private int partyGeneration;
    public WorldParty? Party {get;private set;}
    public string? PartyIssue {get;private set;}
    private bool PartyReady=>PartyIssue is null && !PartyControlUnconfirmed && partyControl?.Kind is not (2 or 3) && !PartyAcceptancePending && !PartyAcceptanceUnconfirmed && Party is {Members.Count:>=2} group
        && group.Members.Any(m=>m.PlayerId==playerId && string.Equals(m.Name,Player?.Name,StringComparison.OrdinalIgnoreCase));
    public bool CanSendPartyChat=>CanSendChat && PartyReady;
    public string? PartyChatStatus=>ChatMuted?ChatStatus:PartyControlUnconfirmed || partyControl?.Kind is 2 or 3?PartyControlStatus:PartyAcceptancePending || PartyAcceptanceUnconfirmed?PartyAcceptanceStatus:PartyIssue??(PartyReady?CanSendChat?null:ChatStatus??"Party chat unavailable right now.":"Join a party to chat here.");
    private void CancelQueuedPartyChat(bool membershipChanged=false)
    {if((membershipChanged || !PartyReady) && queuedChatId is {} id && chatEntries.Any(e=>e.Id==id && e.Channel==WorldChatChannel.Party))InterruptChat();}
    private bool ApplyParty(ReadOnlySpan<byte> packet)
    {
        if(packet.Length<2 || packet[1]!=225)return false;
        if(packet[0]==1)return ApplyPartyInvitation(packet);
        if(packet[0]==2)return ApplyPartyRefusal(packet);
        if(packet[0]==22 && worldWireVersion==RechargedWireVersion.Current0459)
            return ApplyPartyDetails(packet[2..]);
        var before=Party;
        try
        {
            if(packet[0] is 16 or 241){Party=WorldParty.Parse(packet);PartyIssue=null;}
            else if(packet[0]==17)
            {
                var member=WorldParty.ReadMember(packet[2..]);var old=Party?.Members??[];
                if(old.Any(m=>m.Key==member.Key && m!=member || m.PlayerId==member.PlayerId && m.Key!=member.Key) || old.Count>=64)throw new InvalidDataException("Ambiguous party addition.");
                if(!old.Contains(member))
                {
                    if(member.IsLeader && old.Any(m=>m.IsLeader))throw new InvalidDataException("Ambiguous party leader.");
                    Party=new(old.Append(member).ToArray());
                }
            }
            else if(packet[0]==180)
            {
                // Raw59/50,52ff2f..52ff95 calls63a7cc: replace the leader,
                // not remove the named member. Keys are distinct from player IDs.
                if(packet.Length!=4)throw new InvalidDataException("Unsupported party leader update.");
                var key=EoWire.Number(packet.Slice(2,2));
                if(Party is null || !Party.Members.Any(m=>m.Key==key))throw new InvalidDataException("Unknown party leader.");
                Party=new(Party.Members.Select(m=>m with{IsLeader=m.Key==key}).ToArray());
            }
            else if(packet[0]==27)
            {
                // Current530cce: mode char, key short, clear-party char.
                if(packet.Length!=6)throw new InvalidDataException("Unsupported party leave result.");
                _=EoWire.Number(packet.Slice(2,1));var key=EoWire.Number(packet.Slice(3,2));var clear=EoWire.Number(packet.Slice(5,1));
                RemovePartyMember(key,clear!=0);
            }
            else if(packet[0]==37){Party=new(Array.Empty<WorldPartyMember>());PartyIssue=null;}
            else return false; // Invitations and numeric member updates do not establish membership.
            var changed=before is null?Party is {Members.Count:>0}:Party is null || !before.SameMembers(Party);if(changed)partyGeneration++;
            ReconcilePartyAcceptance(packet[0] is 16 or 241 or 37);ReconcilePartyControl(packet[0] is 16 or 241 or 37);
            CancelQueuedPartyChat(changed);InvalidatePartySkill();return true;
        }
        catch(InvalidDataException){PartyIssue="Party info unavailable. Reconnect to refresh.";CancelQueuedPartyChat();InvalidatePartySkill();return true;}
    }
    private bool ApplyPartyDetails(ReadOnlySpan<byte> body)
    {
        // Current raw17/51: mode, member key, then map(short), HP/TP(chars)
        // or level(short). 63ee54/63ee80/63eeb4 update existing rows only.
        if(body.Length!=5 || Party is not {} group)return false;
        try
        {
            var r=new EoSpanReader(body);int kind=r.ReadNumber(1),key=r.ReadNumber(2);
            var member=group.Members.FirstOrDefault(m=>m.Key==key);
            if(member is null || kind>2)return false;
            var updated=kind switch
            {
                0=>member with {MapId=r.ReadNumber(2)},
                1=>member with {HealthPercent=r.ReadNumber(1),ManaPercent=r.ReadNumber(1)},
                _=>member with {Level=r.ReadNumber(2)}
            };
            if(updated==member)return true;
            Party=group with {Members=group.Members.Select(m=>m.Key==key?updated:m).ToArray()};
            return true;
        }
        catch(InvalidDataException){return false;}
    }
    private void RemovePartyMember(int key,bool clear)
    {
        if(key<0)throw new InvalidDataException("Invalid party member key.");
        var rows=Party?.Members??[];
        if(clear || rows.Any(m=>m.Key==key && m.PlayerId==playerId)){Party=new(Array.Empty<WorldPartyMember>());return;}
        Party=new(rows.Where(m=>m.Key!=key).ToArray());
    }
    private (WorldChatChannel Channel,string? Name,int? PlayerId,string Message) ReadPartyChat(ReadOnlySpan<byte> packet)
    {
        var value=WorldParty.ReadChat(packet);
        var member=Party?.Members.SingleOrDefault(m=>m.Key==value.Key && m.PlayerId==value.PlayerId);
        if(PartyIssue is not null || member is null)throw new InvalidDataException("Unconfirmed party speaker.");
        return (WorldChatChannel.Party,member.Name,value.PlayerId,value.Message);
    }
    private void InterruptParty(){partyGeneration++;Party=null;PartyIssue=null;CancelQueuedPartyChat();}
}
