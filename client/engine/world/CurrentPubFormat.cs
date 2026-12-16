namespace Endless.Apple.World;

/// <summary>Verified current EPF envelope; each catalog still owns its versioned record layout.</summary>
internal static class CurrentPubFormat
{
    public const int HeaderLength=13;
    public static byte GameplayRevision(ReadOnlySpan<byte> data) =>
        data.Length>=HeaderLength && data[11] is 58 or 61 ? data[11] :
            throw new InvalidDataException("Unsupported gameplay table revision.");
    public static ReadOnlySpan<byte> Records(ReadOnlySpan<byte> data,ReadOnlySpan<byte> signature,byte revision)
    {
        if(data.Length<HeaderLength || signature.Length!=3 || !data[..3].SequenceEqual(signature) || data[10]!=5 || data[11]!=revision)
            throw new InvalidDataException("Unsupported publication table version.");
        return data[HeaderLength..];
    }
}
