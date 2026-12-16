using Endless.Apple.Protocol;

internal static class InnTests
{
    internal static async Task<int> RunAsync()
    {
        int checks=0;void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
        static byte[] N(int n,int width)=>EoWire.Number(n,width);
        var questions=new[]{"First?","Second?","Third?"};byte[] offer=[..N(77,3),..N(1,1),..N(348,2),255,..System.Text.Encoding.Latin1.GetBytes(string.Join('ÿ',questions))];
        Check(WorldInn.Parse(offer).Questions.SequenceEqual(questions),"three town questions in server order");
        Check(!WorldInn.ValidAnswers(["ok","badÿdata","ok"]),"cannot inject answer delimiters");
        var clock=new ManualTimeProvider();var world=new RechargedWorldState(42,timeProvider:clock){IsInnkeeper=id=>id==16};
        using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        void Send(byte[] p)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(p,world.Entered?20:6,true)));
        void Seed(byte a,byte f,byte[] payload){var id=RechargedIdentifiers0459.Outgoing(a,f);Send([id.Action,id.Family,..payload]);}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(37,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);N(12,3).CopyTo(actor,24);N(60,3).CopyTo(actor,27);
        Seed(13,224,[.."Guest"u8.ToArray(),255,..actor,255]);
        Seed(241,226,[..N(0,2),..N(70,2),..WorldBank.Eons.ToArray(),..N(350,4)]);
        Seed(13,220,[..N(7,2),..N(16,2),5,5,1,255]);
        Seed(5,30,[3,4,1,254,254,1,254,254,1,255]);
        int stage=0,paid=0,registered=0;
        peer.Written=frame=>
        {
            var p=RechargedSession.Transform(frame.AsSpan(2),9,false);if(p[1]!=47)return;
            switch(p[0])
            {
                case 28:Check(p.AsSpan(3).SequenceEqual(N(7,2)),"request uses NPC instance");Send([28,47,..offer]);break;
                case 1:Check(p.AsSpan(3).SequenceEqual((byte[])[..N(348,2),..N(77,2)]),"ask price with server ticket");Send([1,47,..N(40,4)]);break;
                case 2:
                    Check(p.AsSpan(3).SequenceEqual((byte[])[..N(348,2),255,..N(77,2),255,66,255,67,255,68]),"answers keep separate fields");
                    Send([2,47,..N(++registered==1?2:0,1)]);break;
                case 21:Check(p.AsSpan(3).SequenceEqual(N(77,2)),"resign request");Send([21,47,..N(1,1)]);break;
                case 3:Check(p.AsSpan(3).SequenceEqual((byte[])[..N(348,2),..N(77,2)]),"purchase with confirmed price");paid++;clock.AdvanceTo(11000);break;
                default:throw new Exception($"Unexpected inn action {p[0]}");
            }
        };
        void Update(RechargedWorldState s)
        {
            if(stage==0 && s.Entered && s.Player is not null && s.Npcs.Count>0 && s.Inventory is not null)
            {stage=1;Check(s.RequestInn(7),"visit local innkeeper");}
            else if(stage==1 && s.Inn is {} inn)
            {
                Check(!s.RequestInnService(inn,InnAction.Pay),"cannot pay before seeing quote");
                stage=2;Check(s.RequestInnService(inn,InnAction.Register,["B","C","D"]),"submit registration");
            }
            else if(stage==2 && s.InnNotice?.Contains("unsuccessful")==true)
            {
                Check(s.InnNotice.StartsWith("2 answers were incorrect.") && s.TakeGameplaySounds().Length==0,
                    "citizenship refusal displays the server's incorrect count without a success cue");
                stage=3;Check(s.RequestInnService(s.Inn!,InnAction.Register,["B","C","D"]),"correct answers after failure");
            }
            else if(stage==3 && s.InnNotice=="Town citizenship granted.")
            {
                Check(s.TakeGameplaySounds().SequenceEqual(new[]{59}),"citizenship completion plays the original success cue");
                stage=4;Check(s.RequestInnService(s.Inn!,InnAction.Resign),"resign from the town");
            }
            else if(stage==4 && s.InnNotice?.Contains("no longer")==true)
            {stage=5;Check(s.RequestInnService(s.Inn!,InnAction.RequestPrice),"request lodging price");}
            else if(stage==5 && s.InnPrice==40)
            {
                Check(paid==0 && s.Inventory!.Entries.Single().Amount==350 &&
                    s.Player is {Hp:37,Tp:12},"a quote does not spend or heal");
                stage=6;Check(s.RequestInnService(s.Inn!,InnAction.Pay) && !s.RequestInnService(s.Inn!,InnAction.Pay),"single confirmed payment");
            }
            else if(stage==6 && s.InnNotice?.Contains("delayed")==true)
            {
                stage=7;
                Check(!s.RequestInn(7) && s.Player is {Hp:37,Tp:12} && s.TakeGameplaySounds().Length==0,
                    "an unconfirmed stay cannot heal, play the success cue or replay");
                Send([3,47,..N(310,4)]);Send([3,47,..N(1,4)]);
                Seed(243,232,N(27,2));
            }
            else if(stage==7 && s.InnNotice?.Contains("complete")==true)
            {
                stage=8;
                Check(s.Inventory!.Entries.Single().Amount==310 && paid==1 && s.Player is {Hp:100,Tp:60,HealthPercent:100},
                    "confirmed stay updates wallet and restores local vitals");
                Check(s.TakeGameplaySounds().SequenceEqual(new[]{23}),"confirmed stay plays the original cue once");
            }
            else if(stage==8 && s.Player?.Stamina==27)
            {stage=9;Check(s.Inventory!.Entries.Single().Amount==310 && s.TakeGameplaySounds().Length==0,"duplicate stay reply does not replay");stop.Cancel();}
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Update,stop.Token,tick:Update);}
        catch(OperationCanceledException)when(stage==9){}
        Check(stage==9,"inn visit completes");return checks;
    }
}
