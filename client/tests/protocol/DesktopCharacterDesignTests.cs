using Endless.Apple.Protocol;

internal static class DesktopCharacterDesignTests
{
    private sealed class Updates(Action<SessionCheckResult> handle):IProgress<SessionCheckResult>
    {public void Report(SessionCheckResult value)=>handle(value);}
    internal static async Task<int> RunAsync()
    {
        VerifyLimits();
        foreach(var reply in new[]{1,4,7,8,9})await VerifyNameRetry(reply);
        return 22;
    }
    private static async Task VerifyNameRetry(int nameRefusal)
    {
        using var stream=new SyntheticPeerStream();
        var requests=new CharacterCreationRequests();
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var selection=new TaskCompletionSource<int>();
        int writes=0,challenge=0,outcomes=0;
        byte[] entry=[.."Example"u8.ToArray(),255,255,255,..Enumerable.Repeat((byte)1,31)];
        entry[10]=2;
        var draft=new NewCharacterDraft("Example",1,2,7,4,true,false);
        void Send(byte[] bytes)=>stream.Receive(EoWire.Frame(RechargedSession.Transform(bytes,6,true)));
        stream.Written=frame=>
        {
            switch(++writes)
            {
                case 1:
                    challenge=EoWire.Number(frame.AsSpan(11,3));
                    stream.Receive(EoWire.Frame([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4]));break;
                case 2:
                    var sync=RechargedIdentifiers0459.Outgoing(244,3);Send([sync.Action,sync.Family,1]);break;
                case 4:
                    Send([3,2,2,254,4,254,8,254,13,2,254,2,254,2,254,255,1,255]);break;
                case 5: case 6: case 8:
                    var body=RechargedSession.Transform(frame.AsSpan(2),7+challenge%11,false);
                    if(body[0]!=1 || body[1]!=9 || !body.AsSpan(3).SequenceEqual(new byte[]{78,69,87,255}))
                        throw new Exception("Expected only the official read-only character creator request.");
                    Send([2,9,..EoWire.Number(writes==5?3:writes==6?12:13,2)]);
                    break;
                case 7: case 9:
                    var submit=RechargedSession.Transform(frame.AsSpan(2),7+challenge%11,false);
                    var expectedName=writes==7?"Example"u8.ToArray():"Newname"u8.ToArray();
                    byte[] expected=[..EoWire.Number(writes==7?12:13,2),..EoWire.Number(1,2),..EoWire.Number(7,2),
                        ..EoWire.Number(4,2),..EoWire.Number(2,2),2,1,255,..expectedName,255];
                    if(submit[0]!=13 || submit[1]!=9 || !submit.AsSpan(3).SequenceEqual(expected))
                        throw new Exception("Incorrect official character creation payload.");
                    if(writes==7)Send([2,9,..EoWire.Number(nameRefusal,2),..(nameRefusal==9?"x"u8.ToArray():Array.Empty<byte>())]);
                    else {"Newname"u8.CopyTo(entry);Send([2,9,6,254,2,255,..entry]);}
                    break;
            }
        };
        var updates=new Updates(update=>
        {
            if(update.Status=="login-accepted")
            {
                if(outcomes==0){if(update.CreationLimits!=new CharacterCreationLimits(3,7,12))throw new Exception("Wrong server appearance limits.");if(update.Characters?.Count!=0)throw new Exception("Expected empty roster.");requests.RequestOpen();}
                else if(update.Characters is [{Name:"Newname"}]){outcomes++;stop.Cancel();}
                else throw new Exception("Confirmed creation did not refresh the roster.");
            }
            if(update.Status=="character-creation-refused"){
                if(update.CanReviseCharacterName!=(writes==7))throw new Exception("Wrong name-revision availability.");
                if(writes==7 && nameRefusal==9 && !update.Message.Contains("‘x’"))throw new Exception("Missing server repetition detail.");
                outcomes++;requests.RequestOpen();
            }
            if(update.Status=="character-creation-offered"){outcomes++;if(writes==8)draft=draft with{Name="Newname"};if(!requests.Submit(draft) || requests.Submit(draft))throw new Exception("Duplicate submission accepted.");}
        });
        try
        {
            await RechargedLogin.TestStreamAsync(stream,ServerProfile.Official,"123456789","Example".ToCharArray(),
                "Example9".ToCharArray(),stop.Token,updates,characterSelection:selection.Task,creation:requests);
        }
        catch(OperationCanceledException) when(outcomes==5){}
        if(writes!=9 || outcomes!=5)throw new Exception("Creator must handle refusal and reopening in the same session.");

        for(int code=5;code<=6;code++)
        {
            var roster=RechargedCharacters.ParseUpdate([2,50,..EoWire.Number(code,2),2,255,..entry]);
            if(roster.Count!=1 || roster[0].Name!="Newname")throw new Exception("Replacement roster lost its character.");
        }
        if(RechargedCharacters.ParseUpdate([2,50,7,254,1,255]).Count!=0)throw new Exception("Empty roster not restored.");
        try{RechargedCharacters.ParseUpdate([2,50,6,254,2,255]);}
        catch(InvalidDataException){return;}
        throw new Exception("Partial reply replaced the roster.");
    }
    private static void VerifyLimits()
    {
        foreach(var (wireLength,expected) in new[]{(1,12),(13,13),(22,14)})
        {
            byte[] accepted=[3,2,2,254,..EoWire.Number(2,2),..EoWire.Number(4,2),..EoWire.Number(wireLength,1),
                2,254,2,254,2,254,255];
            var limits=RechargedLoginReply.Parse(accepted)?.CreationLimits;
            if(limits!=new CharacterCreationLimits(2,4,expected))throw new Exception("Incorrect official login bounds.");
            var valid=new NewCharacterDraft(new string('A',expected),1,1,4,1,false,false);
            if(!limits.Allows(valid) || limits.Allows(valid with{Skin=2}) || limits.Allows(valid with{HairStyle=5}) ||
                limits.Allows(valid with{Name=valid.Name+"A"}))throw new Exception("Creation bounds diverged from login.");
        }
    }

}
