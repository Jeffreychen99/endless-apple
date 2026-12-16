using System.Text;
namespace Endless.Apple.Protocol;

public sealed record WorldBoardDraft(string Title,string Body)
{
    public const int TitleLimit=32,BodyLimit=450;
    public override string ToString()=>nameof(WorldBoardDraft);
    public string WireBody=>Body.Replace("\r\n","\r",StringComparison.Ordinal).Replace('\n','\r');
    public string? Validate()
    {
        if(string.IsNullOrWhiteSpace(Title))return "Enter a subject.";
        if(Title.Length>TitleLimit)return "Use at most 32 characters in the subject.";
        if(Title.Any(c=>c is <' ' or >'~'))return "Use plain letters, numbers and punctuation in the subject.";
        if(string.IsNullOrWhiteSpace(Body))return "Enter a notice.";
        if(WireBody.Length>BodyLimit)return "Use at most 450 characters in the notice.";
        if(WireBody.Any(c=>c!='\r' && (c is <' ' or >'~')))return "Use plain letters, numbers and punctuation in the notice.";
        return null;
    }
    internal byte[] Payload(int context)
    {
        if(context is <1 or >64008 || Validate() is not null)throw new ArgumentException("Invalid board notice.");
        // Current502c28: context short, FF, subject, FF, body, FF.
        return [..EoWire.Number(context,2),255,..Encoding.Latin1.GetBytes(Title),255,..Encoding.Latin1.GetBytes(WireBody),255];
    }
}
