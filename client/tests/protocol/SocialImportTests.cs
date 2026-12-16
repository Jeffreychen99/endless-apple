using Endless.Apple.Protocol;
internal static class SocialImportTests
{
    internal static async Task<int> RunAsync()
    {
        int checks=0;void Check(bool v,string name){if(!v)throw new Exception(name);checks++;}
        var batch=SocialImportPreview.Read("friends.ini",new StringReader("#comment\nA\nVisitor\nVisitor\nEve\nAdrian\n"));
        Check(batch.Kind==SocialListKind.Friends && batch.Names is ["Visitor","Eve","Adrian"],"parse official names, comments and duplicates");
        Check(WorldChat.DesktopSubmission("#IMPSOC",WorldChatChannel.Global,null,null).Channel==WorldChatChannel.Local,"import command stays local");
        var world=new RechargedWorldState(42);using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        void Send(byte[] p)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(p,world.Entered?20:6,true)));
        void Seed(byte a,byte f,byte[] payload){var id=RechargedIdentifiers0459.Outgoing(a,f);Send([id.Action,id.Family,..payload]);}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);EoWire.Number(100,3).CopyTo(actor,18);EoWire.Number(100,3).CopyTo(actor,21);
        Seed(13,224,[.."Preview"u8.ToArray(),255,..actor,255]);Seed(5,30,[3,4,1,254,254,1,254,254,1,255]);
        int stage=0,adds=0,reports=0;
        peer.Written=frame=>
        {
            var p=RechargedSession.Transform(frame.AsSpan(2),9,false);
            if(p[1]==71)
            {
                reports++;Check(p[0]==42 && p.AsSpan(3).SequenceEqual((byte[])[.."Visitor"u8.ToArray(),255,.."fixture reason"u8.ToArray()]),"report name and reason use official field order");stop.Cancel();
                return;
            }
            if(p[1]!=48)return;
            switch(p[0])
            {
                case 28:Check(p.AsSpan(3).SequenceEqual(new byte[]{2}),"social window requests fresh list");Send([28,48,..EoWire.Number(4,2)]);Send([231,48,.."Visitor;"u8.ToArray()]);break;
                case 14:
                    adds++;Check(p[3]==1 && p.AsSpan(4).SequenceEqual(adds==1?"Eve"u8:"Adrian"u8),"one missing name per confirmed edit");
                    Send([231,48,..(adds==1?"Visitor;Eve;"u8.ToArray():"Visitor;Eve;Adrian;"u8.ToArray())]);break;
                case 35:throw new Exception("Closing the contacts window must never clear contacts.");
                default:throw new Exception("Unexpected social write");
            }
        };
        void Update(RechargedWorldState s)
        {
            if(stage==0 && s.Entered){stage++;Check(s.SetSocialPanel(true) && !s.SetSocialPanel(true),"single window open");}
            else if(stage==1 && s.SocialDirectory.Friends is not null){stage++;Check(s.RequestSocialImport(batch) &&
                !s.RequestSocialEdit(SocialListKind.Friends,"Another",true),"ordinary edit cannot interleave");}
            else if(stage==2 && !s.SocialImportPending){stage++;Check(adds==2 && s.SocialStatus=="Import complete. 2 new characters added." &&
                s.SocialDirectory.Capacity==4 && s.SocialDirectory.Friends is ["Visitor","Eve","Adrian"] && !s.RequestPlayerReport(new("Visitor","")) &&
                s.RequestPlayerReport(new("Visitor","fixture reason")) && s.SetSocialPanel(false),"confirmed merge leaves existing names in place");}
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Update,stop.Token,tick:Update);}
        catch(OperationCanceledException)when(stage==3){}
        Check(stage==3 && reports==1 && !world.SocialImportPending,"clean disconnect");return checks;
    }
}
