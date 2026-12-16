#if MACCATALYST
using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

internal sealed partial class CharacterDetailsView
{
    // Graphics 90/91 are 405×290 pages in the official 0.4.59 archive.
    private static readonly CGRect[] DesktopCosmetics=[
        new(85,81,56,98),new(85,20,56,53),new(151,81,56,98),
        new(151,20,56,53),new(22,188,56,52),new(151,188,56,86),new(85,219,56,53)];
    internal WorldAttributes? OwnAttributes {get;set;}
    private readonly UIButton desktopInfo=new HudButton();
    private readonly UILabel[] desktopStats=new UILabel[8];
    private readonly UIImageView classGlyph=new();
    private readonly Dictionary<int,UIImage> classGlyphArt=[];
    private int? shownClass;
    private readonly UIImageView[] badgeViews=[new(),new(),new()];
    private readonly Dictionary<PaperdollBadge,UIImage> badgeArt=[];
    private IReadOnlyList<PaperdollBadge>? shownBadges;
    private UIView? profilePane;
    private readonly UILabel[] profileLabels=new UILabel[8];
    private bool showingProfile;
    private readonly UIButton guildCard=new HudButton(){AccessibilityLabel="Show guild card"};
    private string? desktopProfileRoot;
    private UIView? guildPage;
    private DesktopGuildEmblem? guildEmblem;
    private UILabel? guildPageName,guildPageRank;
    private bool showingGuildPage;
    private static readonly string[] ProfileLabels=["Name","Home","Class","Partner","Title","Job","Guild","Rank"];
    internal Func<int,bool>? SwitchLoadout {get;set;}
    private readonly UIButton[] loadoutButtons=[new HudButton(),new HudButton(),new HudButton()];
    private void SetupDesktopProfile(string root)
    {
        for(var i=0;i<loadoutButtons.Length;i++)
        {
            var mode=i;
            var button=loadoutButtons[i];
            button.AccessibilityLabel=mode==2?"Cosmetics":$"Equip loadout {mode+1}";
            button.TouchUpInside+=(_,_)=>{
                if(mode==2){if(!cosmetic)style.SendActionForControlEvents(UIControlEvent.TouchUpInside);return;}
                if(cosmetic)style.SendActionForControlEvents(UIControlEvent.TouchUpInside);
                if(IsOwnPaperdoll && SwitchLoadout?.Invoke(mode)!=true)
                    selection.Text="Loadout already equipped or unavailable.";
            };
            board.AddSubview(button);
        }
        desktopProfileRoot=root;
        foreach(var badge in badgeViews)
        {
            badge.Hidden=true;
            badge.Layer.MagnificationFilter=badge.Layer.MinificationFilter=CoreAnimation.CALayer.FilterNearest;
            board.AddSubview(badge);
        }
        profilePane=new UIView{BackgroundColor=UIColor.FromRGB(60,48,32),Hidden=true};
        board.AddSubview(profilePane);
        for(var i=0;i<fields.Length;i++)
        {
            profileLabels[i]=new UILabel{Text=ProfileLabels[i],Font=EoTypography.Body(10),TextColor=UIColor.FromRGB(212,177,115)};
            profilePane.AddSubviews(profileLabels[i],fields[i]);
        }
        guildCard.SetTitleColor(UIColor.FromRGB(245,222,180),UIControlState.Normal);
        guildCard.TitleLabel!.Font=EoTypography.Body(14);
        guildCard.HorizontalAlignment=UIControlContentHorizontalAlignment.Left;
        guildCard.TouchUpInside+=(_,_)=>OpenGuildCard();
        profilePane.AddSubview(guildCard);
        SetupInspectedQuests();
        for(var i=0;i<desktopStats.Length;i++)
        {
            desktopStats[i]=new UILabel {Font=EoTypography.Body(11),TextColor=UIColor.FromRGB(241,222,179)};
            board.InsertSubviewBelow(desktopStats[i],profilePane);
        }
        classGlyph.Layer.MagnificationFilter=classGlyph.Layer.MinificationFilter=CoreAnimation.CALayer.FilterNearest;
        board.InsertSubviewBelow(classGlyph,profilePane);
        desktopInfo.SetBackgroundImage(styleButtonArt,UIControlState.Normal);
        desktopInfo.SetTitle("Profile",UIControlState.Normal);
        desktopInfo.TitleLabel!.Font=EoTypography.Body(14);
        desktopInfo.TouchUpInside+=(_,_)=>
        {
            if(showingInspectedQuests)showingInspectedQuests=false;
            else if(showingGuildPage)showingGuildPage=false;
            else showingProfile=!showingProfile;
            SetNeedsLayout();
        };
        AddSubview(desktopInfo);
    }
    private readonly PresentationValue<(string?,int?,int?,int?,int?,WorldAttributes?,PaperdollCombatStats?)> desktopVitals=new();
    private void UpdateDesktopVitals(WorldActor? actor,WorldPaperdoll? details)
    {
        var attributes=IsOwnPaperdoll?OwnAttributes:null;
        var stats=details?.CombatStats;
        if(!desktopVitals.Changed((actor?.Name,actor?.Hp,actor?.MaxHp,actor?.Tp,actor?.MaxTp,attributes,stats)))return;
        var values=new[]{details?.Name??actor?.Name,
            stats is not null?$"{stats.Hp} / {stats.MaxHp}":actor is {Hp:{} hp,MaxHp:>0}?$"{hp} / {actor.MaxHp}":null,
            stats is not null?$"{stats.Tp} / {stats.MaxTp}":actor is {Tp:{} tp,MaxTp:{} maxTp}?$"{tp} / {maxTp}":null,
            stats is not null?$"{stats.MinDamage}–{stats.MaxDamage}":attributes is null?null:$"{attributes.MinDamage}–{attributes.MaxDamage}",
            (stats?.Accuracy??attributes?.Accuracy)?.ToString(),(stats?.Evade??attributes?.Evade)?.ToString(),
            (stats?.Armor??attributes?.Armor)?.ToString(),stats?.Critical.ToString()};
        for(var i=0;i<values.Length;i++)if(desktopStats[i].Text!=(values[i]??"—"))desktopStats[i].Text=values[i]??"—";
    }
    private static UILabel GuildPageLabel(int size)=>new()
    {
        Font=EoTypography.Body(size),TextColor=UIColor.FromRGB(245,222,180),
        TextAlignment=UITextAlignment.Center,AdjustsFontSizeToFitWidth=true
    };

    private void CreateGuildPage(string root)
    {
        guildPage=new UIView{Hidden=true,AccessibilityIdentifier="paperdoll-guild-page"};
        using var pageArt=new DesktopHudArt(root).CropCurrent(91,810,0,405,290);
        var pageBackground=new UIImageView(pageArt){AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight};
        pageBackground.Layer.MagnificationFilter=pageBackground.Layer.MinificationFilter=CoreAnimation.CALayer.FilterNearest;
        guildEmblem=new DesktopGuildEmblem(root);
        guildPageName=GuildPageLabel(13);guildPageRank=GuildPageLabel(11);
        guildPage.AddSubviews(pageBackground,guildEmblem,guildPageName,guildPageRank);
        board.InsertSubviewBelow(guildPage,desktopStats[0]);
    }

    private void OpenGuildCard()
    {
        if(profile is not {GuildBanner:{} banner} details)return;
        CancelDrag();
        if(guildPage is null)CreateGuildPage(desktopProfileRoot!);
        showingGuildPage=true;
        guildEmblem!.Update(details.Guild,banner);
        guildPageName!.Text=details.Guild;
        guildPageRank!.Text=details.Rank;
        SetNeedsLayout();
    }

    private void UpdateDesktopBadges(IReadOnlyList<PaperdollBadge>? badges)
    {
        if(ReferenceEquals(shownBadges,badges))return;
        shownBadges=badges;
        for(var i=0;i<badgeViews.Length;i++)
        {
            var view=badgeViews[i];
            view.Image=null;
            if(badges is null || i>=badges.Count || badges[i] is not {Column:>=0 and <10,Row:>=0 and <3} tile)
                continue;
            if(!badgeArt.TryGetValue(tile,out var image))
            {
                var sheet=ClientAssets.For(desktopProfileRoot!).Archive("gfx/gfx003.egf").Bitmap(24);
                image=DesktopHudArt.Crop(sheet,tile.Column*14,tile.Row*14,13,13,true);
                badgeArt.Add(tile,image);
            }
            view.Image=image;
        }
    }

    private void UpdateDesktopClassGlyph(int? classId)
    {
        if(shownClass==classId)return;
        shownClass=classId;
        classGlyph.Image=null;
        if(classId is not (>=2 and <=7))return;
        var id=classId.Value;
        if(!classGlyphArt.TryGetValue(id,out var image))
        {
            var sheet=ClientAssets.For(desktopProfileRoot!).Archive("gfx/gfx002.egf").Bitmap(7);
            image=DesktopHudArt.Crop(sheet,(id-1)*35,0,34,49,true);
            classGlyphArt.Add(id,image);
        }
        classGlyph.Image=image;
    }

    private void DisposeDesktopProfileArt()
    {
        foreach(var view in badgeViews)view.Image=null;
        foreach(var image in badgeArt.Values)image.Dispose();
        badgeArt.Clear();
        classGlyph.Image=null;
        foreach(var image in classGlyphArt.Values)image.Dispose();
        classGlyphArt.Clear();
    }

    private void UpdateDesktopGuildCard(WorldPaperdoll? details)
    {
        if(profile?.PlayerId!=details?.PlayerId || profile?.Guild!=details?.Guild || profile?.GuildBanner!=details?.GuildBanner)
            showingGuildPage=false;
        if(profile?.PlayerId!=details?.PlayerId)showingInspectedQuests=false;
        inspectedQuestButton.Hidden=details is null;
        if(showingGuildPage)guildPageRank!.Text=details?.Rank;
        guildCard.Hidden=details?.GuildBanner is null;
        guildCard.SetTitle(details?.Guild,UIControlState.Normal);
    }

#if DEBUG
    internal void VerifyBadgePreview()
    {
        LayoutIfNeeded();
        if(badgeViews.Count(view=>!view.Hidden && view.Image is not null)!=3 ||
            badgeArt.Count!=3)
            throw new InvalidOperationException("Paperdoll badges did not resolve their atlas cells.");
    }

    internal void VerifyGuildCardPreview()
    {
        desktopInfo.SendActionForControlEvents(UIControlEvent.TouchUpInside);
        LayoutIfNeeded();
        if(guildCard.Hidden || !fields[6].Hidden || guildCard.Frame.Width<=0)
            throw new InvalidOperationException("Guild card control is missing from the paperdoll profile.");
        guildCard.SendActionForControlEvents(UIControlEvent.TouchUpInside);
        LayoutIfNeeded();
        if(guildPage!.Hidden || !profilePane!.Hidden || guildEmblem!.Bounds.Width<=0)
            throw new InvalidOperationException("Guild page did not replace the profile.");
    }
#endif

    private void LayoutDesktopProfile(double scale)
    {
        for(var i=0;i<loadoutButtons.Length;i++)
        {
            var button=loadoutButtons[i];button.Enabled=i==2 || IsOwnPaperdoll;
            button.Hidden=showingProfile || showingGuildPage || showingInspectedQuests;
            button.Frame=new CGRect((289+i*35)*scale,46*scale,33*scale,27*scale);
        }
        if(guildPage is not null)guildPage.Hidden=!showingGuildPage;
        if(showingGuildPage)
        {
            guildPage!.Frame=board.Bounds;
            guildPage.Subviews[0].Frame=guildPage.Bounds;
            guildEmblem!.Bounds=new CGRect(0,0,96,124);
            guildEmblem.Transform=CGAffineTransform.MakeScale((nfloat)scale,(nfloat)scale);
            guildEmblem.Center=new CGPoint(118*scale,114*scale);
            guildPageName!.Frame=new CGRect(22*scale,163*scale,181*scale,25*scale);
            guildPageRank!.Frame=new CGRect(22*scale,216*scale,181*scale,20*scale);
        }
        for(var i=0;i<badgeViews.Length;i++)
        {
            var badge=badgeViews[i];
            badge.Hidden=badge.Image is null || showingProfile || showingGuildPage || showingInspectedQuests || cosmetic;
            if(!badge.Hidden)badge.Frame=new CGRect((115-(shownBadges?.Count??0)*8+i*16)*scale,55*scale,13*scale,13*scale);
        }
        profilePane!.Hidden=!showingProfile || showingGuildPage || showingInspectedQuests;
        profilePane.Frame=new CGRect(219*scale,10*scale,176*scale,270*scale);
        classGlyph.Frame=new CGRect(229*scale,8*scale,34*scale,49*scale);
        desktopStats[0].Frame=new CGRect(268*scale,23*scale,120*scale,18*scale);
        for(var i=1;i<desktopStats.Length;i++)
            desktopStats[i].Frame=new CGRect(262*scale,(82+(i-1)*23.5)*scale,120*scale,17*scale);
        for(var i=0;i<fields.Length;i++)
        {
            fields[i].AccessibilityLabel=ProfileLabels[i];
            profileLabels[i].Frame=new CGRect(6*scale,(4+i*27)*scale,164*scale,14*scale);
            fields[i].Frame=new CGRect(6*scale,(16+i*27)*scale,164*scale,16*scale);
        }
        LayoutInspectedQuests(scale);
        guildCard.Frame=fields[6].Frame;
        fields[6].Hidden=!guildCard.Hidden;
        var readOnlyPage=showingGuildPage || showingInspectedQuests;
        style.Hidden=itemDetails.Hidden=readOnlyPage;
        desktopInfo.SetTitle(readOnlyPage?"Back":showingProfile?"Stats":"Profile",UIControlState.Normal);
    }
}

#endif
