using System.Text;
namespace Endless.Apple.Protocol;

public enum SocialListKind { Friends,Ignored }

public sealed class RechargedSocialDirectory
{
    public int Capacity {get;private set;}=100;
    public IReadOnlyList<string>? Friends {get;private set;}
    public IReadOnlyList<string>? Ignored {get;private set;}
    public IReadOnlyList<string>? Names(SocialListKind kind)=>kind==SocialListKind.Friends?Friends:Ignored;
    // Server lists can include legacy character names such as Vult-r.
    public static bool ValidName(string name)=>name.Length is >0 and <=32 &&
        name.All(c=>c is >= '!' and <= '~' && c!=';');
    private HashSet<string> ignoredNames=new(StringComparer.OrdinalIgnoreCase);
    public bool Ignores(string? name)=>name is not null && ignoredNames.Contains(name);
    internal void Receive(ReadOnlySpan<byte> packet)
    {
        if(packet.Length<2 || packet[1]!=222)return;
        if(packet[0]==36)
        {
            if(packet.Length>=4)
            {
                try{Capacity=EoWire.Number(packet.Slice(2,2));}catch(InvalidDataException){}
            }
            return;
        }
        if(packet[0] is not (241 or 242))return;
        // Windows 5447bd..544844 replaces the corresponding list; 6911bc and
        // 6917e4 split names on ';' and retain a trailing unterminated name.
        var raw=Encoding.Latin1.GetString(packet[2..]).Split(';',StringSplitOptions.RemoveEmptyEntries);
        if(!raw.All(ValidName))return;
        var names=Array.AsReadOnly(raw.Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        if(packet[0]==241)Friends=names;
        else {Ignored=names;ignoredNames=new(names,StringComparer.OrdinalIgnoreCase);}
    }
}

public sealed partial class RechargedSession
{
    public RechargedSocialDirectory SocialDirectory {get;}=new();
    internal byte[] ClearSocialLists()=>Packet(45,222,EoWire.Number(1,1));
    internal byte[] OpenSocialPanel()=>Packet(36,222,EoWire.Number(1,1));
    internal byte[] EditSocialList(SocialListKind kind,string name,bool add)
    {
        if(wireVersion!=RechargedWireVersion.Current0459 || !RechargedSocialDirectory.ValidName(name) || !Enum.IsDefined(kind))
            throw new ArgumentException("Unsupported social list change.");
        // 507818/5078d0 (friends) and 507988/507a40 (ignore).
        return Packet(add?(byte)17:(byte)30,222,[..EoWire.Number((int)kind,1),..Encoding.ASCII.GetBytes(name)]);
    }
}

public sealed partial class RechargedWorldState
{
    public RechargedSocialDirectory SocialDirectory {get;private set;}=new();
    private sealed record SocialEdit(SocialListKind Kind,string Name,bool Add,IReadOnlyList<string> Baseline,long Deadline);
    private SocialEdit? socialEdit;
    private bool socialSent;
    private readonly SocialEdit?[] uncertainSocialEdits=new SocialEdit?[2];
    public bool SocialEditPending=>socialEdit is not null || socialClear is not null;
    public string? SocialStatus {get;private set;}

    private bool socialPanelOpen;
    public bool SetSocialPanel(bool open)
    {
        if(!open){socialPanelOpen=false;return true;}
        if(worldWireVersion!=RechargedWireVersion.Current0459 || socialPanelOpen || !Entered || TransitionPending ||
            HumanVerificationRequired || !moves.Writer.TryWrite(new(CommandKind.SocialPanel,0,Generation:SceneRevision)))return false;
        socialPanelOpen=true;return true;
    }

    private void EndSocialEdits()
    {
        socialPanelOpen=false;socialClear=null;clearSent=false;clearDeadline=0;socialEdit=null;socialSent=false;Array.Clear(uncertainSocialEdits);EndImport(null);
    }

    public bool RequestSocialEdit(SocialListKind kind,string name,bool add)=>!SocialImportPending && QueueSocialEdit(kind,name,add);
    private bool QueueSocialEdit(SocialListKind kind,string name,bool add)
    {
        name=name.Trim();
        if(worldWireVersion!=RechargedWireVersion.Current0459 || !Enum.IsDefined(kind) || !Entered || TransitionPending ||
            HumanVerificationRequired || SocialEditPending || !RechargedSocialDirectory.ValidName(name) ||
            SocialDirectory.Names(kind) is not {} list || ReferenceEquals(list,uncertainSocialEdits[(int)kind]?.Baseline) || list.Contains(name,StringComparer.OrdinalIgnoreCase)==add)return false;
        if(add && list.Count>=SocialDirectory.Capacity){SocialStatus=$"This list already has {SocialDirectory.Capacity} characters.";return false;}
        if(!moves.Writer.TryWrite(new(CommandKind.SocialEdit,0,Generation:SceneRevision)))return false;
        socialEdit=new(kind,name,add,list,NowMilliseconds+15000);socialSent=false;
        SocialStatus="Waiting for the server to update the list…";return true;
    }

    private byte[]? DispatchSocialEdit(RechargedSession session,WorldCommand command)
    {
        if(socialEdit is not {} edit || socialSent)return null;
        if(!Entered || TransitionPending || HumanVerificationRequired || command.Generation!=SceneRevision ||
            !ReferenceEquals(SocialDirectory.Names(edit.Kind),edit.Baseline))
        {socialEdit=null;SocialStatus="The list or scene changed. Check the list before trying again.";return null;}
        socialSent=true;return session.EditSocialList(edit.Kind,edit.Name,edit.Add);
    }
    private static string ChangedMessage(SocialEdit edit)=>edit.Add?$"Added {edit.Name}.":$"Removed {edit.Name}.";
    private bool ReconcileSocialList()
    {
        if(socialClear is not null)return ReconcileClear();
        if(socialEdit is not {} edit)
        {
            for(int i=0;i<uncertainSocialEdits.Length;i++)
            {
                if(uncertainSocialEdits[i] is not {} old || SocialDirectory.Names(old.Kind) is not {} refreshed ||
                    ReferenceEquals(refreshed,old.Baseline))continue;
                uncertainSocialEdits[i]=null;
                SocialStatus=refreshed.Contains(old.Name,StringComparer.OrdinalIgnoreCase)==old.Add
                    ?ChangedMessage(old):"The server refreshed the list without applying the change.";
                return true;
            }
            return false;
        }
        var names=SocialDirectory.Names(edit.Kind);
        if(socialSent && names is not null && !ReferenceEquals(names,edit.Baseline) &&
            names.Contains(edit.Name,StringComparer.OrdinalIgnoreCase)==edit.Add)
        {socialEdit=null;SocialStatus=ChangedMessage(edit);return true;}
        if(NowMilliseconds<edit.Deadline)return false;
        if(socialSent)uncertainSocialEdits[(int)edit.Kind]=edit;
        socialEdit=null;SocialStatus="The server has not confirmed that change. Wait for a fresh list or reconnect.";return true;
    }
}
