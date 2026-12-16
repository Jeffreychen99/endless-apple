using System.Text;

namespace Endless.Apple.Protocol;

/// <summary>Current server dialog: two FF-delimited strings and optional presentation short.</summary>
public sealed record RechargedServerNotice(string Title,string Text,int PresentationId)
{
    public string Message => string.Join(" · ",new[]{Title,Text}.Where(s=>s.Length>0));

    public static RechargedServerNotice? Parse(ReadOnlySpan<byte> body)
    {
        // Current wire 30/3, normalized to domain 35/3. Official 0x508493..0x5085f2.
        if(body.Length<2 || body[0]!=35 || body[1]!=3)return null;
        var remaining=body[2..];
        var title=Take(ref remaining);
        var text=Take(ref remaining);
        var presentation=remaining.Length switch {0=>0,2=>EoWire.Number(remaining),_=>throw new InvalidDataException("Unsupported server notice presentation.")};
        if(title.Length==0 && text.Length==0)throw new InvalidDataException("Empty server notice.");
        return new(title,text,presentation);
    }

    private static string Take(ref ReadOnlySpan<byte> remaining)
    {
        var end=remaining.IndexOf((byte)255);
        if(end<0 || end>1024)throw new InvalidDataException("Invalid server notice text length.");
        var field=remaining[..end];
        foreach(var value in field)
            if(value<32 && value is not (9 or 10 or 13) || value==127)
                throw new InvalidDataException("Invalid server notice text.");
        var text=Encoding.Latin1.GetString(field).Replace("\r\n","\n").Replace('\r','\n').Trim();
        remaining=remaining[(end+1)..];
        return text;
    }
}
