using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private WorldConfirmationView worldConfirmation=null!;
    private UIKit.UIImage worldChoiceWood=null!,worldChoiceButton=null!;
    private DialogCatalog? dialogs;
    private WorldQuestExit? visibleQuestExit;
    public event Action<WorldQuestExit>? QuestExitConfirmed;
    public event Action? QuestExitDismissed;
    private void SetupWorldConfirmation(string root)
    {
        // Optional original text must not prevent world entry if an asset is missing.
        try
        {
#if MACCATALYST
            dialogs=DialogCatalog.Load(root,DesktopInputSettings.DialogLanguage);
#else
            dialogs=DialogCatalog.Load(root);
#endif
        }
        catch(IOException){}catch(InvalidDataException){}
        worldChoiceWood=new DesktopLoginArt(root).CleanPanel();worldChoiceButton=new DesktopHudArt(root).Button();images.Add(worldChoiceWood);images.Add(worldChoiceButton);worldConfirmation=new(worldChoiceWood,worldChoiceButton);AddSubview(worldConfirmation);
    }
    public void UpdateQuestExit(WorldQuestExit? choice)
    {
        if(sceneLocked)choice=null;
        if(ReferenceEquals(choice,visibleQuestExit))return;
        visibleQuestExit=choice;
        if(choice is null){worldConfirmation.Hide();return;}
        DismissChatKeyboard();DismissPlayerOptions();CancelItemChoices();
        var prompt=dialogs?.Find(202);
        worldConfirmation.Show(prompt?.Title??"Abort and exit",prompt?.Text??"Do you want to abort your current quest and exit the map?","Exit quest",
            ()=>{visibleQuestExit=null;QuestExitConfirmed?.Invoke(choice);},()=>{visibleQuestExit=null;QuestExitDismissed?.Invoke();});
        BringSubviewToFront(worldConfirmation);
    }
}
