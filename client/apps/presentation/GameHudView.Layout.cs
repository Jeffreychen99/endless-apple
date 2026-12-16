using CoreGraphics;
using Foundation;
using UIKit;
using Endless.Apple.World;
using Endless.Apple.Protocol;

namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    public override void LayoutSubviews()
    {
#if DEBUG
        HudLayoutPasses++;
#endif
        base.LayoutSubviews();auctionView.Frame=auctionReview.Frame=Bounds;auctionView.KeyboardTop=chatKeyboardTop;auctionView.SetNeedsLayout();moreMenu.Frame=Bounds;serverInformation.Frame=Bounds;lookupView.KeyboardTop=chatKeyboardTop;lookupView.SetNeedsLayout();questClasses.Frame=bankView.Frame=Bounds;playerOptions.Frame=tradeView.Frame=quantityView.Frame=lockerView.Frame=chestView.Frame=boardView.Frame=worldConfirmation.Frame=skillTrainerView.Frame=classResetView.Frame=frontItemReview.Frame=tileSkillReview.Frame=playerSkillTargets.Frame=npcSkillTargets.Frame=textItemView.Frame=partyInvitationView.Frame=partyControlReview.Frame=luckyCharmView.Frame=documentView.Frame=documentReview.Frame=lookupView.Frame=Bounds;luckyCharmView.KeyboardTop=chatKeyboardTop;luckyCharmView.SetNeedsLayout();boardView.KeyboardTop=chatKeyboardTop;boardView.SetNeedsLayout();textItemView.KeyboardTop=chatKeyboardTop;textItemView.SetNeedsLayout();var safe=SafeAreaInsets;var w=Bounds.Width;var top=safe.Top+14;var bottom=Bounds.Height-safe.Bottom;
#if MACCATALYST
        top=safe.Top;
        const int statusHeight=24;
        var edge=screenWood.EdgeWidth;
        var desktop=LayoutDesktopBoard(top,bottom,w);
        var controlY=desktop.WorldBottom;
        var hudBottom=desktop.PanelBottom;
        var tabY=desktop.WorldBottom;
        var height=desktop.PanelBottom-desktop.WorldBottom;
        var drawerBottom=desktop.PanelBottom;
        var screenWidth=w;
        w=desktop.PanelWidth;
#else
        const int statusHeight=52;
        // Square gameplay surround: natural-scale timber ends above the status band.
        screenWood.TopTimberHeight=top-8;
        screenWood.RoundedTop=false;
        var statusInset=screenWood.EdgeWidth+6;
        bars.Frame=new CGRect(statusInset,top-3,w-2*statusInset,52);headerWood.Frame=new CGRect(0,0,w,top+52);
        bars.SetNeedsLayout();
        statusDivider.Frame=new CGRect(screenWood.EdgeWidth,top+49,w-2*screenWood.EdgeWidth,8);
        experienceDetails.Frame=new CGRect(Math.Max(8,w-294),top+54,Math.Min(w-16,280),56);
        // Reuse home-indicator padding; the normal footer lift is 38 points.
        // Home-button phones need more lift to retain 44-point action targets.
        var footerLift=Math.Max(38,68-(double)safe.Bottom);
        var hudBottom=bottom-(sceneLocked?0:footerLift);
        var tabY=hudBottom-60;var controlY=tabY-132;
        UpdateChatPresentation();
        var edge=screenWood.EdgeWidth;var column=(w-2*edge)/5;
        tabs.Frame=new CGRect(edge,tabY,w-2*edge,60);tabs.Layer.BorderWidth=0;controls.Frame=new CGRect(0,controlY,w,132);
        screenWood.Frame=Bounds;controlWood.Frame=controls.Bounds;
        footerWood.Frame=new CGRect(0,hudBottom,w,Bounds.Height-hudBottom);
        // Keep the footer height fixed while raising the HUD six points, so its
        // lower edge clears the rounded display corners and home indicator.
        // Leave wood around every rounded corner; the dark upper/left cut
        // places the stone below the enclosing HUD rather than over its rails.
        var footerHeight=Math.Max(44,(double)safe.Bottom+footerLift-20);
        decorativeFooter.Frame=new CGRect(edge+3,hudBottom+2,column*3-6,footerHeight);
        footerActions.Frame=new CGRect(edge+column*3,hudBottom+2,column*2,footerHeight);
        void PlaceIcon(UIView button)
        {
            if(button.ViewWithTag(501) is not UIImageView {Image:{} image} glyph)return;
            var size=DesktopHudArt.NavigationSize(image,inventoryGlyph);
            glyph.Frame=new CGRect((button.Bounds.Width-size.Width)/2,(button.Bounds.Height-size.Height)/2,size.Width,size.Height);
        }
        for(var i=0;i<footerActions.Subviews.Length;i++)
        {
            var button=footerActions.Subviews[i];button.Frame=new CGRect(i*column+3,0,column-6,footerActions.Bounds.Height);PlaceIcon(button);
        }
        for(int i=0;i<tabs.Subviews.Length;i++)
        {
            tabs.Subviews[i].Frame=new CGRect(i*column+3,4,column-6,52);PlaceIcon(tabs.Subviews[i]);
        }
        if(statPointBorder.Superview is {} statsButton)statPointBorder.Frame=statsButton.Bounds;
        // Keep the existing 132-point band and camera. Frequent controls sit
        // inward, with two stacked secondary actions at each outside edge.
        const double margin=12,gap=8,padWidth=108,minAttackWidth=64;
        var sideWidth=Math.Clamp(((double)w-2*margin-3*gap-padWidth-minAttackWidth)/2,44,64);
        var padX=margin+sideWidth+gap;var attackX=padX+padWidth+gap;
        var rightX=(double)w-margin-sideWidth;var attackWidth=rightX-gap-attackX;
        paperdoll.Frame=new CGRect(margin,12,sideWidth,50);
        // Retain the original 16px glyph canvas: avoid overmagnifying its few source pixels.
        const double paperdollIconSize=28;
        paperdoll.ViewWithTag(501)!.Frame=new CGRect((sideWidth-paperdollIconSize)/2,(50-paperdollIconSize)/2,paperdollIconSize,paperdollIconSize);
        sit.Frame=new CGRect(margin,70,sideWidth,50);
        postureGlyph.Frame=new CGRect((sideWidth-29)/2,9,29,32);
        joystick.Frame=new CGRect(padX,12,padWidth,108);
        controls.ViewWithTag(10)!.Frame=new CGRect(attackX,12,attackWidth,108);
        sword.Frame=new CGRect((attackWidth-44)/2,32,44,44);
        for(var slot=0;slot<quickCasts.Length;slot++)quickCasts[slot].Frame=new CGRect(rightX,12+slot*58,sideWidth,50);
        var height=(nfloat)Math.Min(260,Math.Max(180,(double)(controlY-top-52)*0.55));
        if(selected=="Players")
        {
            panelTitle.Hidden=true;
            players.Frame=new CGRect(0,0,drawer.Bounds.Width,height);
            drawer.BringSubviewToFront(drawerClose);
        }
        if(selected=="Bag")height=(nfloat)Math.Min((double)height+48,Math.Max(180,(double)(controlY-top-52)-68));
        if(selected=="Paperdoll")height=(nfloat)Math.Min(Math.Max(0,(double)(controlY-top-52)-68),76+CharacterDetailsView.PreferredHeight((double)w-24));
        if(selected is "Skills" or "Quests" or "Players")height=(nfloat)Math.Min(300,Math.Max(210,(double)(controlY-top-52)));
        var drawerBottom=(nfloat)controlY;
        if(selected=="Chat")
        {
            drawerBottom=(nfloat)tabY;height=chat.PreferredHeight+24;
            if(chat.Editing)
            {
                drawerBottom=(nfloat)Math.Min(drawerBottom,chatKeyboardTop);
                if(chat.AccessoryTop(this) is {} accessoryTop)drawerBottom=(nfloat)Math.Min(drawerBottom,accessoryTop);
                // Preserve the normal character's screen-center foot position.
                // Account for the sprite's feet below the projected tile center.
                var playerBottom=top+58+(controlY-top-59)/2+16;
                height=(nfloat)Math.Min(156,Math.Max(104,(double)(drawerBottom-playerBottom-12)));
            }
        }
#endif
        #if MACCATALYST
        var panelY=top+(bottom-top)*328/480;
        height=drawerBottom-panelY;
        drawer.Frame=new CGRect(desktop.PanelLeft,panelY,w,height);
#else
        drawer.Frame=new CGRect(0,drawerBottom-height,w,height);
#endif
#if MACCATALYST
        const int drawerContentOffset=0,drawerCloseTop=4;
#else
        // Keep the 44-point close target and all content inside the shared rails.
        const int drawerContentOffset=12,drawerCloseTop=WoodPanelStyle.ContentInset;
#endif
        CGRect DrawerBody(nfloat x,nfloat y,nfloat width,nfloat bottomPadding)
        {
            var bodyY=y+drawerContentOffset;
#if !MACCATALYST
            bottomPadding=WoodPanelStyle.ContentInset;
#endif
            return new CGRect(x,bodyY,width,Math.Max(0,(double)(height-bodyY-bottomPadding)));
        }
        panelTitle.Frame=new CGRect(selected=="Stats"?20:14,selected=="Stats"?drawerCloseTop:12,selected=="Stats"?80:w-152,28);
        drawerClose.Frame=new CGRect(w-56,drawerCloseTop,44,44);drawer.BringSubviewToFront(drawerClose);
        stats.Summary.Frame=new CGRect(12,48+drawerContentOffset,w-24,38);stats.LayoutSummary();
        var actionWidth=(equipWeapon.Hidden?0:92)+(dropButton.Hidden?0:80)+(styleEquip.Hidden?0:72);
        panelMessage.Frame=new CGRect(14,52+drawerContentOffset,Math.Max(20,w-28-actionWidth),28);
        styleEquip.Frame=new CGRect(w-12-(dropButton.Hidden?0:80)-(equipWeapon.Hidden?0:92)-64,48+drawerContentOffset,64,44);
        equipWeapon.Frame=new CGRect(w-12-(dropButton.Hidden?0:80)-84,48+drawerContentOffset,84,44);
        dropButton.Frame=new CGRect(w-84,48+drawerContentOffset,72,44);
        var discardWidth=discardButton.Hidden?0:84;
        discardButton.Frame=new CGRect(12,96+drawerContentOffset,76,44);
        var inventoryTabWidth=(w-32-discardWidth)/3;
        for(var i=0;i<inventoryPages.Length;i++)inventoryPages[i].Frame=new CGRect(12+discardWidth+i*(inventoryTabWidth+4),96+drawerContentOffset,inventoryTabWidth,44);
        inventory.Frame=DrawerBody(12,144,w-24,8);
        stats.Frame=DrawerBody(12,90,w-24,10);
#if !MACCATALYST
        characterDetails.Frame=DrawerBody(12,52,w-24,8);
#endif
        weightLabel.Frame=new CGRect(w-180,15,112,22);
        chat.Frame=skills.Frame=journal.Frame=players.Frame=DrawerBody(12,52,w-24,12);
#if MACCATALYST
        if(selected=="Chat")chat.Frame=chat.Editing?new CGRect(12,8,w-24,Math.Max(0,(double)height-16)):new CGRect(12,4,w-24,Math.Max(0,(double)height-12));
#else
        if(selected=="Chat")chat.Frame=new CGRect(12,12,w-24,Math.Max(0,(double)height-24));
#endif
#if MACCATALYST
        w=screenWidth;
#endif
#if MACCATALYST
        if(selected=="Players")
        {
            panelTitle.Hidden=true;
            players.Frame=new CGRect(0,0,drawer.Bounds.Width,height);
            drawer.BringSubviewToFront(drawerClose);
        }
        if(selected=="Bag")
        {
            var panelWidth=drawer.Bounds.Width;
            panelMessage.Frame=new CGRect(12,32,panelWidth-202,22);
            weightLabel.Frame=new CGRect(panelWidth-202,9,128,20);
            var pageWidth=36;
            for(var i=0;i<inventoryPages.Length;i++)inventoryPages[i].Frame=new CGRect(12+i*(pageWidth+2),58,pageWidth,26);
            inventory.Frame=new CGRect(12,88,panelWidth-24,Math.Max(0,(double)height-94));
        }
#endif
        var worldBottom=sceneLocked?bottom-8:controlY;
        worldBorder.Frame=new CGRect(0,top+statusHeight,w,(nfloat)Math.Max(0,(double)(worldBottom-top-statusHeight)));
        #if MACCATALYST
        var inset=w*8/640;
        World.Frame=new CGRect(inset,top+statusHeight,w-inset*2,Math.Max(1,worldBottom-top-statusHeight));
#else
        World.Frame=new CGRect(7,worldBorder.Frame.Y+6,w-14,Math.Max(1,(double)worldBorder.Frame.Height-7));
#endif
#if MACCATALYST
        screenWood.HorizontalSeams=sceneLocked?[top+statusHeight]:[top+statusHeight,controlY,hudBottom];
#else
        screenWood.HorizontalSeams=sceneLocked?[top+52]:ChatOpen
            ?chat.Editing?[top+52,drawer.Frame.Y,drawer.Frame.GetMaxY()]:[top+52,drawer.Frame.Y,(nfloat)tabY,(nfloat)hudBottom]
            :[top+52,(nfloat)controlY,(nfloat)tabY,(nfloat)hudBottom];
#endif
        var apertureHeight=ChatOpen?Math.Max(0,Math.Min((double)World.Frame.Height,(double)(drawer.Frame.Y-World.Frame.Y))):(double)World.Frame.Height;
        screenWood.Aperture=new CGRect(edge-.5f,World.Frame.Y-.5f,w-2*edge+1,apertureHeight+1);
        screenWood.SetNeedsLayout();
        mapOverview.Frame=World.Frame;
#if MACCATALYST
        LayoutRadar();LayoutDesktopPaperdoll();
#endif
        var noticeHeight=Math.Min(56,Math.Max(32,(double)worldMessage.SizeThatFits(new CGSize(w-52,100)).Height+12));
        var noticeBottom=expanded&&!drawer.Hidden?(double)drawer.Frame.Y-8:controlY-8;
        var noticeTop=Math.Max((double)World.Frame.Y+4,noticeBottom-noticeHeight);
        worldMessage.Frame=new CGRect(18,noticeTop,w-36,Math.Max(0,noticeBottom-noticeTop));
        worldMessage.Alpha=sceneLocked || !mapLoading.Hidden?0:1;
        var captionHeight=Math.Min(144,Math.Max(64,sceneCaption.SizeThatFits(new CGSize(w-48,200)).Height+24));
        sceneCaption.Frame=new CGRect(18,World.Frame.GetMaxY()-captionHeight-10,w-36,captionHeight);
        mapLoading.Frame=new CGRect(32,World.Frame.Y+24,w-64,48);
        var nameWidth=Math.Min((double)w-48,Math.Max(120,(double)mapName.SizeThatFits(new CGSize(w-72,100)).Width+32));
        var nameHeight=Math.Max(40,Math.Min(80,(double)mapName.SizeThatFits(new CGSize(nameWidth-24,100)).Height+16));
        mapName.Frame=new CGRect((w-nameWidth)/2,World.Frame.Y+10,nameWidth,nameHeight);
        // Action feedback takes priority if a tall drawer leaves room for only one notice.
        mapName.Alpha=!spellTargetCaption.Hidden || !recoveryNotice.Hidden || !mapOverview.Hidden || !worldMessage.Hidden && worldMessage.Alpha>0 && mapName.Frame.IntersectsWith(worldMessage.Frame)?0:1;
#if !MACCATALYST
        playersOverlayDismiss.Frame=Bounds;
        // More destinations float over the world without changing its viewport.
        if(selected=="Players" && expanded && !drawer.Hidden)
        {
            var panelWidth=Math.Min(380,w-28);
            var available=Bounds.Height-safe.Top-safe.Bottom-24;
            var panelHeight=Math.Min(440,available);
            drawer.Frame=new CGRect((w-panelWidth)/2,safe.Top+12+(available-panelHeight)/2,panelWidth,panelHeight);
            panelTitle.Hidden=false;panelTitle.Frame=new CGRect(14,12,panelWidth-76,28);
            drawerClose.Frame=new CGRect(panelWidth-56,12,44,44);
            players.Frame=new CGRect(12,64,panelWidth-24,Math.Max(0,panelHeight-76));
            drawer.BringSubviewToFront(drawerClose);
        }
#endif
        LayoutWorldFeedback(w,controlY);
        if(lastViewport!=World.Bounds.Size){lastViewport=World.Bounds.Size;ViewportChanged?.Invoke();}
    }
}
