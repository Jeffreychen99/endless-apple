namespace Endless.Apple.Protocol;

// The 0.4.59 importer (690d1c/690f64) reads one name per line, discards
// comments and accepts 3..20 characters. Merge through acknowledged edits so
// importing a single Mac-selected file also preserves the other account list.
public sealed record SocialImportPreview(SocialListKind Kind,IReadOnlyList<string> Names)
{
    public static SocialImportPreview Read(string filename,TextReader reader)
    {
        var kind=Path.GetFileName(filename).ToLowerInvariant() switch
        {
            "friends.ini"=>SocialListKind.Friends,"ignore.ini"=>SocialListKind.Ignored,
            _=>throw new InvalidDataException("Choose friends.ini or ignore.ini from your Windows client.")
        };
        var names=new List<string>();var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while(reader.ReadLine() is {} line)
        {
            var name=line.Trim();
            if(name.Length is >=3 and <=20 && !name.StartsWith('#') && RechargedSocialDirectory.ValidName(name) && seen.Add(name))names.Add(name);
        }
        return new(kind,names.AsReadOnly());
    }
}
public sealed partial class RechargedWorldState
{
    private SocialImportPreview? socialImport;
    private int importNext,importConfirmed;
    private string? importInFlight;
    public bool SocialImportPending=>socialImport is not null;
    public bool RequestSocialImport(SocialImportPreview preview)
    {
        if(socialImport is not null || SocialEditPending || !Entered || TransitionPending || HumanVerificationRequired ||
            worldWireVersion!=RechargedWireVersion.Current0459 || !Enum.IsDefined(preview.Kind) ||
            SocialDirectory.Names(preview.Kind) is not {} baseline || preview.Names.Count==0 ||
            preview.Names.Any(name=>!RechargedSocialDirectory.ValidName(name)))return false;
        var missing=preview.Names.Distinct(StringComparer.OrdinalIgnoreCase).Except(baseline,StringComparer.OrdinalIgnoreCase).ToArray();
        socialImport=new(preview.Kind,missing);importNext=importConfirmed=0;importInFlight=null;
        return AdvanceImport();
    }
    private bool AdvanceImport()
    {
        if(socialImport is not {} batch || socialEdit is not null)return false;
        var names=SocialDirectory.Names(batch.Kind);
        if(!Entered || TransitionPending || HumanVerificationRequired || names is null)
        {EndImport($"Import interrupted after {importConfirmed} confirmed additions.");return true;}
        if(importInFlight is {} sent)
        {
            if(!names.Contains(sent,StringComparer.OrdinalIgnoreCase))
            {EndImport($"Import stopped at {sent} after {importConfirmed} confirmed additions. Check the list before retrying.");return true;}
            importInFlight=null;importConfirmed++;
        }
        while(importNext<batch.Names.Count)
        {
            var next=batch.Names[importNext++];
            if(names.Contains(next,StringComparer.OrdinalIgnoreCase))continue;
            if(!QueueSocialEdit(batch.Kind,next,true)){EndImport($"Could not add {next}. {importConfirmed} additions confirmed.");return true;}
            importInFlight=next;SocialStatus=$"Importing {next} ({importNext}/{batch.Names.Count})…";return true;
        }
        EndImport($"Import complete. {importConfirmed} new character{(importConfirmed==1?"":"s")} added.");return true;
    }
    private void EndImport(string? status)
    {socialImport=null;importInFlight=null;SocialStatus=status;}
}
