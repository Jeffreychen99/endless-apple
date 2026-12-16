using System.Text;
using Endless.Apple.Protocol;

namespace Endless.Apple.World;

public sealed record DesktopDialog(string Title,string Text);

/// <summary>Current EDS dialog pairs and interface strings; IDs are one-based.</summary>
public sealed class DialogCatalog
{
    private readonly DesktopDialog[] dialogs;
    private readonly string[] labels;
    private DialogCatalog(DesktopDialog[] dialogs,string[] labels){this.dialogs=dialogs;this.labels=labels;}
    public DesktopDialog? Find(int id)=>id>0 && id<=dialogs.Length?dialogs[id-1]:null;
    public string? Label(int id)=>id>0 && id<=labels.Length?labels[id-1]:null;
    public int Count=>dialogs.Length;
    public static DialogCatalog Load(string root,int language=0)
    {
        if(language is <0 or >3)throw new ArgumentOutOfRangeException(nameof(language));
        var directory=Path.Combine(root,"data","data");
        var english=Parse(File.ReadAllBytes(Path.Combine(directory,"dat002.eds")));
        if(language==0)return english;
        var localized=Path.Combine(directory,$"dat{language+2:000}.eds");
        try{return Parse(File.ReadAllBytes(localized));}
        catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException){return english;}
    }
    public static DialogCatalog Parse(ReadOnlySpan<byte> data)
    {
        // Official630cca..631060: pairs, then single strings.631918 decodes
        // backwards using the already-decoded next byte, with a third-byte bias.
        if(data.Length<9 || !data[..5].SequenceEqual(new byte[]{69,68,83,5,4}))throw new InvalidDataException("Unsupported dialog table.");
        var reader=new EoSpanReader(data[5..]);
        var count=reader.ReadNumber(2);if(count>4096)throw new InvalidDataException("Too many dialogs.");
        var dialogs=new DesktopDialog[count];
        for(var i=0;i<count;i++)dialogs[i]=new(ReadText(ref reader),ReadText(ref reader));
        count=reader.ReadNumber(2);if(count>10000)throw new InvalidDataException("Too many interface strings.");
        var labels=new string[count];for(var i=0;i<count;i++)labels[i]=ReadText(ref reader);
        reader.EnsureEnd();
        return new(dialogs,labels);
    }
    internal static string ReadText(ref EoSpanReader reader)
    {
        var length=reader.ReadNumber(1);
        var bytes=reader.ReadBytes(length).ToArray();
        for(var i=length-2;i>=0;i--)bytes[i]=unchecked((byte)(bytes[i]-bytes[i+1]+((i+1)%3==0?1:0)));
        return Encoding.Latin1.GetString(bytes);
    }
}
