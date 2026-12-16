using Endless.Apple.Protocol;
using Endless.Apple.World;

/// <summary>One bounded attempt with an already-equipped axe; never buys or equips items.</summary>
internal sealed class HarvestProbe(ItemCatalog catalog)
{
    private int? target;
    private long next;
    public bool ToolAvailable {get;private set;}
    public bool AttackSent {get;private set;}
    public bool TargetFound => target!=null;
    public void Update(RechargedWorldState world,WorldMap map)
    {
        if(!world.Entered || world.TransitionPending || world.MovePending || world.Player is not {Hp:>0} actor || AttackSent || Environment.TickCount64<next)return;
        ToolAvailable=actor.Equipment.Count>3 && catalog.Find(actor.Equipment[3]) is {Type:10,Subtype:15};
        if(!ToolAvailable)return;
        var nodes=map.Resources.Where(r=>(r.Type is 5 or 6) && world.ResourceAmounts.GetValueOrDefault(r.Id)>0).OrderBy(r=>Math.Abs(r.X-actor.X)+Math.Abs(r.Y-actor.Y));
        foreach(var node in nodes)
        {
            if(target!=null && target!=node.Id)continue;
            var dx=node.X-actor.X;var dy=node.Y-actor.Y;
            if(Math.Abs(dx)+Math.Abs(dy)==1)
            {
                target=node.Id;var direction=dx<0?1:dx>0?3:dy<0?2:0;
                if(actor.Direction!=direction)world.RequestFace(direction);
                else AttackSent=world.RequestAttack();
                next=Environment.TickCount64+300;return;
            }
            foreach(var (x,y) in new[]{(node.X,node.Y+1),(node.X-1,node.Y),(node.X,node.Y-1),(node.X+1,node.Y)})
            {
                var step=WorldPathfinder.NextDirection(map.Width,map.Height,actor.X,actor.Y,x,y,
                    (fx,fy,a,b)=>map.CanStep(fx,fy,a,b,world.Doors)&&!world.IsOccupied(a,b)&&!map.Portals.Any(p=>p.X==a&&p.Y==b));
                if(step is not {} direction)continue;
                target=node.Id;world.RequestMove(direction);next=Environment.TickCount64+260;return;
            }
        }
    }
}
