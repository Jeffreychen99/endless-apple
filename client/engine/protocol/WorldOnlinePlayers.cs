using System.Text;
namespace Endless.Apple.Protocol;

public enum OnlineRosterFilter { All,Friends,Guild }

public sealed record WorldOnlinePlayer(string Name,string Title,int Marker,int ClassId,string Guild);
public sealed record WorldOnlinePlayers(IReadOnlyList<WorldOnlinePlayer> Entries)
{
    public string? GuildFor(string? name)
    {
        var guild=Entries.FirstOrDefault(p=>string.Equals(p.Name,name,StringComparison.OrdinalIgnoreCase))?.Guild;
        return string.IsNullOrWhiteSpace(guild)?null:guild.TrimEnd();
    }
    internal WorldOnlinePlayers WithGuildTag(string name,string tag)
    {
        for(int i=0;i<Entries.Count;i++)
        {
            var row=Entries[i];
            if(!string.Equals(name,row.Name,StringComparison.OrdinalIgnoreCase))continue;
            if(string.Equals(tag,row.Guild.TrimEnd(),StringComparison.OrdinalIgnoreCase))return this;
            var rows=Entries.ToArray();rows[i]=row with {Guild=tag};
            return new(Array.AsReadOnly(rows));
        }
        return this;
    }

    public IEnumerable<WorldOnlinePlayer> Visible(OnlineRosterFilter filter,string? owner,IReadOnlyList<string>? friends,string? knownGuild=null)
    {
        IEnumerable<WorldOnlinePlayer> result=Entries;
        if(filter==OnlineRosterFilter.Guild)
        {
            var guild=knownGuild?.TrimEnd()??GuildFor(owner);
            result=result.Where(p=>!string.IsNullOrEmpty(guild) && string.Equals(p.Guild.TrimEnd(),guild,StringComparison.OrdinalIgnoreCase));
        }
        if(filter==OnlineRosterFilter.Friends)
        {
            var names=friends?.ToHashSet(StringComparer.OrdinalIgnoreCase);
            result=result.Where(p=>names?.Contains(p.Name)==true);
        }
        return result.OrderBy(p=>p.Name,StringComparer.OrdinalIgnoreCase);
    }
    public static WorldOnlinePlayers Parse(ReadOnlySpan<byte> packet)
    {
        // Current517ce4 ->5a31d0: count short and FF, then name/title/
        // marker-char + class-char + guild fields, each terminated by FF.
        if(packet.Length<5 || packet.Length>64003 || packet[0]!=38 || packet[1]!=223 || packet[4]!=255)
            throw new InvalidDataException("Unsupported online player list.");
        var count=EoWire.Number(packet.Slice(2,2));if(count>4096)throw new InvalidDataException("Too many online players.");
        var rest=packet[5..];var rows=new List<WorldOnlinePlayer>(count);var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for(var i=0;i<count;i++)
        {
            var name=Text(Take(ref rest),32);var title=Text(Take(ref rest),128);var metadata=Take(ref rest,i==count-1);
            if(name.Length==0 || !names.Add(name) || metadata.Length<2)throw new InvalidDataException("Invalid online player identity.");
            var marker=EoWire.Number(metadata[..1]);var characterClass=EoWire.Number(metadata.Slice(1,1));
            rows.Add(new(name,title,marker,characterClass,Text(metadata[2..],128)));
        }
        if(!rest.IsEmpty)throw new InvalidDataException("Trailing online player data.");
        return new(rows.AsReadOnly());
    }
    private static ReadOnlySpan<byte> Take(ref ReadOnlySpan<byte> rest,bool allowFinal=false)
    {var end=rest.IndexOf((byte)255);if(end<0){if(!allowFinal)throw new InvalidDataException("Unterminated online player field.");var last=rest;rest=[];return last;}var field=rest[..end];rest=rest[(end+1)..];return field;}
    private static string Text(ReadOnlySpan<byte> value,int limit)
    {
        if(value.Length>limit || value.ContainsAnyInRange((byte)0,(byte)31) || value.ContainsAnyInRange((byte)127,(byte)159))throw new InvalidDataException("Invalid online player text.");
        return Encoding.Latin1.GetString(value);
    }
}
