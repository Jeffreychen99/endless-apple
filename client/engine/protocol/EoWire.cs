namespace Endless.Apple.Protocol;

/// <summary>EO base-253 numbers and length-delimited TCP frames. No credentials or gameplay writes.</summary>
public static class EoWire
{
    public static byte[] Number(int value, int width)
    {
        var result = new byte[CheckedWidth(value,width)];
        WriteNumber(value,result);
        return result;
    }

    /// <summary>Write a canonical number into an existing buffer without allocating.</summary>
    public static void WriteNumber(int value,Span<byte> destination)
    {
        CheckedWidth(value,destination.Length);
        destination.Fill(254);
        for(var i=0;i==0 || value>0;i++,value/=253)
            destination[i]=(byte)(value%253+1);
    }

    private static int CheckedWidth(int value,int width)
    {
        var limit=width switch {1=>253L,2=>64009L,3=>16194277L,4=>4097152081L,_=>0};
        if(value<0 || value>=limit)throw new ArgumentOutOfRangeException(nameof(value));
        return width;
    }

    public static int Number(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is < 1 or > 4) throw new InvalidDataException("Invalid number width.");
        long result = 0, place = 1;
        var padding = false;
        foreach (var b in bytes)
        {
            if (b is 0 or 255 || (padding && b != 254)) throw new InvalidDataException("Invalid EO number.");
            if (b == 254) padding = true;
            else result += (b - 1) * place;
            place *= 253;
        }
        if (result > int.MaxValue) throw new InvalidDataException("EO number exceeds the supported range.");
        return (int)result;
    }

    public static byte[] Frame(byte[] body)
    {
        if (body.Length < 2) throw new InvalidDataException("Missing packet identifiers.");
        CheckedWidth(body.Length,2);
        var frame=new byte[body.Length+2];
        WriteNumber(body.Length,frame.AsSpan(0,2));
        body.CopyTo(frame,2);
        return frame;
    }

    public static async Task<byte[]> ReadFrameAsync(Stream stream, CancellationToken token,Action? received=null)
    {
        var header = new byte[2];
        await stream.ReadExactlyAsync(header, token).ConfigureAwait(false);
        var length = Number(header);
        if (length < 2) throw new InvalidDataException("Invalid packet length.");
        var body = new byte[length];
        await stream.ReadExactlyAsync(body, token).ConfigureAwait(false);
        received?.Invoke();
        return body;
    }
}
