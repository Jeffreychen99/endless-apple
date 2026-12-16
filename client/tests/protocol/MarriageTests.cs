using Endless.Apple.Protocol;
internal static class MarriageTests
{
    internal static async Task<int> RunAsync()
    {
        int checks=0;void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
        static byte[] N(int n,int width)=>EoWire.Number(n,width);
        Check(WeddingOptions.Default==1 && WeddingOptions.Price(1)==0 && WeddingOptions.Price(127)==24000,"official default and seven-option prices");
        for(int i=0;i<7;i++)Check(WeddingOptions.Price(1<<i)==new[]{0,2000,1000,1000,3000,5000,12000}[i],"ordered wire option price");
        var world=new RechargedWorldState(42){IsMarriageLawyer=id=>id==16,IsWeddingPriest=id=>id==17};
        using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(7));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        void Send(byte[] p)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(p,world.Entered?20:6,true)));
        void Seed(byte a,byte f,byte[] payload){var id=RechargedIdentifiers0459.Outgoing(a,f);Send([id.Action,id.Family,..payload]);}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Seed(13,224,[.."Guest"u8.ToArray(),255,..actor,255]);
        Seed(241,226,[..N(0,2),..N(70,2),..WorldBank.Eons.ToArray(),..N(20000,4)]);
        Seed(13,220,[..N(7,2),..N(16,2),5,5,1,255,..N(8,2),..N(17,2),5,6,1,255]);
        Seed(5,30,[3,4,1,254,254,1,254,254,1,255]);
        int stage=0,approvals=0,divorces=0,plans=0,accepts=0,vows=0;
        peer.Written=frame=>
        {
            var p=RechargedSession.Transform(frame.AsSpan(2),9,false);var body=p.AsSpan(3);
            if(p[1]==64)
            {
                if(p[0]==28){Check(body.SequenceEqual(N(7,2)),"lawyer NPC instance");Send([28,64,..N(91,3)]);return;}
                Check(p[0]==1 && body.Slice(1,4).SequenceEqual(N(91,4)) && body[5]==255 && body[6..].SequenceEqual("Raven"u8),"registry ticket and partner text");
                if(EoWire.Number(body[..1])==1){approvals++;Send([2,64,..N(3,2),..N(19500,3)]);}
                else{divorces++;Send([2,64,..N(5,2)]);}
                return;
            }
            if(p[1]!=15)return;
            switch(p[0])
            {
                case 28:Check(body.SequenceEqual(N(8,2)),"priest instance");Send([28,15,..N(612,4)]);break;
                case 5:Check(body.SequenceEqual((byte[])[..N(612,4),255,.."Raven"u8.ToArray()]),"ask priest about named partner");
                    Send([5,15,.."Raven"u8.ToArray()]);break;
                case 1:plans++;Check(body.SequenceEqual((byte[])[..N(612,4),2,1,2,1,1,1,2,255,.."Raven"u8.ToArray()]),"ceremony options and Big Giveaway uses the seventh wire flag");
                    Send([4,15,..N(19300,4),..N(200,3)]);break;
                case 3:accepts++;Check(body.SequenceEqual(N(82,2)),"invitation reply uses current short");Send([2,15,..N(6,2)]);break;
                case 27:vows++;Check(body.SequenceEqual(N(82,4)),"final vow reply uses four bytes");Send([7,15,..N(19500,4),..N(200,3)]);break;
                default:throw new Exception($"Unexpected ceremony action {p[0]}");
            }
        };
        void Update(RechargedWorldState s)
        {
            if(stage==0 && s.Entered && s.Player is not null && s.Npcs.Count>=2 && s.Inventory is not null)
            {stage=1;Check(s.RequestLawyer(7),"open registration");}
            else if(stage==1 && s.Lawyer is {} office)
            {
                Check(!s.RequestMarriageRegistration(office,MarriageService.Approval,"abc"),"official minimum name length");
                stage=2;Check(s.RequestMarriageRegistration(office,MarriageService.Approval,"Raven") &&
                    !s.RequestMarriageRegistration(office,MarriageService.Approval,"Raven"),"approval is explicit and single-use while pending");
            }
            else if(stage==2 && s.MarriageDialogId==121)
            {Check(s.Inventory!.Entries.Single().Amount==19500,"confirmed registration wallet");stage=3;Check(s.RequestMarriageRegistration(s.Lawyer!,MarriageService.Divorce,"Raven"),"submit divorce");}
            else if(stage==3 && s.MarriageDialogId==122)
            {
                Check(s.Inventory!.Entries.Single().Amount==19500,"refused divorce does not change wallet");s.CloseLawyer();
                stage=4;Check(s.RequestPriest(8),"open priest");
            }
            else if(stage==4 && s.Wedding is {Step:WeddingStep.Priest} priest)
            {stage=5;Check(s.SubmitWedding(priest,"Raven"),"send ceremony proposal");}
            else if(stage==5 && s.Wedding is {Step:WeddingStep.Options} settings)
            {Check(plans==0 && !s.SubmitWedding(settings,choices:128) && !s.SubmitWedding(settings,choices:127),"options require an explicit valid choice");
                stage=6;Check(s.SubmitWedding(settings,choices:69),"buy chosen ceremony options");}
            else if(stage==6 && s.WeddingNotice?.Contains("costs paid")==true)
            {stage=7;Check(s.Inventory!.Entries.Single().Amount==19300,"ceremony wallet receipt");Send([1,15,..N(81,2),.."Raven"u8.ToArray()]);}
            else if(stage==7 && s.Wedding is {Step:WeddingStep.Invitation} first)
            {stage=8;s.CloseWedding();Check(!s.SubmitWedding(first) && accepts==0,"dismissed unsolicited invitation cannot be accepted");Send([1,15,..N(82,2),.."Raven"u8.ToArray()]);}
            else if(stage==8 && s.Wedding is {Step:WeddingStep.Invitation} second)
            {stage=9;Check(s.SubmitWedding(second) && !s.SubmitWedding(second),"invitation waits for human choice");}
            else if(stage==9 && s.Wedding is {Step:WeddingStep.Vows} final)
            {stage=10;Check(vows==0 && s.SubmitWedding(final),"vows require separate consent");}
            else if(stage==10 && s.WeddingNotice?.Contains("refunded")==true)
            {stage=11;Check(s.Inventory!.Entries.Single().Amount==19500 && (approvals,divorces,plans,accepts,vows)==(1,1,1,1,1),"authoritative refund and no replay");stop.Cancel();}
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Update,stop.Token,tick:Update);}
        catch(OperationCanceledException)when(stage==11){}
        Check(stage==11 && world.Wedding is null && world.Lawyer is null,"session cleanup");return checks;
    }
}
