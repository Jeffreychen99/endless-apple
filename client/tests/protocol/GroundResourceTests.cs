using Endless.Apple.Protocol;
using Endless.Apple.World;
using Endless.Apple.Playtest;
using System.Text.Json;

internal static class GroundResourceTests
{
    private static byte[] N(int n,int w)=>EoWire.Number(n,w);
    public static async Task<int> RunAsync()=>Coverage()+await Scenario("success")+await Scenario("zero")+await Scenario("stale")+await Scenario("low-hp")+await Scenario("danger")+await Scenario("intruder")+await Scenario("many-blocked");
    private static int Coverage()
    {
        var checks=0;
        foreach(var (width,height) in new[]{(1,1),(10,10),(87,113)})
        {
            var points=PlaytestGroundSearch.Points(width,height).ToArray();
            if(points.Select(p=>p.Id).Distinct().Count()!=points.Length || points.Any(p=>p.X<0 || p.Y<0 || p.X>=width || p.Y>=height))throw new Exception("Search viewpoints must be unique and in bounds");
            checks++;
            for(var y=0;y<height;y++)for(var x=0;x<width;x++)
                if(points.Min(p=>Math.Abs(p.X-x)+Math.Abs(p.Y-y))>=13)throw new Exception("Search leaves an item outside viewing range");
            checks++;
            if(width==87 && points.Length>80)throw new Exception("Big Ocean sweep oversamples the item visibility range");
        }
        return checks;
    }
    private static async Task<int> Scenario(string mode)
    {
        var groundId=mode=="zero"?0:77;var succeeds=mode is "success" or "zero";
        int checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(mode+": "+why);checks++;}
        using var peer=new ChatTests.Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var w=new RechargedWorldState(42);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        void Send(byte[] b){var wire=RechargedIdentifiers.Outgoing(b[0],b[1]);b[0]=wire.Action;b[1]=wire.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(b,w.Entered?20:6,true)));}
        byte[] descriptor=[..N(865,2),..Enumerable.Repeat((byte)1,8)];
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);actor[2]=5;actor[3]=6;N(mode=="low-hp"?90:100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);
        Send([241,226,..N(10,2),..N(70,2),..descriptor,..N(2,4)]);
        Send([13,100,..N(groundId,2),..descriptor,..N(1,3),(byte)(mode=="many-blocked"?10:6),(byte)(mode=="many-blocked"?10:6),255]);
        if(mode=="many-blocked")for(var i=0;i<32;i++)Send([13,100,..N(1000+i,2),..descriptor,..N(1,3),2,2,255]);
        var catalog=new NpcCatalog();
        if(mode is "danger" or "intruder")
        {
            var header=Enumerable.Repeat((byte)1,13).ToArray();"ENF"u8.CopyTo(header);header[10]=5;header[11]=58;
            var record=Enumerable.Repeat((byte)1,85).ToArray();record[11]=3;
            catalog.Append([..header,2,(byte)'G',..record]);
            if(mode=="danger")Send([13,220,..N(88,2),..N(1,2),9,9,1,255]);
        }
        Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var outputs=new List<string>();var controller=new PlaytestController(new ItemCatalog(),catalog,outputs.Add,()=>{});
        var map=new WorldMap("Ground fixture",10,10,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        if(mode=="many-blocked")map=map with {TileTypes=Enumerable.Range(0,3).SelectMany(x=>Enumerable.Range(0,3).Select(y=>(x,y))).ToDictionary(p=>p,_=>8)};
        int phase=0,pickups=0,attacks=0;bool done=false;
        peer.Written=data=>{
            var b=RechargedSession.Transform(data.AsSpan(2),9,false);
            var pickup=RechargedIdentifiers.Outgoing(42,100);var attack=RechargedIdentifiers.Outgoing(35,102);
            if((b[0],b[1])==(attack.Action,attack.Family))attacks++;
            if((b[0],b[1])!=(pickup.Action,pickup.Family))return;
            pickups++;Send([42,100,..descriptor,..N(groundId,2),..N(1,3),..N(10,2),..N(70,2)]);
        };
        JsonElement? Result(int id){foreach(var line in outputs){using var d=JsonDocument.Parse(line);if(d.RootElement.TryGetProperty("id",out var n)&&n.GetInt32()==id)return d.RootElement.Clone();}return null;}
        void Tick(RechargedWorldState state)
        {
            if(!state.Entered)return;controller.Tick(state,map);
            if(phase==0){phase=1;controller.Enqueue(new(1,"observe",Section:"ground-resource-check",Target:865,ThreatRadius:8));}
            else if(phase==1&&Result(1) is {} observed)
            {
                var candidates=observed.GetProperty("changes").GetProperty("candidates");
                if(mode=="danger")
                {
                    Check(candidates.GetArrayLength()==0,"eight-tile exclusion rejects guarded shell before approach");
                    Check(pickups==0&&attacks==0,"guarded shell causes no mutations");done=true;stop.Cancel();return;
                }
                if(mode=="many-blocked")
                {
                    Check(candidates.GetArrayLength()==1&&candidates[0].GetProperty("Id").GetInt32()==77,"reachable item33 is retained after32nearer blocked items");
                    Check(pickups==0&&attacks==0,"complete candidate search is read-only");done=true;stop.Cancel();return;
                }
                var target=candidates[0];
                Check(target.GetProperty("ItemId").GetInt32()==865,"snapshot exposes actual item definition");
                Check(target.GetProperty("approachX").GetInt32()==4&&target.GetProperty("approachY").GetInt32()==5,"adjacent current tile avoids needless movement");
                if(mode=="intruder")Send([13,220,..N(88,2),..N(1,2),9,9,1,255]);
                phase=2;controller.Enqueue(new(2,"gather-ground",X:4,Y:5,Target:groundId,Index:865,MapId:state.CurrentMapId,Key:mode=="stale"?"stale":target.GetProperty("key").GetString(),ThreatRadius:8));
            }
            else if(phase==2&&Result(2) is {} result)
            {
                Check(result.GetProperty("status").GetString()==(succeeds?"confirmed":mode=="stale"?"rejected":"stopped"),"bounded safe outcome: "+result);
                Check(pickups==(succeeds?1:0)&&attacks==0,"one pickup or no mutation, never a tool attack");
                Check(state.Inventory!.Entries.Single().Amount==(succeeds?3:2),"only authoritative pickup updates bag");
                done=true;stop.Cancel();
            }
        }
        try{await w.RunAsync(peer,session,new RechargedWelcome(1,392,0,0,100){SessionId=42},Tick,stop.Token,tick:Tick);}
        catch(OperationCanceledException)when(done){}
        Check(done,"fixture completed");return checks;
    }
}
