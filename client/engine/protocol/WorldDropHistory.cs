namespace Endless.Apple.Protocol;

public sealed record DropHistoryEntry(int ItemId,int MinutesAgo);
public sealed record WorldDropHistory(int MapId,IReadOnlyList<DropHistoryEntry> Entries)
{
    internal static WorldDropHistory Read(ReadOnlySpan<byte> body)
    {
        var r=new EoSpanReader(body);
        int map=r.ReadNumber(2),count=r.ReadNumber(2);
        if(count*8!=r.Remaining)throw new InvalidDataException("Invalid drop history row count.");
        var entries=new DropHistoryEntry[count];
        for(int i=0;i<count;i++)
        {
            int item=r.ReadNumber(2);r.ReadNumber(2);
            entries[i]=new(item,r.ReadNumber(4));
        }
        return new(map,Array.AsReadOnly(entries));
    }
}
public sealed partial class RechargedWorldState
{
    public WorldDropHistory? DropHistory {get;private set;}
    private bool ReceiveDropHistory(ReadOnlySpan<byte> body)
    {
        try{DropHistory=WorldDropHistory.Read(body);return true;}
        catch(InvalidDataException){return false;}
    }
}
