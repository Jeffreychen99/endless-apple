using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;
namespace Endless.Apple.iOS;

internal sealed class PhoneEffects(Func<IReadOnlyList<ActiveStatus>> values,Func<int,string> skillName):PhoneServiceForm(null)
{
    private IReadOnlyList<ActiveStatus>? shown;
    private readonly List<(ActiveStatus Status,UILabel Label)> rows=[];
    private long second=-1;
    protected override void Draw()
    {
        Clear();rows.Clear();shown=values();
        Label("Active effects",true);
        if(shown.Count==0)Label("No active effects.");
        foreach(var effect in shown)rows.Add((effect,Label("")));
        DismissButton("Close",()=>DismissViewController(false,null));second=-1;Refresh();View!.SetNeedsLayout();
    }
    internal void Refresh()
    {
        if(!IsViewLoaded)return;
        if(!ReferenceEquals(shown,values())){Draw();return;}
        var now=Environment.TickCount64;if(second==now/1000)return;second=now/1000;
        foreach(var (effect,label) in rows)
        {
            var name=effect.Server?effect.ServerName:skillName(effect.Id);
            var remaining=effect.ExpiresAt==long.MaxValue?"":$" · {Math.Max(0,(effect.ExpiresAt-now+999)/1000)}s remaining";
            label.Text=name+(effect.Stacks>1?$" ×{effect.Stacks}":"")+remaining;
        }
    }
}

public sealed partial class GameHudView
{
    private PhoneBossBars? phoneBosses;
    private IReadOnlyList<BossBar>? shownPhoneBosses;
    private readonly UILabel phoneEventText=new(){Hidden=true,Lines=2,Font=EoTypography.Body(14),TextColor=UIColor.FromRGB(255,235,185),
        BackgroundColor=UIColor.FromRGBA(37,29,20,210),UserInteractionEnabled=false};
    private UIButton? phoneEffectButton;
    private UIImage? phoneEffectPlaque;
    private PhoneEffects? phoneEffects;
    private int shownEffectCount=-1;
    private (WorldEventMessage?,WorldDefeat?,EventScore?) shownCombatMessage;
    private long shownMinigameActivity;
    private void OpenPhoneEffects()
    {
        if(phoneCoreWorld is not {} world)return;
        var panel=new PhoneEffects(()=>world.ActiveStatuses,id=>skills.Catalog.Find(id)?.Name??$"Skill {id}");
        if(PresentPhoneService(panel))phoneEffects=panel;else panel.Dispose();
    }
    private void UpdatePhoneCombat(RechargedWorldState world,NpcCatalog catalog)
    {
        if(phoneEffects?.PresentingViewController is null){phoneEffects?.Dispose();phoneEffects=null;}
        else phoneEffects.Refresh();
        if(phoneEffectButton is null)
        {
            phoneEffectPlaque=new DesktopLoginArt(desktopAssetRoot).BlankPlaque();
            phoneEffectButton=new HudButton{Frame=new CGRect(Math.Max(0,World.Bounds.Width-100),8,92,44),AutoresizingMask=UIViewAutoresizing.FlexibleLeftMargin,Hidden=true};
            phoneEffectButton.SetBackgroundImage(phoneEffectPlaque,UIControlState.Normal);phoneEffectButton.TitleLabel!.Font=EoTypography.Body(13);
            phoneEffectButton.SetTitleColor(UIColor.FromRGB(255,235,185),UIControlState.Normal);phoneEffectButton.TouchUpInside+=(_,_)=>OpenPhoneEffects();World.AddSubview(phoneEffectButton);
            phoneEventText.Frame=new CGRect(8,8,Math.Max(1,World.Bounds.Width-116),44);phoneEventText.AutoresizingMask=UIViewAutoresizing.FlexibleWidth;World.AddSubview(phoneEventText);
        }
        var hidden=sceneLocked || !world.Entered || world.TransitionPending;
        phoneEffectButton.Hidden=hidden || world.ActiveStatuses.Count==0;
        if(shownEffectCount!=world.ActiveStatuses.Count)
        {shownEffectCount=world.ActiveStatuses.Count;phoneEffectButton.SetTitle($"Effects: {shownEffectCount}",UIControlState.Normal);phoneEffectButton.AccessibilityLabel=$"{shownEffectCount} active effects. Show durations and stacks.";}
        if(!ReferenceEquals(shownPhoneBosses,world.BossBars))
        {
            shownPhoneBosses=world.BossBars;
            if(world.BossBars.Count>0)
            {
                if(phoneBosses is null){phoneBosses=new PhoneBossBars(desktopAssetRoot){Frame=new CGRect(8,58,206,72)};World.AddSubview(phoneBosses);}
                phoneBosses.Set(world.BossBars,catalog);
            }
        }
        if(phoneBosses is not null)phoneBosses.Hidden=hidden || world.BossBars.Count==0;
        var current=(world.EventMessage,world.Defeat,world.VisibleEventScore);
        if(current!=shownCombatMessage)
        {
            shownCombatMessage=current;
            phoneEventText.Text=world.Defeat is {} defeat?DefeatText(defeat,catalog):
                world.EventMessage is {} message?message.Format(id=>dialogs?.Label(id)):
                world.VisibleEventScore is {} score?$"Event score: {score.First} – {score.Second}":"";
        }
        phoneEventText.Hidden=hidden || string.IsNullOrEmpty(phoneEventText.Text);
        UpdateHazard(hidden?null:world.Hazard);
        if(shownMinigameActivity!=world.MinigameActivityRevision)
        {shownMinigameActivity=world.MinigameActivityRevision;if(shownMinigameActivity>0)UpdateWorldMessage(dialogs?.Label(664)??"Players are active in the minigames.",true);}
    }
    private string DefeatText(WorldDefeat defeat,NpcCatalog catalog)
    {
        var source=defeat.Kind switch{1=>catalog.Name(defeat.Source),11=>"spikes",12=>"pencil",22=>"poison",23=>"cold",_=>null};
        return source is null?"You are defeated.":$"Defeated by {source}"+(defeat.Kind==1?$" · {defeat.Value} damage":"");
    }
    private void DisposePhoneCore()
    {
        foreach(var panel in new UIViewController?[]{phoneLoadouts,phoneWaypoints,phoneSchedule,phoneEffects,phoneSpawn,phoneBarber,desktopInn,lawForm,ceremonyForm?.View})
        {if(panel is null)continue;if(panel.PresentingViewController is not null)panel.DismissViewController(false,null);panel.Dispose();}
        phoneBosses?.Dispose();phoneEffectButton?.Dispose();phoneEffectPlaque?.Dispose();phoneEventText.Dispose();
        hazardLayer?.Image?.Dispose();hazardLayer?.Dispose();phoneCoreWorld=null;
    }
}
