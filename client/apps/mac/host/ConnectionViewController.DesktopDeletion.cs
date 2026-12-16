#if MACCATALYST
using Endless.Apple.Protocol;
using UIKit;
namespace Endless.Apple.iOS;

public sealed partial class ConnectionViewController
{
    private DesktopConfirmation? rosterDeletionDialog;
    private CharacterDeletionOffer? displayedDeletion;
    private void DismissRosterDeletion()
    {
        displayedDeletion?.Cancel();displayedDeletion=null;
        rosterDeletionDialog?.Close();rosterDeletionDialog=null;
    }
    private void ConfirmRosterDeletion(CharacterDeletionOffer offer,CharacterCreationRequests requests)
    {
        var name=offer.Character.Name;
        displayedDeletion=offer;
        rosterDeletionDialog=new(null,"Delete character",$"Permanently delete {name} from this account?",
            $"Delete {name}",()=>
            {
                if(requests.ConfirmDelete(offer)){detail.Text="Waiting for the server to confirm deletion.";return;}
                characterChoices.UserInteractionEnabled=true;detail.Text="Reopen deletion for this character.";
            },()=>{rosterDeletionDialog=null;displayedDeletion=null;},()=>
            {
                offer.Cancel();detail.Text="Deletion canceled.";characterChoices.UserInteractionEnabled=true;
            });
        rosterDeletionDialog.Open(this);
    }
}
#endif
