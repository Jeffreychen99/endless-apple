using CoreGraphics;
#if MACCATALYST && DEBUG
using Endless.Apple.Protocol;
#endif
using UIKit;
namespace Endless.Apple.iOS;

internal sealed class AudioOptionsView:UIView
{
    public event Action? Closed;
    private bool closed;
    private readonly UIView panel=new();
    private readonly UIControl dismiss=new();
    private readonly UIImage background,button;
    private readonly UIButton effects=new HudButton(),music=new HudButton(),done=new HudButton();
#if MACCATALYST
    private readonly UIButton steps=new HudButton(),instruments=new HudButton(),personal=new HudButton(),guild=new HudButton();
    private const int PanelHeight=444;
#else
    private const int PanelHeight=350;
#endif
    private readonly UISlider effectsVolume=new(){MinValue=0,MaxValue=1,Continuous=false},musicVolume=new(){MinValue=0,MaxValue=1,Continuous=false};
    private readonly ActionTitleLabel title=new(){AttributedText=EoTypography.Title("Audio",22)};
    private readonly UILabel effectsLabel=Label("Effects volume"),musicLabel=Label("Music volume");
    private static UILabel Label(string text)=>new(){Text=text,Font=EoTypography.Body(16.5f),TextColor=UIColor.FromRGB(245,225,178)};
    public AudioOptionsView(string root)
    {
        AccessibilityIdentifier="audio-options";AccessibilityViewIsModal=true;Opaque=false;
        background=new DesktopLoginArt(root).CleanPanel();button=new DesktopHudArt(root).Button();
        AddSubview(dismiss);dismiss.TouchUpInside+=(_,_)=>Close();AddSubview(panel);
        panel.AddSubview(new UIImageView(background){Frame=panel.Bounds,AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight});
#if MACCATALYST
        steps.AccessibilityIdentifier="audio-npc-steps";steps.TouchUpInside+=(_,_)=>AudioSettings.NpcSoundsEnabled=!AudioSettings.NpcSoundsEnabled;
        instruments.AccessibilityIdentifier="audio-instruments";instruments.TouchUpInside+=(_,_)=>AudioSettings.InstrumentsEnabled=!AudioSettings.InstrumentsEnabled;
        personal.AccessibilityIdentifier="audio-personal-alert";personal.TouchUpInside+=(_,_)=>AudioSettings.PersonalAlertEnabled=!AudioSettings.PersonalAlertEnabled;
        guild.AccessibilityIdentifier="audio-guild-alert";guild.TouchUpInside+=(_,_)=>AudioSettings.GuildAlertEnabled=!AudioSettings.GuildAlertEnabled;
        UIButton[] buttons=[effects,music,steps,instruments,personal,guild,done];
#else
        UIButton[] buttons=[effects,music,done];
#endif
        foreach(var b in buttons){b.SetBackgroundImage(button,UIControlState.Normal);b.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);EoTypography.StyleAction(b,16.5f);panel.AddSubview(b);}
        foreach(var view in new UIView[]{title,effectsLabel,musicLabel,effectsVolume,musicVolume})panel.AddSubview(view);
        effects.AccessibilityIdentifier="audio-effects";music.AccessibilityIdentifier="audio-music";done.AccessibilityLabel="Done";done.SetTitle("Done",UIControlState.Normal);
        foreach(var slider in new[]{effectsVolume,musicVolume}){slider.MinimumTrackTintColor=UIColor.FromRGB(222,181,83);slider.MaximumTrackTintColor=UIColor.FromRGB(110,76,35);slider.ThumbTintColor=UIColor.FromRGB(245,225,178);}
        effectsVolume.AccessibilityLabel="Sound effects volume";musicVolume.AccessibilityLabel="Music volume";
        effects.TouchUpInside+=(_,_)=>AudioSettings.EffectsEnabled=!AudioSettings.EffectsEnabled;
        music.TouchUpInside+=(_,_)=>AudioSettings.MusicEnabled=!AudioSettings.MusicEnabled;
        effectsVolume.ValueChanged+=(_,_)=>AudioSettings.EffectsVolume=effectsVolume.Value;
        musicVolume.ValueChanged+=(_,_)=>AudioSettings.MusicVolume=musicVolume.Value;
        done.TouchUpInside+=(_,_)=>Close();AudioSettings.Changed+=Refresh;Refresh();
    }
    private void Refresh()
    {
        effects.SetTitle("Sound effects: "+(AudioSettings.EffectsEnabled?"On":"Off"),UIControlState.Normal);
        music.SetTitle("Music: "+(AudioSettings.MusicEnabled?"On":"Off"),UIControlState.Normal);
        effects.AccessibilityValue=AudioSettings.EffectsEnabled?"On":"Off";music.AccessibilityValue=AudioSettings.MusicEnabled?"On":"Off";
#if MACCATALYST
        SetToggle(steps,"NPC sounds",AudioSettings.NpcSoundsEnabled);
        SetToggle(instruments,"Instruments",AudioSettings.InstrumentsEnabled);
        SetToggle(personal,"Personal alerts",AudioSettings.PersonalAlertEnabled);
        SetToggle(guild,"Guild alerts",AudioSettings.GuildAlertEnabled);
#endif
        effectsVolume.Value=AudioSettings.EffectsVolume;musicVolume.Value=AudioSettings.MusicVolume;
    }
#if MACCATALYST
    private static void SetToggle(UIButton button,string label,bool enabled)
    {
        var value=enabled?"On":"Off";
        EoTypography.StyleAction(button,13);
        button.SetTitle($"{label} · {value}",UIControlState.Normal);
        button.AccessibilityValue=value;
    }
#endif
#if MACCATALYST && DEBUG
    internal void VerifyDesktopBankToggles()
    {
        foreach(var (button,bank) in new[]{(steps,WorldSoundBank.Walk),(instruments,WorldSoundBank.Instrument),
            (personal,WorldSoundBank.PersonalAlert),(guild,WorldSoundBank.GuildAlert)})
        {
            var previous=SceneSoundPlayer.BankEnabled(bank);
            button.SendActionForControlEvents(UIControlEvent.TouchUpInside);
            try
            {
                if(SceneSoundPlayer.BankEnabled(bank)==previous || !SceneSoundPlayer.BankEnabled(WorldSoundBank.Attack) ||
                    (bank==WorldSoundBank.Walk && SceneSoundPlayer.BankEnabled(WorldSoundBank.Died)==previous))
                    throw new InvalidOperationException("Audio preference did not isolate the selected sound bank.");
            }
            finally{button.SendActionForControlEvents(UIControlEvent.TouchUpInside);}
        }
    }
#endif
    public void Close(){if(closed)return;closed=true;RemoveFromSuperview();Closed?.Invoke();Dispose();}
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();dismiss.Frame=Bounds;var width=Math.Min(320,Bounds.Width-40);
        panel.Frame=new CGRect((Bounds.Width-width)/2,(Bounds.Height-PanelHeight)/2,width,PanelHeight);
        title.Frame=new CGRect(16,12,width-32,30);effects.Frame=new CGRect(16,50,width-32,44);
        effectsLabel.Frame=new CGRect(20,103,width-40,24);effectsVolume.Frame=new CGRect(20,128,width-40,34);
        music.Frame=new CGRect(16,172,width-32,44);musicLabel.Frame=new CGRect(20,225,width-40,24);musicVolume.Frame=new CGRect(20,250,width-40,34);
#if MACCATALYST
        var half=(width-38)/2;
        steps.Frame=new CGRect(16,294,half,40);instruments.Frame=new CGRect(22+half,294,half,40);
        personal.Frame=new CGRect(16,338,half,40);guild.Frame=new CGRect(22+half,338,half,40);
#endif
        done.Frame=new CGRect(width-108,PanelHeight-56,92,44);
    }
    protected override void Dispose(bool disposing){if(disposing){AudioSettings.Changed-=Refresh;background.Dispose();button.Dispose();}base.Dispose(disposing);}
}
