#if MACCATALYST
using CoreGraphics;
using Endless.Apple.World;
using UIKit;

namespace Endless.Apple.iOS;

/// <summary>A framed Guild Master form. The caller owns permission and receipt checks.</summary>
internal sealed class DesktopGuildInput(DialogCatalog? labels,string heading,string prompt,string submitTitle,
    Func<string,string,(string Detail,bool Editable,bool CanSubmit)> review,Action<string,string> submit,Action closed,
    UIKeyboardType keyboard=UIKeyboardType.Default,string? numberPrompt=null):DesktopServiceForm(labels)
{
    internal UITextField Field {get;private set;}=null!;
    internal UITextField? Number {get;private set;}
    internal UILabel Detail {get;private set;}=null!;
    internal UIButton Submit {get;private set;}=null!;
    private bool closing;
    protected override CGSize? MaximumFormSize=>new CGSize(400,270);

    internal void Open(UIViewController host)
    {
        ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen;
        ModalInPresentation=true;
        host.PresentViewController(this,true,null);
    }

    protected override void Draw()
    {
        View!.BackgroundColor=UIColor.Black.ColorWithAlpha(.45f);
        Label(heading,true);
        Field=Input(prompt);Field.KeyboardType=keyboard;
        Field.EditingChanged+=(_,_)=>Refresh();
        if(numberPrompt is not null)
        {
            Number=Input(numberPrompt);Number.KeyboardType=UIKeyboardType.NumberPad;
            Number.EditingChanged+=(_,_)=>Refresh();
        }
        Detail=Label("");
        Submit=Button(submitTitle,()=>Close(true));
        DismissButton("Close",()=>Close(false));
        Refresh();
    }

    internal void Refresh(bool clear=false)
    {
        if(!IsViewLoaded || closing)return;
        if(clear)Field.Text="";
        var state=review(Field.Text??"",Number?.Text??"");
        if(Number is not null)Number.Enabled=state.Editable;
        Field.Enabled=state.Editable;Submit.Enabled=state.CanSubmit;Detail.Text=state.Detail;
        View!.SetNeedsLayout();
    }

    internal void Close(bool accept=false)
    {
        if(closing || accept && (!IsViewLoaded || !Submit.Enabled))return;
        closing=true;
        var value=Field?.Text??"";
        var number=Number?.Text??"";
        ViewIfLoaded?.EndEditing(true);
        if(PresentingViewController is not null)DismissViewController(false,null);
        closed();
        if(accept)submit(value,number);
    }
}
#endif
