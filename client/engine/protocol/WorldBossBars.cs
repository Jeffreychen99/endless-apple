namespace Endless.Apple.Protocol;

public sealed record BossBar(int Instance,int Definition,int? Percent,bool Defeated)
{
    public int FlashTicks {get;init;}
}

public sealed partial class RechargedWorldState
{
    private sealed class BossSlot(BossBar bar,long now)
    {
        internal BossBar Bar=bar;
        internal long Seen=now;
        internal int? ActorPercent;
        internal long FlashEnd;
    }
    private readonly BossSlot?[] bossSlots=new BossSlot[3];
    public IReadOnlyList<BossBar> BossBars {get;private set;}=[];
    public Func<int,int>? BossType {private get;set;}

    private void PublishBossBars()=>BossBars=bossSlots.OfType<BossSlot>().Select(slot=>slot.Bar).ToArray();
    private void ClearBossBars(){Array.Clear(bossSlots);BossBars=[];}
    private int BossIndex(int instance)
    {
        for(int i=0;i<bossSlots.Length;i++)
            if(bossSlots[i]?.Bar.Instance==instance)return i;
        return -1;
    }
    private BossSlot PlaceBoss(BossBar bar,long now)
    {
        int index=BossIndex(bar.Instance);
        if(index<0)index=Array.FindIndex(bossSlots,slot=>slot is null);
        if(index<0)index=bossSlots.Length-1;
        return bossSlots[index]=new(bar,now);
    }
    private bool ReceiveBossFlash(ReadOnlySpan<byte> body)
    {
        if(body.Length%2!=0)throw new InvalidDataException("Truncated boss flash notice.");
        for(var offset=0;offset<body.Length;offset+=2)EoWire.Number(body.Slice(offset,2));
        if(TransitionPending)return false;

        var changed=false;
        var end=ActorTickDeadline(NowMilliseconds,4*ActorTickMilliseconds);
        for(var offset=0;offset<body.Length;offset+=2)
        {
            var index=BossIndex(EoWire.Number(body.Slice(offset,2)));
            if(index<0 || bossSlots[index] is not {Bar.Defeated:false} slot)continue;
            slot.FlashEnd=end;
            slot.Bar=slot.Bar with {FlashTicks=4};
            changed=true;
        }
        if(changed)PublishBossBars();
        return changed;
    }
    private bool ReceiveBossBar(ReadOnlySpan<byte> body)
    {
        if(body.Length<9)return false;
        try
        {
            var input=new EoSpanReader(body);
            int instance=input.ReadNumber(2),definition=input.ReadNumber(2);
            input.ReadNumber(3);
            int hp=Math.Min(100,input.ReadNumber(1));bool down=input.ReadNumber(1)==1;
            if(definition<1)return false;
            var bar=new BossBar(instance,definition,down?0:hp,down);
            int index=BossIndex(instance);
            var slot=index<0?null:bossSlots[index];
            if(slot is null || slot.Bar.Definition!=definition)slot=PlaceBoss(bar,NowMilliseconds);
            if(down)slot.FlashEnd=0;
            slot.Bar=bar with {FlashTicks=down?0:slot.Bar.FlashTicks};slot.Seen=NowMilliseconds;
            if(npcs.TryGetValue(instance,out var actor) && actor.DefinitionId==definition)slot.ActorPercent=actor.HealthPercent;
            PublishBossBars();return true;
        }
        catch(InvalidDataException){return false;}
    }
    private bool RefreshBossBars()
    {
        long now=NowMilliseconds;bool updated=false;
        if(BossType is {} bossType)
        foreach(var npc in npcs.Values)
        {
            if(npc.UncreditedDeath || bossType(npc.DefinitionId)==0)continue;
            int index=BossIndex(npc.Id);
            var slot=index<0?null:bossSlots[index];
            if(slot is null || slot.Bar.Definition!=npc.DefinitionId)
            {
                if(npc.DiedMilliseconds is not null || (index<0 && Array.IndexOf(bossSlots,null)<0))continue;
                slot=PlaceBoss(new(npc.Id,npc.DefinitionId,npc.HealthPercent,false),now);updated=true;
            }
            if(slot.Bar.Defeated)continue;
            var bar=slot.Bar;
            if(npc.DiedMilliseconds is not null)bar=bar with {Defeated=true,Percent=0,FlashTicks=0};
            else if(npc.HealthPercent is {} value && slot.ActorPercent!=value)bar=bar with {Percent=Math.Clamp(value,0,100)};
            if(bar!=slot.Bar){updated=true;slot.Bar=bar;}
            slot.ActorPercent=npc.HealthPercent;slot.Seen=now;
        }
        for(int i=0;i<bossSlots.Length;i++)
        {
            if(bossSlots[i] is not {} slot)continue;
            if(now-slot.Seen>5000){bossSlots[i]=null;updated=true;continue;}
            if(slot.Bar.FlashTicks==0)continue;
            var remaining=(int)Math.Clamp((slot.FlashEnd-ActorTickDeadline(now,0))/ActorTickMilliseconds,0,4);
            if(remaining==slot.Bar.FlashTicks)continue;
            slot.Bar=slot.Bar with {FlashTicks=remaining};updated=true;
        }
        if(updated)PublishBossBars();
        return updated;
    }
}
