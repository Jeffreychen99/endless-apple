using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class PlaytestLookupChecks
{
    internal static async Task<int> RunAsync()
    {
        var root=Path.Combine(Path.GetTempPath(),"eo-lookup-check-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        try
        {
            await using var service=new PlaytestItemLookup(root,root,new ItemCatalog(),new NpcCatalog());
            using var manifest=JsonDocument.Parse(File.ReadAllText(Path.Combine(root,".local/item-lookup-session.json")));
            var socketPath=manifest.RootElement.GetProperty("socket").GetString()!;var token=manifest.RootElement.GetProperty("token").GetString()!;
            async Task<string?> Query(string op,string auth)
            {
                using var socket=new Socket(AddressFamily.Unix,SocketType.Stream,ProtocolType.Unspecified);
                await socket.ConnectAsync(new UnixDomainSocketEndPoint(socketPath));using var stream=new NetworkStream(socket,false);
                await stream.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new {itemId=960,token=auth,op})+"\n"));
                using var reader=new StreamReader(stream);return await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(3));
            }
            var world=new RechargedWorldState(42);
            var request=Query("range",token);
            for(var i=0;i<400 && !request.IsCompleted;i++){service.Tick(world);await Task.Delay(5);}
            using var result=JsonDocument.Parse(await request??throw new Exception("Missing range reply."));
            if(result.RootElement.GetProperty("status").GetString()!="range" || world.ItemLookupPending)throw new Exception("Read-only range fixture failed.");
            if(await Query("range","incorrect") is not null)throw new Exception("Unauthenticated query accepted.");
            if(await Query("walk",token) is not null)throw new Exception("Unsupported game command accepted.");
            request=Query("item",token);
            for(var i=0;i<400 && !request.IsCompleted;i++){service.Tick(world);await Task.Delay(5);}
            using var notReady=JsonDocument.Parse(await request??throw new Exception("Missing rejection."));
            if(notReady.RootElement.GetProperty("status").GetString()!="lookup-unavailable")throw new Exception("Unavailable world was dispatched.");
            var discovery=Path.Combine(root,".local/item-lookup-session.json");
            const string replacement="{\"token\":\"replacement-owner\"}";
            File.WriteAllText(discovery,replacement);
            await service.DisposeAsync();
            await service.DisposeAsync();
            if(File.Exists(socketPath))throw new Exception("Lookup socket leaked after shutdown.");
            if(File.ReadAllText(discovery)!=replacement)throw new Exception("Shutdown removed another owner’s discovery file.");
            Console.WriteLine("Playtest lookup mailbox checks passed (range, authorization, allowlist, unready session, repeated shutdown, socket cleanup, replacement ownership; no login).");return 0;
        }
        finally{Directory.Delete(root,true);}
    }
}
