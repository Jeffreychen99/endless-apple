namespace Endless.Apple.Protocol;

public sealed record WorldEntryNews(IReadOnlyList<string> Entries)
{
    internal static WorldEntryNews? Read(ReadOnlySpan<byte> body)
    {
        var entries = new List<string>();
        for (int i = 0; i < 8 && !body.IsEmpty; i++)
        {
            int end = body.IndexOf((byte)255);
            var field = end < 0 ? body : body[..end];
            if (field.Length > 1 && WorldChat.Text(field, 2048) is { Length: > 0 } text)
                entries.Add(text);
            body = end < 0 ? [] : body[(end + 1)..];
        }
        return entries.Count == 0 ? null : new(entries.AsReadOnly());
    }
}

public sealed partial class RechargedWorldState
{
    public WorldEntryNews? EntryNews { get; private set; }

    private bool ReceiveEntryNews(ReadOnlySpan<byte> body)
    {
        EntryNews = WorldEntryNews.Read(body);
        return true;
    }

    public void DismissEntryNews(WorldEntryNews news)
    {
        if (ReferenceEquals(EntryNews, news)) EntryNews = null;
    }
}
