using System.Text;
using System.Text.Json;
using Endless.Apple.Protocol;
using Endless.Apple.World;
internal static class LibraryCompatibilityTests
{
    public static int Run()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        using var stream=typeof(LibraryCompatibilityTests).Assembly.GetManifestResourceStream("ProtocolReferenceVectors")!;
        using var json=JsonDocument.Parse(stream);
        foreach(var row in json.RootElement.GetProperty("latin1").EnumerateArray())
        {
            var bytes=Convert.FromHexString(row.GetProperty("hex").GetString()!);var reader=new EoSpanReader(bytes);
            Check(Encoding.Latin1.GetBytes(reader.ReadLatin1(bytes.Length)).SequenceEqual(bytes),"Current dialect preserves every Latin1 byte; classic SDK Windows-1252 is deliberately not substituted");reader.EnsureEnd();
        }
        foreach(var row in json.RootElement.GetProperty("malformed").EnumerateArray())
        {try{EoWire.Number(Convert.FromHexString(row.GetProperty("hex").GetString()!));throw new Exception("Accepted noncanonical upstream value");}catch(InvalidDataException){checks++;}}
        // Synthetic current EDS encoding, explicitly distinct from classic EDF.
        byte[] Text(string value)
        {
            var raw=Encoding.Latin1.GetBytes(value);var encoded=raw.ToArray();
            for(var i=0;i<raw.Length-1;i++)encoded[i]=unchecked((byte)(raw[i]+raw[i+1]-((i+1)%3==0?1:0)));
            return [..EoWire.Number(raw.Length,1),..encoded];
        }
        foreach(var value in new[]{""," AB ","Café à Noël",new string(Enumerable.Range(128,125).Select(i=>(char)i).ToArray())})
        {
            byte[] data=[69,68,83,5,4,..EoWire.Number(1,2),..Text(value),..Text(value),..EoWire.Number(1,2),..Text(value)];
            var parsed=DialogCatalog.Parse(data);Check(parsed.Find(1)?.Title==value && parsed.Find(1)?.Text==value && parsed.Label(1)==value,"Current EDS preserves Latin1/whitespace");
            for(var end=0;end<data.Length;end++)
            {try{DialogCatalog.Parse(data.AsSpan(0,end));throw new Exception("Accepted truncated EDS");}catch(InvalidDataException){checks++;}}
        }
        var random=new Random(4518);
        for(var run=0;run<500;run++)
        {
            var buy=run%2==0;var amount=random.Next(1,100000);var gold=random.Next(1000000);var weight=random.Next(200);var cap=random.Next(200,500);
            byte[] item=[..EoWire.Number(2,2),1,1,1,1,1,1,1,1];
            byte[] packet=buy?[34,242,..item,..EoWire.Number(amount,4),..EoWire.Number(gold,4),..EoWire.Number(weight,2),..EoWire.Number(cap,2)]:
                [33,242,..item,..EoWire.Number(777,4),..EoWire.Number(amount,4),..EoWire.Number(999,4),..EoWire.Number(gold,4),..EoWire.Number(weight,2),..EoWire.Number(cap,2)];
            var trade=ShopTradeResult.Parse(packet);Check(trade.Buy==buy && trade.Amount==amount && trade.Gold==gold && trade.Weight==weight && trade.Capacity==cap,"Generated current layout preserves independent field values and reserved sell bytes");
            foreach(var bad in new[]{packet[..^1],packet.Concat(new byte[]{1}).ToArray(),packet.Select((b,i)=>i==2?(byte)0:b).ToArray()})
            {try{ShopTradeResult.Parse(bad);throw new Exception("Malformed generated packet accepted");}catch(InvalidDataException){checks++;}}
        }
        return checks;
    }
}
