using Endless.Apple.Protocol;
internal static class NpcDeskTests
{
    internal static async Task<int> RunAsync()
    {
        int checks=0;void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
        static byte[] N(int n,int width)=>EoWire.Number(n,width);
        var world=new RechargedWorldState(42){NpcDeskType=id=>id switch{16=>NpcDeskKind.ShadowMaster,17=>NpcDeskKind.Charger,_=>null}};
        using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(7));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        void Send(byte[] p)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(p,world.Entered?20:6,true)));
        void Seed(byte a,byte f,byte[] payload){var id=RechargedIdentifiers0459.Outgoing(a,f);Send([id.Action,id.Family,..payload]);}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Seed(13,224,[.."Guest"u8.ToArray(),255,..actor,255]);
        Seed(241,226,[..N(0,2),..N(70,2),..WorldBank.Eons.ToArray(),..N(20000,4)]);
        Seed(13,220,[..N(7,2),..N(16,2),5,5,1,255,..N(8,2),..N(17,2),5,6,1,255]);
        Seed(5,30,[3,4,1,254,254,1,254,254,1,255]);

        int stage=0,submitted=0,withdrawn=0;
        peer.Written=frame=>
        {
            var p=RechargedSession.Transform(frame.AsSpan(2),9,false);var body=p.AsSpan(3);
            if(p[1]==58)
            {
                Check(p[0]==28 && body.SequenceEqual(N(8,2)),"charger open");Send([28,58,255]);return;
            }
            if(p[1]!=30)return;
            switch(p[0])
            {
                case 28:Check(body.SequenceEqual((byte[])[..N(7,2),1]),"guide NPC and default page");
                    Send([28,30,..Enumerable.Repeat((byte)1,13)]);break;
                case 14:submitted++;Check(body.SequenceEqual(N(1,1)),"application write");
                    if(submitted==1)Send([23,30,2,..N(32,2)]);else Send([14,30,..N(725,3)]);break;
                case 35:withdrawn++;Check(body.SequenceEqual(N(0,1)),"withdrawal write");Send([35,30,..N(724,3)]);break;
                default:throw new Exception("Unexpected guide operation");
            }
        };
        void Update(RechargedWorldState s)
        {
            if(stage==0 && s.Entered && s.Player is not null && s.Npcs.Count>=2)
            {stage=1;Check(s.RequestNpcDesk(7),"open Shadow Master");}
            else if(stage==1 && s.OpenDesk is {} first)
            {
                stage=2;Check(!s.ChangeGuideApplication(first,false) && s.ChangeGuideApplication(first,true) &&
                    !s.ChangeGuideApplication(first,true),"confirm once, no cancellation before application");
            }
            else if(stage==2 && s.DeskDialog==256)
            {stage=3;Check(s.GuideRequirement==32 && !s.GuideApplied && s.ChangeGuideApplication(s.OpenDesk!,true),"level refusal and explicit retry");}
            else if(stage==3 && s.DeskDialog==252)
            {stage=4;Check(s.GuideApplied && !s.ChangeGuideApplication(s.OpenDesk!,true) && s.DeskDialog==251 &&
                s.ChangeGuideApplication(s.OpenDesk!,false),"duplicate application stays local");}
            else if(stage==4 && s.DeskDialog==254)
            {stage=5;Check(!s.GuideApplied && submitted==2 && withdrawn==1,"confirmed withdrawal");s.CloseNpcDesk();Check(s.RequestNpcDesk(8),"open charger");}
            else if(stage==5 && s.OpenDesk is {Kind:NpcDeskKind.Charger} charger)
            {stage=6;Check(!s.ChangeGuideApplication(charger,true),"charger cannot mutate guide application");stop.Cancel();}
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Update,stop.Token,tick:Update);}
        catch(OperationCanceledException)when(stage==6){}
        Check(stage==6 && world.OpenDesk is null && !world.GuideApplied,"disconnect clears services");return checks;
    }
}
