using System.Text.Json;
using System.Security.Cryptography;
using Endless.Apple.Protocol;
using Endless.Apple.World;

if(args.Length==1 && args[0]=="--self-test")return LookupWireChecks.Run();

static void Emit(object value)=>Console.WriteLine(JsonSerializer.Serialize(value));
if(args.Length==0 || args.Contains("--help"))
{
    Console.WriteLine("Tools-only item bridge. --catalog ASSETS | --lookup ID --login-file PRIVATE. Prefer playthrough/automation/lookup/item_lookup.py.");return 0;
}
try
{
    if(args.Length==2 && args[0]=="--catalog")
    {
        var items=ItemCatalog.Load(args[1]);var npcs=NpcCatalog.Load(args[1]);
        Emit(new {status="catalog",items=Enumerable.Range(1,items.Count).Select(id=>new {id,name=items.Find(id)!.Name,baseStats=items.Find(id)!.BaseStatsText}),
            npcs=Enumerable.Range(1,npcs.Count).Select(id=>new {id,name=npcs.Name(id)})});return 0;
    }
    if(args.Length!=4 || args[0]!="--lookup" || !int.TryParse(args[1],out var itemId) || itemId is <1 or >64008 || args[2]!="--login-file")
        throw new ArgumentException("Expected --lookup ID --login-file PRIVATE.");
    var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"EndlessApple");
    Directory.CreateDirectory(folder);
    // Same OS-enforced lock as the playtest host. Never replace another owner.
    FileStream acquired;
    try{acquired=new FileStream(Path.Combine(folder,"playtest-session.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);}
    catch(IOException){Emit(new {status="lookup-unavailable",reason="session-busy"});return 1;}
    using var sessionLock=acquired;
    var identityPath=Path.Combine(folder,"installation-id");
    if(!File.Exists(identityPath))await File.WriteAllTextAsync(identityPath,RandomNumberGenerator.GetInt32(100000000,int.MaxValue).ToString());
    var identity=(await File.ReadAllTextAsync(identityPath)).Trim();
    char[] account=[],password=[];
    using var lifetime=new CancellationTokenSource(TimeSpan.FromSeconds(55));
    ConsoleCancelEventHandler stop=(_,e)=>{e.Cancel=true;lifetime.Cancel();};Console.CancelKeyPress+=stop;
    try
    {
        using(var reader=new StreamReader(args[3]))
        {account=(await reader.ReadLineAsync()??"").ToCharArray();password=(await reader.ReadLineAsync()??"").ToCharArray();}
        var result=await RechargedLogin.TestAsync(ServerProfile.Official,identity,account,password,lifetime.Token,
            selectSingleCharacter:true,worldSession:async(stream,session,welcome,token)=>
            {
                // No map download, movement, attack, chat, item use or quest action.
                using var budget=CancellationTokenSource.CreateLinkedTokenSource(token);budget.CancelAfter(TimeSpan.FromSeconds(15));token=budget.Token;
                await stream.WriteAsync(session.EnterWorld(welcome),token);
                var requested=false;
                while(true)
                {
                    var body=session.Decode(await EoWire.ReadFrameAsync(stream,token));
                    if(body.Length<2)throw new InvalidDataException("Truncated lookup-session frame.");
                    if(body[0]==21 && body[1]==1)await stream.WriteAsync(session.AnswerKeepalive(body),token);
                    else if(RechargedSession.IsSynchronizationRequest(body))await stream.WriteAsync(session.Synchronize(),token);
                    else if(body[0]==5 && body[1]==30)
                    {
                        if(requested)throw new InvalidDataException("Duplicate entry completion.");
                        session.CompleteWorldEntry(body);await stream.WriteAsync(session.ConfirmWorld(),token);
                        await stream.WriteAsync(session.LookupItem(itemId),token);requested=true;
                    }
                    else if(body[1]==99)
                        return new("verification-required","Complete verification in the game before looking up items.",true,null,null,0);
                    else if(requested && body[0]==3 && body[1]==113)
                    {
                        // Emit only the specific lookup reply. Never arbitrary session packets.
                        if(body.Length is <3 or >60000 || EoWire.Number(body.AsSpan(2,1))!=1)
                            throw new InvalidDataException("Unexpected item lookup reply.");
                        Emit(new {status="item-details",itemId,receivedUtc=DateTimeOffset.UtcNow,payload=Convert.ToBase64String(body.AsSpan(2))});
                        return new("lookup-received","Server item details received.",true,null,null,body.Length);
                    }
                }
            });
        if(result.Status=="lookup-received")return 0;
        Emit(new {status="lookup-unavailable",reason=result.Status});return 1;
    }
    finally{Array.Clear(account);Array.Clear(password);Console.CancelKeyPress-=stop;}
}
catch(OperationCanceledException){Emit(new {status="lookup-unavailable",reason="timeout-or-cancelled"});return 1;}
catch(IOException){Emit(new {status="lookup-unavailable",reason="io-error"});return 1;}
catch(System.Net.Sockets.SocketException){Emit(new {status="lookup-unavailable",reason="io-error"});return 1;}
catch(Exception e) when(e is ArgumentException or InvalidOperationException or UnauthorizedAccessException)
{Emit(new {status="lookup-unavailable",reason="invalid-configuration"});return 1;}
