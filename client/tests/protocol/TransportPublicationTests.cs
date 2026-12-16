using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class TransportPublicationTests
{
    internal static int Run(string root)
    {
        var checks=0;void Check(bool value,string reason){if(!value)throw new Exception(reason);checks++;}
        var items=ItemCatalog.Load(root);
        foreach(var (mode,id) in new[]{(1,747),(2,748),(3,749)})
        {
            var ticket=items.TransportPayment(mode);
            Check(ticket?.ItemId==id && ticket.Name==items.Find(id)?.Name,"published mode selects the original ticket and caption");
        }
        var custom=new ItemCatalog();var header=new byte[13];"EIF"u8.CopyTo(header);header[10]=5;header[11]=58;
        byte[] Ticket(int target)
        {
            var record=Enumerable.Repeat((byte)1,78).ToArray();
            EoWire.Number(43,1).CopyTo(record,3);EoWire.Number(target,3).CopyTo(record,47);
            return [..header,2,(byte)'T',..record];
        }
        custom.Append(Ticket(7));
        Check(custom.TransportPayment(7)?.ItemId==1,"additional published service needs no hardcoded ID");
        custom.Append(Ticket(7));
        Check(custom.TransportPayment(7)?.ItemId==2,"last published ticket wins as in the official table");
        custom.Append(Ticket(1));
        Check(custom.TransportPayment(0)?.ItemId==3 && custom.TransportPayment(10)?.ItemId==3,"native out-of-range mode normalization");
        var before=GC.GetAllocatedBytesForCurrentThread();
        for(var i=0;i<10000;i++)custom.TransportPayment(7);
        Check(GC.GetAllocatedBytesForCurrentThread()==before,"ticket lookup allocates nothing");
        return checks;
    }
}
