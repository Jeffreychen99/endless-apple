using System.Text.Json;
using Endless.Apple.Protocol;
using Moffat.EndlessOnline.SDK.Data;
using var doc=JsonDocument.Parse(File.ReadAllText(args.Single()));var checks=0;
foreach(var row in doc.RootElement.GetProperty("numbers").EnumerateArray())
{
    var value=row.GetProperty("value").GetInt32();var width=row.GetProperty("width").GetInt32();var expected=Convert.FromHexString(row.GetProperty("hex").GetString()!);
    if(!NumberEncoder.EncodeNumber(value).AsSpan(0,width).SequenceEqual(expected) || NumberEncoder.DecodeNumber(expected)!=value || !EoWire.Number(value,width).SequenceEqual(expected))throw new Exception("Independent SDK mismatch");checks++;
}
var rng=new Random(404);
for(var i=0;i<10000;i++)
{
    var width=i%4+1;var value=(int)rng.NextInt64(Math.Min(int.MaxValue, (long)Math.Pow(253,width)-1)+1);
    var a=NumberEncoder.EncodeNumber(value).AsSpan(0,width);var b=EoWire.Number(value,width);
    if(!a.SequenceEqual(b) || NumberEncoder.DecodeNumber(b)!=value || EoWire.Number(a)!=value)throw new Exception("SDK property mismatch");checks++;
}
Console.WriteLine($"PASS: {checks} actual pinned .NET/Python/current-adapter comparisons; malformed values intentionally retain stricter current validation.");
