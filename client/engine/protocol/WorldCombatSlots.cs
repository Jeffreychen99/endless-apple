namespace Endless.Apple.Protocol;

public enum CombatSlotGroup { Attack,Passive }
public sealed record CombatSlots(IReadOnlyList<int> Attack,IReadOnlyList<int> Passive)
{
    public IReadOnlyList<int> Row(CombatSlotGroup group)=>group==CombatSlotGroup.Attack?Attack:Passive;
    internal static CombatSlots Read(ReadOnlySpan<byte> data)
    {
        if(data.Length!=24)throw new InvalidDataException("Invalid combat slot snapshot.");
        var r=new EoSpanReader(data);
        int[] Row(ref EoSpanReader input)
        {
            var ids=new int[3];
            for(int i=0;i<ids.Length;i++){ids[i]=input.ReadNumber(2);input.ReadNumber(2);}
            return ids;
        }
        return new(Array.AsReadOnly(Row(ref r)),Array.AsReadOnly(Row(ref r)));
    }
    internal CombatSlots With(CombatSlotGroup group,int index,int skill)
    {
        var ids=Row(group).ToArray();
        if(skill>0)for(int i=0;i<ids.Length;i++)if(ids[i]==skill)ids[i]=0;
        ids[index]=skill;
        return group==CombatSlotGroup.Attack?this with {Attack=Array.AsReadOnly(ids)}:this with {Passive=Array.AsReadOnly(ids)};
    }
}
internal sealed record CombatSlotEdit(CombatSlotGroup Group,int Index,int Skill,int Old,int ClassId,int Scene);
public sealed partial class RechargedSession
{
    internal byte[] EditCombatSlot(CombatSlotEdit edit)
    {
        // 78b39e/78b4af place skills; both right-click remove paths send selector zero.
        int selector=edit.Skill>0 && edit.Group==CombatSlotGroup.Attack?2:0;
        return Packet(edit.Skill==0?(byte)30:(byte)21,104,
            [..EoWire.Number(selector,1),..EoWire.Number(edit.Index,1),..EoWire.Number(0,1),..EoWire.Number(edit.Skill==0?edit.Old:edit.Skill,2)]);
    }
}
public sealed partial class RechargedWorldState
{
    public CombatSlots? EquippedCombatSkills {get;private set;}
    public Func<int,CombatSlotGroup?>? CombatSkillGroup {private get;set;}
    private CombatSlotEdit? combatSlotEdit;
    private bool combatSlotSent;
    private long combatSlotDeadline;
    public bool CombatSlotPending=>combatSlotEdit is not null;
    public string? CombatSlotStatus {get;private set;}
    private void SetConfirmedClass(int classId)
    {
        if(ConfirmedClassId is {} previous && previous!=classId)
        {
            EquippedCombatSkills=null;
            EndCombatSlot(null);
        }
        ConfirmedClassId=classId;
    }
    private bool ReceiveCombatSlotRefusal(ReadOnlySpan<byte> body)
    {
        if(body.Length!=3 || !combatSlotSent || combatSlotEdit is not {} edit)return false;
        int skill=EoWire.Number(body[1..]);
        if(skill!=(edit.Skill==0?edit.Old:edit.Skill))return false;
        string? reason=EoWire.Number(body[..1]) switch
        {
            0=>"This skill cannot be equipped in an active slot.",
            1=>"This skill cannot be equipped in a passive slot.",
            2=>"This skill cannot be equipped in an attack slot.",
            4=>"The character does not meet the level requirement.",
            5=>"The character does not meet the class requirement.",
            6 or 7=>"That skill is already equipped.",
            _=>null
        };
        if(reason is null)return false;
        EndCombatSlot(reason);
        return true;
    }
    private bool CanEditCombatSlot(CombatSlotEdit edit)=>Entered && !TransitionPending && !HumanVerificationRequired &&
        SceneRevision==edit.Scene && ConfirmedClassId==edit.ClassId && EquippedCombatSkills?.Row(edit.Group)[edit.Index]==edit.Old &&
        (edit.Skill==0 || Skills?.Entries.Any(s=>s.Id==edit.Skill)==true && CombatSkillGroup?.Invoke(edit.Skill)==edit.Group);
    public bool RequestCombatSlot(CombatSlotGroup group,int index,int skill)
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459 || CombatSlotPending || !Enum.IsDefined(group) || index is <0 or >=3 ||
            EquippedCombatSkills is not {} slots || ConfirmedClassId is not {} job || skill<0)return false;
        var edit=new CombatSlotEdit(group,index,skill,slots.Row(group)[index],job,SceneRevision);
        if(edit.Old==skill || !CanEditCombatSlot(edit) || !moves.Writer.TryWrite(new(CommandKind.CombatSlot,0,Generation:edit.Scene)))return false;
        combatSlotEdit=edit;combatSlotSent=false;combatSlotDeadline=NowMilliseconds+15000;CombatSlotStatus="Waiting for the server…";return true;
    }
    private byte[]? DispatchCombatSlot(RechargedSession session)
    {
        if(combatSlotEdit is not {} edit || combatSlotSent)return null;
        if(!CanEditCombatSlot(edit)){EndCombatSlot("The class or slots changed.");return null;}
        combatSlotSent=true;return session.EditCombatSlot(edit);
    }
    private void EndCombatSlot(string? status)
    {combatSlotEdit=null;combatSlotSent=false;combatSlotDeadline=0;CombatSlotStatus=status;}
    private bool CheckCombatSlot()
    {
        if(combatSlotEdit is not {} edit)return false;
        if(edit.Scene!=SceneRevision && !combatSlotSent){EndCombatSlot("The map changed.");return true;}
        if(combatSlotDeadline==0 || NowMilliseconds<combatSlotDeadline)return false;
        if(!combatSlotSent)EndCombatSlot("Slot edit expired.");
        else {combatSlotDeadline=0;CombatSlotStatus="Unconfirmed. Waiting for refreshed slots or reconnect.";}
        return true;
    }
    private bool ReceiveCombatSlots(byte action,ReadOnlySpan<byte> body)
    {
        try
        {
            if(action==241)EquippedCombatSkills=CombatSlots.Read(body);
            else
            {
                if(body.Length!=6 || EquippedCombatSkills is not {} slots)return false;
                var r=new EoSpanReader(body);
                int group=r.ReadNumber(1),index=r.ReadNumber(1),row=r.ReadNumber(1),skill=r.ReadNumber(2),job=r.ReadNumber(1);
                if(group>1 || index>=3 || row!=0 || job!=ConfirmedClassId)return false;
                EquippedCombatSkills=slots.With((CombatSlotGroup)group,index,skill);
            }
            if(combatSlotEdit is {} edit && combatSlotSent && (action==241 || EquippedCombatSkills.Row(edit.Group)[edit.Index]==edit.Skill))
                EndCombatSlot(EquippedCombatSkills.Row(edit.Group)[edit.Index]==edit.Skill?"Combat slots updated.":"The server kept a different skill in this slot.");
            return true;
        }
        catch(InvalidDataException){return false;}
    }
}
