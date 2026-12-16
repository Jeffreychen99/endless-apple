using System.Threading.Channels;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Endless.Apple.Protocol;
using Endless.Apple.World;

// A private read-only mailbox. Only Tick (the world owner) calls the game API;
// the IPC worker never reads or writes the game socket or controller stdin.
internal sealed class PlaytestItemLookup : IAsyncDisposable
{
    private sealed record Request(int ItemId,string Token,string Op="item");
    private sealed record Work(int ItemId,bool Range,TaskCompletionSource<object> Reply);
    private readonly PlaytestLookupEndpoint endpoint;
    private static readonly JsonSerializerOptions RequestOptions=new(){PropertyNameCaseInsensitive=true,UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow};
    private readonly CancellationTokenSource lifetime=new();
    private readonly Channel<Work> mailbox=Channel.CreateBounded<Work>(new BoundedChannelOptions(4){SingleReader=true});
    private readonly ItemCatalog items;
    private readonly NpcCatalog npcs;
    private readonly Task serving;
    private Work? active;
    private int disposed;
    public PlaytestItemLookup(string repository,string assets,ItemCatalog items,NpcCatalog npcs)
    {
        this.items=items;this.npcs=npcs;
        endpoint=new(repository,assets);
        serving=Serve();
    }
    public void Tick(RechargedWorldState world)
    {
        if(active is {} pending && !world.ItemLookupPending)
        {
            active=null;
            pending.Reply.TrySetResult(world.ItemLookupReply is {} reply && reply.ItemId==pending.ItemId
                ?new {status="item-details",itemId=reply.ItemId,receivedUtc=reply.ReceivedUtc,payload=Convert.ToBase64String(reply.Payload)}
                :new {status="lookup-unavailable",reason=world.ItemLookupStatus??"session-not-ready"});
        }
        while(active is null && mailbox.Reader.TryRead(out var next))
        {
            if(next.Reply.Task.IsCompleted)continue;
            if(next.Range)next.Reply.TrySetResult(new {status="range",map=world.CurrentMapId,receivedUtc=DateTimeOffset.UtcNow,text=WorldLookupText.Range(world,items,npcs)});
            else if(world.RequestItemLookup(next.ItemId))active=next;
            else next.Reply.TrySetResult(new {status="lookup-unavailable",reason=world.ItemLookupStatus??"session-not-ready-or-busy"});
        }
    }
    private async Task Serve()
    {
        try
        {
            while(!lifetime.IsCancellationRequested)
            {
                using var socket=await endpoint.Listener.AcceptAsync(lifetime.Token);
                using var stream=new NetworkStream(socket,false);
                using var budget=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                budget.CancelAfter(TimeSpan.FromSeconds(20));
                try
                {
                    using var reader=new StreamReader(stream,Encoding.UTF8,false,1024,true);
                    var text=new StringBuilder();var ch=new char[1];
                    while(await reader.ReadAsync(ch,budget.Token)>0 && ch[0]!='\n')
                    {if(text.Length>=512)throw new JsonException();text.Append(ch[0]);}
                    var request=JsonSerializer.Deserialize<Request>(text.ToString(),RequestOptions);
                    if(request is null || request.Op is not ("item" or "range") || request.Op=="item" && request.ItemId is (<1 or >64008) || request.Token!=endpoint.Token)throw new JsonException();
                    var completion=new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
                    using var registration=budget.Token.Register(()=>completion.TrySetCanceled(budget.Token));
                    if(!mailbox.Writer.TryWrite(new(request.ItemId,request.Op=="range",completion)))
                        completion.TrySetResult(new {status="lookup-unavailable",reason="mailbox-busy"});
                    var result=await completion.Task;
                    await stream.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(result)+"\n"),budget.Token);
                }
                catch(Exception e) when(e is IOException or SocketException or OperationCanceledException or JsonException){}
            }
        }
        catch(Exception e) when(lifetime.IsCancellationRequested && e is SocketException or OperationCanceledException or ObjectDisposedException){}
    }
    public async ValueTask DisposeAsync()
    {
        if(Interlocked.Exchange(ref disposed,1)!=0)return;
        lifetime.Cancel();mailbox.Writer.TryComplete();endpoint.Dispose();
        await serving;
        active?.Reply.TrySetCanceled();
        while(mailbox.Reader.TryRead(out var pending))pending.Reply.TrySetCanceled();
        lifetime.Dispose();
    }
}
