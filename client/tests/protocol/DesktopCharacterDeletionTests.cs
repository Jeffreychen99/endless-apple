using Endless.Apple.Protocol;

internal static class DesktopCharacterDeletionTests
{
    private sealed class Updates(Action<SessionCheckResult> handle):IProgress<SessionCheckResult>
    {public void Report(SessionCheckResult value)=>handle(value);}
    internal static async Task<int> RunAsync()
    {
        foreach(var outcome in new[]{"deleted","wrong-owner","stale-offer","canceled","lost-reply","retained"})
            await Exercise(outcome);
        return 20;
    }
    private static async Task Exercise(string scenario)
    {
        using var stream=new SyntheticPeerStream();
        var controls=new CharacterCreationRequests();
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        int writes=0,challenge=0;
        const int owner=42,ticket=527;
        byte[] entry=[.."Example"u8.ToArray(),255,255,255,..Enumerable.Repeat((byte)1,31)];
        EoWire.Number(owner,4).CopyTo(entry,10);
        void Send(byte[] packet)=>stream.Receive(EoWire.Frame(RechargedSession.Transform(packet,6,true)));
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
                    Send([3,2,2,254,2,254,2,254,13,2,254,2,254,2,254,255,2,255,..entry]);break;
                case 5:
                    var request=RechargedSession.Transform(frame.AsSpan(2),7+challenge%11,false);
                    if(request[0]!=15 || request[1]!=9 || !request.AsSpan(3).SequenceEqual(EoWire.Number(owner,4)))
                        throw new Exception("Unexpected deletion request.");
                    Send([16,9,..EoWire.Number(ticket,2),..EoWire.Number(scenario=="wrong-owner"?43:owner,4)]);
                    break;
                case 6:
                    var confirm=RechargedSession.Transform(frame.AsSpan(2),7+challenge%11,false);
                    byte[] expected=[..EoWire.Number(ticket,2),..EoWire.Number(owner,4)];
                    if(confirm[0]!=21 || confirm[1]!=9 || !confirm.AsSpan(3).SequenceEqual(expected))
                        throw new Exception("Incorrect deletion confirmation.");
                    if(scenario=="lost-reply")stream.EndInput();
                    else if(scenario=="retained")Send([2,9,7,254,2,255,..entry]);
                    else Send([2,9,7,254,1,255]);
                    break;
                default:if(writes>6)throw new Exception("Deletion was replayed.");break;
            }
        };
        bool finished=false;
        var updates=new Updates(update=>
        {
            if(update.Status=="login-accepted" && writes==4)
                controls.RequestDelete(owner);
            else if(update.Status=="character-deletion-offered")
            {
                var offer=update.Deletion??throw new Exception("Missing deletion offer.");
                if(offer.Character.Id!=owner || offer.Ticket!=ticket)throw new Exception("Offer mismatch.");
                if(scenario=="canceled")offer.Cancel();
                controls.ConfirmDelete(scenario=="stale-offer"?offer with{}:offer);
            }
            else if(update.Status=="character-deletion-refused" && scenario is "wrong-owner" or "stale-offer" or "canceled" ||
                update.Status=="login-accepted" && update.Characters is {Count:0} && scenario=="deleted")
            {finished=true;stop.Cancel();}
        });
        try
        {
            var result=await RechargedLogin.TestStreamAsync(stream,ServerProfile.Official,"123456789","Test".ToCharArray(),"Example9".ToCharArray(),
                stop.Token,updates,characterSelection:new TaskCompletionSource<int>().Task,creation:controls);
            if(scenario is "retained" or "lost-reply")finished=result.Status=="character-deletion-uncertain";
        }
        catch(OperationCanceledException) when(finished){}
        if(!finished || writes!=(scenario is "wrong-owner" or "stale-offer" or "canceled"?5:6))
            throw new Exception($"Unexpected deletion outcome ({scenario}, {writes} writes).");
    }
}
