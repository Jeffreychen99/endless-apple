#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed class DesktopGuildRankEditor(DialogCatalog? labels,GuildRanksDraft draft,
    Action<string[]> submit,Action cancel,Action closed):DesktopServiceForm(labels)
{
    private readonly UITextField[] fields=new UITextField[9];
    private UIButton save=null!;
    private bool closing;
    internal GuildRanksDraft Draft=>draft;
    protected override CGSize? MaximumFormSize=>new CGSize(430,480);
    internal void Open(UIViewController host)
    {
        ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen;ModalInPresentation=true;
        host.PresentViewController(this,true,null);
    }
    protected override void Draw()
    {
        View!.BackgroundColor=UIColor.Black.ColorWithAlpha(.45f);
        Label($"Guild ranks [{draft.Tag.Trim()}]",true);
        for(var i=0;i<fields.Length;i++)
        {
            var number=Label($"Rank {i+1}");var input=Input($"Rank {i+1}","");input.Text=draft.Titles[i];
            content.RemoveArrangedSubview(number);number.RemoveFromSuperview();
            content.RemoveArrangedSubview(input);input.RemoveFromSuperview();
            number.WidthAnchor.ConstraintEqualTo(70).Active=true;
            var row=new UIStackView{Axis=UILayoutConstraintAxis.Horizontal,Spacing=10,Alignment=UIStackViewAlignment.Center};
            row.AddArrangedSubview(number);row.AddArrangedSubview(input);content.AddArrangedSubview(row);
            input.AutocapitalizationType=UITextAutocapitalizationType.None;
            fields[i]=input;input.EditingChanged+=(_,_)=>UpdateSave();
        }
        save=Button("Save",Save);DismissButton("Cancel",()=>Close(true));UpdateSave();
    }
    private string[] Titles()=>fields.Select(f=>f.Text??"").ToArray();
    private void UpdateSave()
    {
        var values=Titles();save.Enabled=!closing && values.All(RechargedWorldState.ValidRankTitle) && !draft.Titles.SequenceEqual(values);
    }
    private void Save()
    {
        if(closing || !save.Enabled)return;
        var values=Titles();Close();submit(values);
    }
    internal void Close(bool userCanceled=false)
    {
        if(closing)return;closing=true;ViewIfLoaded?.EndEditing(true);
        if(PresentingViewController is not null)DismissViewController(false,null);
        closed();if(userCanceled)cancel();
    }
#if DEBUG
    internal void VerifyPreview()
    {
        if(save.Enabled)throw new InvalidOperationException("Unchanged ranks can be saved.");
        var initial=fields[2].Text;fields[2].Text="Lookout";UpdateSave();
        if(!save.Enabled)throw new InvalidOperationException("A changed rank cannot be saved.");
        fields[2].Text=new string('x',17);UpdateSave();
        if(save.Enabled)throw new InvalidOperationException("An oversized rank can be saved.");
        fields[2].Text=initial;UpdateSave();VerifyServicePreview("guild-ranks");
    }
#endif
}
#endif
