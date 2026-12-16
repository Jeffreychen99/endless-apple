#if MACCATALYST
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private (DesktopMessage Panel,MapSign Sign,int Scene)? poster;
    internal void UpdateMapSign(RechargedWorldState world)
    {
        if(poster is not {} open)return;
        if(open.Panel.PresentingViewController is null && open.Panel.ViewIfLoaded?.Window is null)
        {poster=null;return;}
        if(world.SceneRevision!=open.Scene || world.TransitionPending || world.HumanVerificationRequired)
        {poster=null;open.Panel.Close();return;}
        open.Panel.SetAcceptEnabled(world.CanStartSignQuest(open.Sign.QuestId,open.Scene,open.Sign.X,open.Sign.Y));
    }

    internal void ShowMapSign(MapSign sign,RechargedWorldState world)
    {
        StopControls();
        if(sign.Picture>0 && documentArtwork.Find(sign.Picture) is {} page)
        {
            documentView.Show(sign.Title.Length==0?"Sign":sign.Title,NativeWorldImage.Create(page));
            BringSubviewToFront(documentView);return;
        }
        if(Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        int scene=world.SceneRevision;

        if(sign.QuestId>0)
        {
            if(world.QuestJournal is null)world.RequestJournal();
            if(world.QuestHistory is null)world.RequestQuestHistory();
        }
        var dialog=new DesktopMessage(desktopAssetRoot,sign.Title,sign.Message,sign.QuestId<=0?null:()=>
        {
            if(!world.RequestSignQuest(sign.QuestId,scene,sign.X,sign.Y))UpdateWorldMessage("The quest offer has changed.");
        }){ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen};
        if(sign.QuestId>0)
        {
            poster=(dialog,sign,scene);
            dialog.SetAcceptEnabled(world.CanStartSignQuest(sign.QuestId,scene,sign.X,sign.Y));
        }
        host.PresentViewController(dialog,false,null);
    }
}
#endif
