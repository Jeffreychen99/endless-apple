using Endless.Apple.Protocol;
internal static class TransportEligibilityTests
{
    public static int Run()
    {
        var checks=0;void Check(bool value,string reason){if(!value)throw new Exception(reason);checks++;}
        foreach(var (mode,item,name) in new[]{(1,747,"Boat Ticket"),(2,748,"Air Ticket"),(3,749,"Train Ticket")})
        {
            var listing=new WorldTransport(6,mode,"A renamed service",[new("Destination",[1,2,3,4,5,6,7,2])]){Payment=new(item,name)};
            Check(listing.CanSelect(0,new(1,100,[new(item,2)])),"published payment permits an offered trip without matching title/map");
            Check(listing.CanSelect(0,new(1,100,[new(item,1),new(item,1)])),"official count aggregates matching ticket stacks");
            Check(!listing.CanSelect(0,new(1,100,[new(item,1)])),"ticket quantity is enforced");
            Check(!listing.CanSelect(-1,new(1,100,[new(item,2)])) && !listing.CanSelect(1,new(1,100,[new(item,2)])),"only offered indices are eligible");
            Check(!listing.CanSelect(0,new(1,100,[new(1,100000)])),"Eons are not substituted for a ticket");
            Check(!(listing with{Payment=null}).CanSelect(0,new(1,100,[new(item,2)])),"missing publication metadata cannot authorize paid travel");
            Check(!(listing with{Mode=5}).CanSelect(0,new(1,100,[new(item,2)])),"original mode5 refuses boarding");
        }
        var free=new WorldTransport(1,0,"Free transport",[new("Destination",[0,0,0,0,0,0,0,0])]);
        Check(free.CanSelect(0,null) && !(free with{Mode=5}).CanSelect(0,null),"free travel also respects closed-service mode");
        return checks;
    }
}
