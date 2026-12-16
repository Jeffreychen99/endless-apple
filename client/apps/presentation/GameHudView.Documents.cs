using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;
public sealed partial class GameHudView
{
    private ItemDocumentArtwork documentArtwork=null!;
    private ItemDocumentView documentView=null!;
    private WorldConfirmationView documentReview=null!;
    private int documentReadRevision;
    private void SetupDocuments(string root)
    {documentArtwork=new(root);AddSubview(documentView=new(worldChoiceWood,worldChoiceButton));AddSubview(documentReview=new(worldChoiceWood,worldChoiceButton,"document-review"));}
    private void ShowDocumentReview(ItemDescriptor item)
    {
        if(CanUseItem?.Invoke(item)!=true)return;
        try
        {
            if(documentArtwork.Find(itemCatalog.Find(item.ItemId)!.EffectTarget) is null){UpdateWorldMessage("This document's artwork is unavailable.");return;}
            DismissChatKeyboard();StopControls();TransferOpened?.Invoke();CancelItemChoices();
            var name=itemCatalog.Find(item.ItemId)!.Name;
            documentReview.Show("Read document",name,"Read",()=>UseRequested?.Invoke(item),()=>{});BringSubviewToFront(documentReview);
        }
        catch(Exception error)when(error is IOException or InvalidDataException){UpdateWorldMessage("This document's artwork is unavailable.");}
    }
    public void UpdateDocument(WorldDocumentRead? value,bool available)
    {
        if(value is null || value.Revision==documentReadRevision)return;
        documentReadRevision=value.Revision;if(!available || sceneLocked)return;
        try
        {
            if(documentArtwork.Find(value.Graphic) is not {} page){UpdateWorldMessage("This document's artwork is unavailable.");return;}
            DismissChatKeyboard();StopControls();TransferOpened?.Invoke();CancelItemChoices();
            documentView.Show(itemCatalog.Find(value.Item.ItemId)?.Name??"Document",NativeWorldImage.Create(page));BringSubviewToFront(documentView);
        }
        catch(Exception error)when(error is IOException or InvalidDataException){UpdateWorldMessage("This document's artwork is unavailable.");}
    }
}
