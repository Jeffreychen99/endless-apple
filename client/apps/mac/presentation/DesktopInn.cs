#if MACCATALYST
using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
using Endless.Apple.World;

namespace Endless.Apple.iOS;

internal sealed class DesktopInn(RechargedWorldState world,WorldInn offer,DialogCatalog? dialogs):DesktopServiceForm(dialogs)
{
    internal WorldInn Offer=>offer;
    private enum Page { Services, Registration, Resign, Rest }
    private Page page;
    private readonly UITextField[] answers=new UITextField[3];
    private UILabel? notice;
    private UIButton? submit;
    private bool pending;
    private int? shownPrice;
    private void Open(Page next){page=next;Draw();}
    private void Request(InnAction action,string[]? values=null)
    {
        if(!world.RequestInnService(offer,action,values)){if(notice is not null)notice.Text="This service is unavailable.";return;}
        pending=true;Refresh();
    }
    protected override void Draw()
    {
        Clear();
        submit=null;Label(Caption(385,"Registration service"),true);
        switch(page)
        {
            case Page.Services:
                Button(Caption(400,"Sleep"),()=>{Open(Page.Rest);Request(InnAction.RequestPrice);});
                var sign=Button(Caption(387,"Sign up"),()=>Open(Page.Registration));
                sign.Enabled=offer.Questions.All(q=>q.Length>0);
                Button(Caption(389,"Unsubscribe"),()=>Open(Page.Resign));
                break;
            case Page.Rest:
                if(world.InnPrice is {} cost)
                {
                    Label($"{Caption(402,"A good nightrest will cost you ")}{cost:N0} eons.");
                    submit=Button(Caption(400,"Sleep"),()=>Request(InnAction.Pay));
                }
                break;
            case Page.Resign:
                Label(Caption(394,"Give up citizenship in this town?"));
                submit=Button(Caption(389,"Unsubscribe"),()=>Request(InnAction.Resign));
                break;
            case Page.Registration:
                for(int i=0;i<answers.Length;i++)
                {
                    Label(offer.Questions[i]);
                    answers[i]=Input(offer.Questions[i],"Answer");
                }
                submit=Button(Caption(387,"Sign up"),()=>Request(InnAction.Register,answers.Select(a=>a.Text?.Trim()??"").ToArray()));
                break;
        }
        notice=Label(world.InnNotice??"");
        DismissButton(page==Page.Services?"Close":"Back",()=>
        {
            if(page!=Page.Services && !world.InnPending){Open(Page.Services);return;}
            world.CloseInn();DismissViewController(false,null);
        });
        PreferredContentSize=new CGSize(400,page==Page.Registration?405:260);
        shownPrice=world.InnPrice;View!.SetNeedsLayout();Refresh();
    }
#if DEBUG
    internal void PreviewRegistration()=>Open(Page.Registration);
#endif
    internal void Refresh()
    {
        if(!IsViewLoaded)return;
        if(shownPrice!=world.InnPrice && page==Page.Rest){Draw();return;}
        if(pending && !world.InnPending)
        {
            pending=false;
            if(page is Page.Registration or Page.Resign || page==Page.Rest && world.InnPrice is null)
            {Open(Page.Services);return;}
        }
        if(submit is not null)submit.Enabled=!world.InnPending && (page!=Page.Rest || world.CanPayInn);
        if(notice is not null)notice.Text=world.InnNotice??"";
    }
}
public sealed partial class GameHudView
{
    private DesktopInn? desktopInn;
    internal void UpdateInn(RechargedWorldState world)
    {
        var offer=sceneLocked || world.HumanVerificationRequired?null:world.Inn;
        if(desktopInn is {} active)
        {
            if(ReferenceEquals(active.Offer,offer)){active.Refresh();return;}
            desktopInn=null;active.DismissViewController(false,active.Dispose);
        }
        if(offer is null || Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        var panel=new DesktopInn(world,offer,dialogs){ModalPresentationStyle=UIModalPresentationStyle.FormSheet,ModalInPresentation=true,
            PreferredContentSize=new CGSize(400,260)};
        StopControls();desktopInn=panel;host.PresentViewController(panel,true,null);
    }
}
#endif
