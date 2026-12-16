using System.Text;
namespace Endless.Apple.Protocol;

public sealed record CharacterCreationLimits(int SkinCount,int HairStyles,int MaxNameLength)
{
    public bool Allows(NewCharacterDraft draft)=>draft.Valid && draft.Skin<SkinCount &&
        draft.HairStyle<=HairStyles && draft.Name.Length<=MaxNameLength;
}

public sealed record NewCharacterDraft(string Name,int Gender,int Skin,int HairStyle,int HairColor,bool Iron,bool Survival)
{
    public bool Valid=>Name.Length is >=1 and <=14 && Name.All(char.IsAsciiLetterOrDigit) &&
        Gender is 0 or 1 && Skin is >=0 and <16 && HairStyle is >=0 and <=300 && HairColor is >=0 and <12;
}

public sealed record CharacterDeletionOffer(RechargedCharacter Character,int Ticket)
{
    private int closed;
    public void Cancel()=>Interlocked.Exchange(ref closed,1);
    internal bool TryConsume()=>Interlocked.Exchange(ref closed,1)==0;
}
internal sealed record RosterRequest(NewCharacterDraft? Draft=null,int? DeleteId=null,CharacterDeletionOffer? Confirmation=null,RosterPasswordChange? Password=null,RosterEmailChange? Email=null);

// The roster and socket reader share this signal. Only the reader writes packets.
public sealed class CharacterCreationRequests
{
    private TaskCompletionSource<RosterRequest> request=new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal Task OpenRequested=>request.Task;
    public bool RequestOpen()=>request.TrySetResult(new());
    public bool Submit(NewCharacterDraft draft)=>draft.Valid && request.TrySetResult(new(Draft:draft));
    public bool RequestDelete(int id)=>id>0 && request.TrySetResult(new(DeleteId:id));
    public bool ConfirmDelete(CharacterDeletionOffer offer)=>request.TrySetResult(new(Confirmation:offer));
    public bool RequestPasswordChange(RosterPasswordChange change)=>change.Valid && request.TrySetResult(new(Password:change));
    public bool RequestEmailChange(RosterEmailChange change)=>change.Valid && request.TrySetResult(new(Email:change));
    internal RosterRequest Consume()
    {
        var value=request.Task.GetAwaiter().GetResult();request=new(TaskCreationOptions.RunContinuationsAsynchronously);
        return value;
    }
}
public sealed partial class RechargedSession
{
    internal byte[] RequestCharacterDeletion(int id)
    {
        if(wireVersion!=RechargedWireVersion.Current0459 || id<=0)throw new ArgumentException("Invalid character identifier.");
        return Packet(20,50,EoWire.Number(id,4)); // 4fcafc: raw 15/9, selected character id
    }
    internal byte[] ConfirmCharacterDeletion(CharacterDeletionOffer offer)
    {
        if(wireVersion!=RechargedWireVersion.Current0459 || offer.Character.Id<=0 || offer.Ticket<=0)
            throw new ArgumentException("Invalid character deletion offer.");
        return Packet(27,50,[..EoWire.Number(offer.Ticket,2),..EoWire.Number(offer.Character.Id,4)]); // 4fcb80: raw 21/9
    }
    internal byte[] CreateCharacter(int ticket,NewCharacterDraft draft)
    {
        if(wireVersion!=RechargedWireVersion.Current0459 || ticket<10 || !draft.Valid)
            throw new ArgumentException("Invalid character creation request.");
        return Packet(16,50,[..EoWire.Number(ticket,2),..EoWire.Number(draft.Gender,2),..EoWire.Number(draft.HairStyle,2),
            ..EoWire.Number(draft.HairColor,2),..EoWire.Number(draft.Skin,2),..EoWire.Number(draft.Iron?1:0,1),
            ..EoWire.Number(draft.Survival?1:0,1),255,..Encoding.ASCII.GetBytes(draft.Name),255]);
    }
    internal byte[] OpenCharacterCreator()
    {
        if(wireVersion!=RechargedWireVersion.Current0459)throw new InvalidOperationException("Character creation requires 0.4.59.");
        // 49dc4a -> 4fca54 sends NEW followed by a single field terminator.
        return Packet(1,50,[(byte)'N',(byte)'E',(byte)'W',255]);
    }
}
