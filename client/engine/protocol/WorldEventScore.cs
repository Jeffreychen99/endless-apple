namespace Endless.Apple.Protocol;

public readonly record struct EventScoreChange(bool Increased, long StartedAt);
public sealed record EventScoreRow(int Team,string Name,int Points);
public sealed record EventScore(int First,int Second,bool Percentage,IReadOnlyList<EventScoreRow> Players,long Until)
{
    public int HighlightedTeams {get;init;}
    public EventScoreChange? FirstChange {get;init;}
    public EventScoreChange? SecondChange {get;init;}
    private long RosterUntil {get;init;}
    private int FirstPoints {get;init;}
    private int SecondPoints {get;init;}

    internal bool IsVisible(long now) => (Until == 0 || now < Until) &&
        (RosterUntil == 0 || now < RosterUntil);

    // Windows ticks both counters while the overlay is visible. If the point
    // timer expires first, the remaining roster time resumes on the next show.
    private long ResumeRosterTimer(long now)
    {
        if (RosterUntil == 0) return 0;
        long stoppedAt = Until == 0 ? RosterUntil : Math.Min(Until, RosterUntil);
        if (now < stoppedAt) return RosterUntil;
        return RosterUntil == stoppedAt ? 0 : now + (RosterUntil - stoppedAt);
    }

    internal EventScore WithPoints(int first, int second, long until, long now, bool animate = true) => this with
    {
        First = first,
        Second = second,
        FirstPoints = first,
        SecondPoints = second,
        FirstChange = !animate || first == FirstPoints ? FirstChange : new(first > FirstPoints, now),
        SecondChange = !animate || second == SecondPoints ? SecondChange : new(second > SecondPoints, now),
        Percentage = false,
        Until = until,
        RosterUntil = ResumeRosterTimer(now),
    };

    internal static EventScore? Read(byte action,ReadOnlySpan<byte> body,EventScore? previous,long now)
    {
        var reader=new EoSpanReader(body);
        int kind=reader.ReadNumber(1);
        var score=previous??new(0,0,false,[],0);
        if(action==5)return kind==1?new(0,0,false,[],0):previous;
        if(action==24)
        {
            reader.EnsureEnd();
            return previous is null || kind>1?previous:previous with {HighlightedTeams=previous.HighlightedTeams|(1<<kind)};
        }
        int ticks=reader.ReadNumber(2),first=reader.ReadNumber(2),second=reader.ReadNumber(2);
        long until=ticks>0?now+ticks*100L:0;
        if(action==25)return score with {First=Math.Min(first,100),Second=Math.Min(second,100),Percentage=true,Until=until,RosterUntil=score.ResumeRosterTimer(now)};
        if(action==40)return score.WithPoints(first,second,until,now);
        int mode=reader.ReadNumber(1);
        var entries=new List<EventScoreRow>();
        var remaining=body[reader.Position..];
        for(int i=0;i<100 && !remaining.IsEmpty;i++)
        {
            var split=remaining.IndexOf((byte)255);
            if(split==0 || remaining.Length<2)break;
            if(split<2)throw new InvalidDataException("Incomplete scoreboard name.");
            var name=WorldChat.Text(remaining[..split],32);
            remaining=remaining[(split+1)..];split=remaining.IndexOf((byte)255);
            var data=split<0?remaining:remaining[..split];
            if(data.Length<5)throw new InvalidDataException("Incomplete scoreboard row.");
            int team=EoWire.Number(data[..1]),points=EoWire.Number(data.Slice(1,2));
            if(team is 0 or 1)
            {
                int existing=entries.FindIndex(r=>r.Team==team && r.Name.Equals(name,StringComparison.OrdinalIgnoreCase));
                var row=new EventScoreRow(team,name,points);
                if(existing<0)entries.Add(row);else entries[existing]=row;
            }
            remaining=split<0?[]:remaining[(split+1)..];
        }
        if(mode==2){first=entries.Count(e=>e.Team==0);second=entries.Count-first;}
        else if(mode!=1){first=score.FirstPoints;second=score.SecondPoints;}
        // Identical roster refreshes can extend expiry without invalidating native rows.
        // The display filters by team, and the stable sort preserves ties within each team.
        var ranked = entries.OrderByDescending(row => row.Points).ToArray();
        var players = ranked.SequenceEqual(score.Players) ? score.Players : Array.AsReadOnly(ranked);
        return score.WithPoints(first,second,until,now,animate:mode==1) with {Players=players,RosterUntil=until};
    }
}
public sealed partial class RechargedWorldState
{
    private EventScore? scoreboard;
    private bool scoreboardExpiryReported;

    private void SetScoreboard(EventScore? score)
    {
        if (ReferenceEquals(scoreboard,score)) return;
        scoreboard=score;
        scoreboardExpiryReported=false;
    }

    private bool CheckScoreboardExpiry(long now)
    {
        if (scoreboardExpiryReported || scoreboard is not {} score || score.IsVisible(now)) return false;
        scoreboardExpiryReported=true;
        return true;
    }
    public EventScore? VisibleEventScore=>scoreboard is {} s && s.IsVisible(NowMilliseconds)?s:null;
    private bool ReceiveEventScore(byte action,ReadOnlySpan<byte> body)
    {
        try{SetScoreboard(EventScore.Read(action,body,scoreboard,NowMilliseconds));return true;}
        catch(InvalidDataException){return false;}
    }
}
