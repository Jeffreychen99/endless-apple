using Endless.Apple.Protocol;

internal static class RosterPasswordTests
{
    private sealed class Updates(Action<SessionCheckResult> receive):IProgress<SessionCheckResult>
    {public void Report(SessionCheckResult update)=>receive(update);}
    internal static async Task<int> RunAsync()
    {
        const string currentEmail="old@example.invalid",nextEmail="new@example.invalid";
        int checks=0;
        void Check(bool ok){if(!ok)throw new Exception("Incorrect roster password change.");checks++;}
        foreach(bool email in new[]{false,true})
        foreach(int response in email?new[]{9,10,-1,6}:new[]{5,6,-1,42})
        {
            using var peer=new SyntheticPeerStream();
            using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var requests=new CharacterCreationRequests();int writes=0,challenge=0;bool completed=false,refreshed=false;
            void Send(byte[] packet)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(packet,6,true)));
            peer.Written=frame=>
            {
                switch(++writes)
                {
                    case 1:challenge=EoWire.Number(frame.AsSpan(11,3));peer.Receive(EoWire.Frame([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4]));break;
                    case 2:var sync=RechargedIdentifiers0459.Outgoing(244,3);Send([sync.Action,sync.Family,1]);break;
                    case 4:Send([3,2,2,254,4,254,8,254,13,2,254,2,254,2,254,255,1,255]);break;
                    case 5:
                        var raw=RechargedSession.Transform(frame.AsSpan(2),7+challenge%11,false);
                        byte[] expected=[.."demo"u8.ToArray(),255,..RechargedCredentials.Encode("Old9",unchecked((byte)(challenge%250+2+4+135))),255,
                            ..RechargedCredentials.Encode("Newer8",unchecked((byte)(challenge%250+2+4+136))),255];
                        if(email)expected=[.."demo"u8.ToArray(),255,..RechargedCredentials.EncodeAscii(currentEmail,unchecked((byte)(challenge%250+2+4+137))),255,
                            ..System.Text.Encoding.ASCII.GetBytes(nextEmail),255];
                        Check(raw[0]==(email?12:17) && raw[1]==8 && raw.AsSpan(3).SequenceEqual(expected));
                        if(response==(email?10:6))Send([2,9,7,254,1,255]);
                        if(response<0)peer.EndInput();else Send([2,8,..EoWire.Number(response,2)]);
                        break;
                    default:Check(writes<5);break;
                }
            };
            var updates=new Updates(update=>
            {
                if(update.Status=="login-accepted")
                {
                    if(writes==5){refreshed=true;return;}
                    if(email)
                    {
                        Check(!requests.RequestEmailChange(new("demo",currentEmail,"missing-at")));
                        Check(!requests.RequestEmailChange(new("demo",currentEmail,currentEmail)));
                        Check(requests.RequestEmailChange(new("demo",currentEmail,nextEmail)));return;
                    }
                    Check(!requests.RequestPasswordChange(new("demo","Old9","Old9")));
                    Check(!requests.RequestPasswordChange(new("demo","Old9","newer8")));
                    Check(requests.RequestPasswordChange(new("demo","Old9","Newer8")));
                }
                else if(update.Status is "password-changed" or "password-refused" or "email-changed" or "email-refused")
                {Check(response==((email,update.Status) switch{(true,"email-changed")=>10,(true,"email-refused")=>9,(false,"password-changed")=>6,(false,"password-refused")=>5,_=>-100}));completed=true;stop.Cancel();}
            });
            try
            {
                var result=await RechargedLogin.TestStreamAsync(peer,ServerProfile.Official,"12345678","demo".ToCharArray(),"Old9".ToCharArray(),
                    stop.Token,updates,characterSelection:new TaskCompletionSource<int>().Task,creation:requests);
                Check(result.Status==(email?"email-change-uncertain":"password-change-uncertain") && (response==-1 || response==(email?6:42)));completed=true;
            }
            catch(OperationCanceledException) when(completed){}
            Check(completed && writes==5 && refreshed==(response==(email?10:6)));
        }
        return checks;
    }
}
