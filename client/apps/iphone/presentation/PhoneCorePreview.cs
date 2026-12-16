#if DEBUG
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;
namespace Endless.Apple.iOS;
public sealed partial class ConnectionViewController
{
    private async void ShowPhoneCorePreview()
    {
        try
        {
            var root=ClientBundle.WorldAssets;var world=new RechargedWorldState(1);var labels=DialogCatalog.Load(root);
            var art=new WorldArtwork(root);
            var actor=new WorldActor(1,"Preview",0,0,0,1,0,1,1,0,0,new int[9]);
            IReadOnlyList<ActiveStatus> effects=[new(true,5,1,long.MaxValue),new(false,1,3,Environment.TickCount64+60000)];
            var panels=new (string Name,PhoneServiceForm Panel)[]{
                ("loadouts",new PhoneLoadouts(world)),
                ("waypoints",new PhoneWaypoints(world,root)),
                ("schedule",new PhoneEventSchedule(root,[new("Ocean event",90,1,true,392,100),new("Arena",15,3,false,0,30)],()=>{})),
                ("effects",new PhoneEffects(()=>effects,_=>"Example effect")),
                ("inn",new PhoneInn(world,new WorldInn(7,1,21,["First registration question?","Second question?","Third question?"]),labels)),
                ("spawn",new PhoneSpawnRegistration(world,new WorldSpawnRegistration(new(1,10,10),"Aeven",false,100){NewlyDiscovered=true})),
                ("barber",new PhoneBarber(world,new BarberOffer(1,35,100,0),art,actor)),
                ("wedding",new PhoneWedding(world,new WeddingPrompt(WeddingStep.Priest,120,"Example"),labels)),
                ("wedding-options",new PhoneWeddingChecklist(root,labels,new WeddingPrompt(WeddingStep.Options,120,"Example"),_=>true,_=>throw new InvalidOperationException("Offline preview cannot spend."),()=>{})),
                ("marriage",new PhoneMarriageOffice(world,new MarriageOffice(7),labels)),
                ("confirmation",new PhoneConfirmation(labels,"Confirm purchase","Example service costs 100 Eons.","Buy",()=>throw new InvalidOperationException("Offline preview cannot spend."),()=>{}))
            };
            foreach(var (name,panel) in panels)
            {
                panel.ModalPresentationStyle=UIModalPresentationStyle.FormSheet;panel.ModalInPresentation=true;
                PresentViewController(panel,false,null);await Task.Delay(200);
                if(panel is PhoneWaypoints waypoints)waypoints.PreviewDirectory(new WaypointDirectory(1,[new(1,1,3,4,2),new(2,392,1,4,2)]));
                if(panel is PhoneInn inn)inn.PreviewRegistration();
                if(panel is PhoneMarriageOffice marriage)marriage.PreviewApproval();
                panel.VerifyServicePreview(name);
                panel.DismissViewController(false,null);await Task.Delay(100);panel.Dispose();
            }
            using var bosses=new PhoneBossBars(root){Frame=new CGRect(0,0,206,72)};
            bosses.Set([new(1,1,70,false),new(2,2,null,false),new(3,3,0,true)],ClientAssets.For(root).Store.Npcs);
            using var renderer=new UIGraphicsImageRenderer(bosses.Bounds.Size);
            using var image=renderer.CreateImage(c=>bosses.Layer.RenderInContext(c.CGContext));using var png=image.AsPNG();
            File.WriteAllBytes(Path.Combine(Path.GetTempPath(),"phone-service-bosses.png"),png!.ToArray());
            Console.WriteLine("PASS: phone core panels: 44-point actions, compact scrolling, pinned dismissal and offline boss/effect information. No server connection.");
        }
        catch(Exception error){Console.WriteLine("FAIL: phone core panels: "+error);}
    }
}
#endif
