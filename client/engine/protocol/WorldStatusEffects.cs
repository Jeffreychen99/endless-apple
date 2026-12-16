namespace Endless.Apple.Protocol;

public sealed record SkillStatusDefinition(int MaximumStacks,int DurationMilliseconds);
public sealed record ActiveStatus(bool Server,int Id,int Stacks,long ExpiresAt)
{
    public string ServerName=>Id switch
    {
        0=>"Overcharged",1 or 2=>"Double Exp",3=>"Bounty Hunt",4=>"Power Rush",
        5=>"Free Travel",6=>"Featured Game",_=>$"Server effect {Id}"
    };
}

public sealed partial class RechargedWorldState
{
    public Func<int,SkillStatusDefinition?>? SkillStatusLookup {get;set;}
    public IReadOnlyList<ActiveStatus> ActiveStatuses {get;private set;}=[];
    private readonly Dictionary<(bool Server,int Id),List<long>> statusStacks=[];
    private long nextStatusExpiry=long.MaxValue;

    private void ResetStatuses()
    {
        statusStacks.Clear();ActiveStatuses=[];nextStatusExpiry=long.MaxValue;
    }

    private bool ReceiveStatuses(bool server,byte action,ReadOnlySpan<byte> data)
    {
        int idWidth=server?1:2;
        int width=action switch {38=>server?4:6,17=>4,22 or 27 when !server=>3,30=>idWidth,45=>0,_=>-1};
        if(width<0 || (width==0?!data.IsEmpty:data.Length%width!=0))return false;
        // Validate the whole batch before replacing a snapshot or applying a delta.
        var rows=new List<(int Id,int Count,int Time)>();
        try
        {
            var r=new EoSpanReader(data);
            while(r.Remaining>0)
            {
                int id=r.ReadNumber(idWidth),count=1,time=0;
                if(action is 38 or 17)
                {
                    if(server || action==38)time=r.ReadNumber(3);
                    else _=r.ReadNumber(2);
                    if(!server && action==38)count=r.ReadNumber(1);
                }
                else if(action is 22 or 27)count=r.ReadNumber(1);
                rows.Add((id,count,time));
            }
        }
        catch(InvalidDataException){return false;}
        if(action is 38 or 45)
            foreach(var key in statusStacks.Keys.Where(k=>k.Server==server).ToArray())statusStacks.Remove(key);
        long now=NowMilliseconds;
        foreach(var row in rows)
        {
            var key=(server,row.Id);
            if(action==30 || row.Count==0 && action is 22 or 27){statusStacks.Remove(key);continue;}
            if(action is 22 or 27)
            {
                if(statusStacks.TryGetValue(key,out var stacks) && stacks.Count>row.Count)
                    stacks.RemoveRange(0,stacks.Count-row.Count);
                continue;
            }
            if(server)
            {
                statusStacks[key]=[row.Time==0?long.MaxValue:now+row.Time*1000L];continue;
            }
            if(row.Count==0 || SkillStatusLookup?.Invoke(row.Id) is not {} spec)continue;
            int maximum=Math.Max(1,spec.MaximumStacks);
            long end=spec.DurationMilliseconds<=0?long.MaxValue:now+spec.DurationMilliseconds-row.Time*100L;
            if(end<=now)continue;
            if(!statusStacks.TryGetValue(key,out var entries))statusStacks[key]=entries=[];
            int take=Math.Min(maximum,row.Count);
            if(entries.Count+take>maximum)entries.RemoveRange(0,entries.Count+take-maximum);
            for(int i=0;i<take;i++)entries.Add(end);
        }
        PublishStatuses(now);return true;
    }

    private bool ExpireStatuses()
    {
        if(nextStatusExpiry>NowMilliseconds)return false;
        PublishStatuses(NowMilliseconds);return true;
    }

    private void PublishStatuses(long now)
    {
        var visible=new List<ActiveStatus>(statusStacks.Count);
        nextStatusExpiry=long.MaxValue;
        foreach(var (key,stacks) in statusStacks)
        {
            stacks.RemoveAll(end=>end<=now);
            if(stacks.Count==0)continue;
            nextStatusExpiry=Math.Min(nextStatusExpiry,stacks.Min());
            visible.Add(new(key.Server,key.Id,stacks.Count,stacks.Max()));
        }
        if(visible.Count<statusStacks.Count)
            foreach(var key in statusStacks.Where(pair=>pair.Value.Count==0).Select(pair=>pair.Key).ToArray())statusStacks.Remove(key);
        ActiveStatuses=visible.AsReadOnly();
    }
}
