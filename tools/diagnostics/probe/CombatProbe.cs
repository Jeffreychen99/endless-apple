using Endless.Apple.Protocol;
using Endless.Apple.World;

/// <summary>Opt-in bounded live interaction check; never targets players, shops, or quest NPCs.</summary>
internal sealed class CombatProbe(WorldMap map,NpcCatalog catalog)
{
    private int? target;
    private int startingHp;
    private int attacks;
    private long nextCommand;
    public bool TargetFound => target != null;
    public bool DamageObserved {get;private set;}
    public bool DeathObserved {get;private set;}
    public void Update(RechargedWorldState world)
    {
        if(!world.Entered || world.Player is not {} player)return;
        if(startingHp==0)startingHp=player.Hp;
        if(target is null)
            target=world.Npcs.Where(n=>catalog.Name(n.DefinitionId) is "Goat" or "Pig" or "Sheep" or "Rat" or "Chicken")
                .Where(n=>Math.Abs(n.X-player.X)+Math.Abs(n.Y-player.Y)<=6)
                .OrderBy(n=>Math.Abs(n.X-player.X)+Math.Abs(n.Y-player.Y)).Select(n=>(int?)n.Id).FirstOrDefault();
        var npc=world.Npcs.FirstOrDefault(n=>n.Id==target);
        if(npc==null)return;
        DamageObserved |= npc.Hits.Any(h=>h.Damage>0 && h.AttackerId==player.Id);
        DeathObserved |= npc.DiedMilliseconds!=null && npc.Hits.LastOrDefault()?.AttackerId==player.Id;
        if(DeathObserved || player.Hp<startingHp*.8 || attacks>=3 || world.MovePending || Environment.TickCount64<nextCommand)return;
        var dx=npc.X-player.X;var dy=npc.Y-player.Y;
        if(Math.Abs(dx)+Math.Abs(dy)==1)
        {
            var direction=dx<0?1:dx>0?3:dy<0?2:0;
            // Occupancy makes RequestMove turn in place using the normal game path.
            if(player.Direction!=direction)world.RequestMove(direction);
            else if(world.RequestAttack()){attacks++;nextCommand=Environment.TickCount64+650;}
            return;
        }
        foreach(var (x,y) in new[]{(npc.X,npc.Y+1),(npc.X-1,npc.Y),(npc.X,npc.Y-1),(npc.X+1,npc.Y)}
            .OrderBy(p=>Math.Abs(p.Item1-player.X)+Math.Abs(p.Item2-player.Y)))
        {
            var step=WorldPathfinder.NextDirection(map.Width,map.Height,player.X,player.Y,x,y,
                (fx,fy,a,b)=>map.CanStep(fx,fy,a,b,world.Doors)&&!world.IsOccupied(a,b));
            if(step is not {} direction)continue;
            world.RequestMove(direction);nextCommand=Environment.TickCount64+150;break;
        }
    }
}
