using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private ServerInformationView serverInformation=null!;
#if MACCATALYST
    private Endless.Apple.World.EgfArchive? informationArt;
    private UIKit.UIImage? NoticeImage(int id)
    {
        if(id<=0)return null;
        try
        {
            informationArt??=new(Path.Combine(ClientBundle.WorldAssets,"gfx","gfx031.egf"));
            return informationArt.OptionalBitmap(id) is {} artwork?NativeWorldImage.CreateTransparent(artwork):null;
        }
        catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException){return null;}
    }
#endif
    private RechargedServerNotice? displayedInformation;
    private void SetupServerInformation()=>AddSubview(serverInformation=new(worldChoiceWood,worldChoiceButton));
    private bool displayingCutsceneWarning;
    private void HideInformationUnlessSceneWarning()
    {
        if(!sceneLocked || !displayingCutsceneWarning)serverInformation.Hide();
    }
    public void UpdateServerInformation(RechargedServerNotice? information,bool available,RechargedServerNotice? cutsceneWarning=null)
    {
        var warning=cutsceneWarning is not null;
        var notice=cutsceneWarning??information;
        if(!warning && (!available || sceneLocked))
        {displayingCutsceneWarning=false;displayedInformation=information;serverInformation.Hide();return;}
        if(notice is null)
        {
            if(displayingCutsceneWarning)serverInformation.Hide();
            displayingCutsceneWarning=false;displayedInformation=null;return;
        }
        if(ReferenceEquals(notice,displayedInformation))return;
        PrepareModal();CancelItemChoices();
        displayedInformation=notice;displayingCutsceneWarning=warning;
        // The optional short selects desktop presentation; it is not a timeout or reply token.
        serverInformation.Show(notice.Title,notice.Text
#if MACCATALYST
            ,image:NoticeImage(notice.PresentationId)
#endif
        );
        BringSubviewToFront(serverInformation);
    }
}
