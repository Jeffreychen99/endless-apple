using Endless.Apple.Protocol;
using Endless.Apple.World;
using Foundation;
using UIKit;

namespace Endless.Apple.iOS;

/// <summary>Login shell with a credential-free official-server connection check.</summary>
public sealed partial class ConnectionViewController : UIViewController
{
    private readonly UILabel status = Label("Server not checked", UIFontTextStyle.Title2);
    private readonly UILabel detail = Label("Check the server connection. No account is needed.", UIFontTextStyle.Body);
    private readonly UITextField username = AccountField("Username", false);
    private readonly UITextField password = AccountField("Password", true);
    private readonly UILabel loginNameError=new(){Hidden=true,Lines=0,Font=EoTypography.Body(13),TextColor=UIColor.FromRGB(255,204,150)};
    private readonly UILabel loginPasswordError=new(){Hidden=true,Lines=0,Font=EoTypography.Body(13),TextColor=UIColor.FromRGB(255,204,150)};
    private static bool ValidateLoginField(UITextField field,UILabel error)
    {
        var value=field.Text??"";
        var valid=value.Length is >=1 and <=16 && value.All(c=>c is >= ' ' and <= '~');
        error.Text=valid?"":"Enter 1–16 printable ASCII characters.";error.Hidden=valid;return valid;
    }
    private readonly UILabel characters = Label("", UIFontTextStyle.Body);
    private readonly UIStackView characterChoices = new() { Axis = UILayoutConstraintAxis.Vertical, Spacing = 8 };
    private readonly UIButton disconnect = new HudButton();
    private readonly UIImageView worldPreview = new() { ContentMode = UIViewContentMode.ScaleAspectFit, Hidden = true };
    private readonly UIButton signIn = new HudButton();
    private readonly UIButton remember = new HudButton{IsTextAction=false};
    private bool rememberEnabled;
    private DesktopLoginArt? desktopArt;
    private DesktopLoginBackdrop? loginBackdrop;
    private WorldArtwork? selectionArtwork;
    private readonly UIButton credits = new HudButton();
    private GameHudView? hud;
    private UIStackView? loginFields;
    private UIView? rosterRegion;
    private UIStackView? screenStack;
    private UIImage? loginPanelArt;
    private UIImage? loginButtonArt;
    private readonly ConnectionAttemptOwner connectionAttempts=new();
    // Preview hosts use the same single-owner boundary as real connections.
    private CancellationTokenSource? cancellation
    {
        get=>connectionAttempts.Current;
        set
        {
            if(value is not null)connectionAttempts.Attach(value);
            else if(connectionAttempts.Current is {} current)connectionAttempts.Complete(current);
        }
    }
    private bool launchCheckStarted;
    private bool sceneActive=true;
    private SceneSoundPlayer? sceneSounds;
    private MapAmbientLoopPlayer? mapLoops;
    private MapMusicPlayer? mapMusic;
    private Action? stopWorldIntent,resumeWorldPresentation;
    private readonly UILabel response = Label("No response yet", UIFontTextStyle.Caption1);

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        OverrideUserInterfaceStyle = UIUserInterfaceStyle.Dark;
        View!.BackgroundColor = UIColor.FromRGB(112,80,39);
        var assetRoot=ClientBundle.WorldAssets;
        loginBackdrop=new DesktopLoginBackdrop(assetRoot){Frame=View.Bounds,AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight};
        View.AddSubview(loginBackdrop);
        desktopArt=new DesktopLoginArt(assetRoot);
        loginPanelArt=desktopArt.CleanPanel();
        loginButtonArt=desktopArt.BlankPlaque();
        #if MACCATALYST
        var scroll = new UIScrollView { TranslatesAutoresizingMaskIntoConstraints = false };
#else
        var scroll = new FixedFormScrollView { TranslatesAutoresizingMaskIntoConstraints = false };
#endif
#if !MACCATALYST
        // These are fixed screens. Retain the keyboard-aware layout guide, but
        // do not allow dragging/bouncing into empty space around the form.
        scroll.ScrollEnabled=false;scroll.Bounces=false;
        scroll.AlwaysBounceVertical=scroll.AlwaysBounceHorizontal=false;
        scroll.ShowsVerticalScrollIndicator=scroll.ShowsHorizontalScrollIndicator=false;
#endif
        var stack = new LayoutStack { Axis = UILayoutConstraintAxis.Vertical, Spacing = 8, TranslatesAutoresizingMaskIntoConstraints = false };
        screenStack=stack;stack.LaidOut=UpdateArtworkRegion;
        View.AddSubview(scroll);
        scroll.AddSubview(stack);
        var title = new UIView();
        #if MACCATALYST
        title.HeightAnchor.ConstraintEqualTo(8).Active=true;
#else
        title.HeightAnchor.ConstraintEqualTo(107).Active=true;
#endif
        #if MACCATALYST
        const string platformName="Mac";
#else
        const string platformName="iPhone";
#endif
        var subtitle = Label($"UNOFFICIAL • {platformName.ToUpperInvariant()} CLIENT", UIFontTextStyle.Caption1);
        subtitle.TextColor = UIColor.SecondaryLabel;
        var profile = ServerProfile.Official;
        var server = Label($"Official world · {profile.Host}", UIFontTextStyle.Subheadline);
        server.TextColor = UIColor.SecondaryLabel;
        signIn.SetTitle("Sign in", UIControlState.Normal);
        signIn.TouchUpInside += TestSignIn;
        username.ReturnKeyType=UIReturnKeyType.Next;
        username.ShouldReturn=_=>{password.BecomeFirstResponder();return false;};
        foreach(var (field,error) in new[]{(username,loginNameError),(password,loginPasswordError)})
        {
            field.EditingChanged+=(_,_)=>{if(!error.Hidden)ValidateLoginField(field,error);};
            field.EditingDidEnd+=(_,_)=>{if(!string.IsNullOrEmpty(field.Text))ValidateLoginField(field,error);};
        }
        password.ReturnKeyType=UIReturnKeyType.Go;
        password.ShouldReturn=_=>{TestSignIn(this,EventArgs.Empty);return false;};
        signIn.BackgroundColor = UIColor.SecondarySystemBackground;
        signIn.Layer.CornerRadius = 12;
        signIn.HeightAnchor.ConstraintEqualTo(44).Active = true;
        worldPreview.HeightAnchor.ConstraintEqualTo(300).Active = true;
        worldPreview.AccessibilityLabel = "Current map terrain preview";
        var loginNote = Label($"Auto-login opens character selection on this {platformName}.", UIFontTextStyle.Footnote);
        remember.SetTitle("☐ Remember me", UIControlState.Normal);
        remember.AccessibilityIdentifier = "remember-account";
        remember.TouchUpInside += (_, _) =>
        {
            if (rememberEnabled && !RememberedAccount.Forget())
            { status.Hidden=detail.Hidden=false;status.Text="Remember me";detail.Text = "Could not remove the saved account. Please try again."; return; }
            SetRemember(!rememberEnabled);
        };
        loginNote.TextColor = UIColor.SecondaryLabel;
        disconnect.AccessibilityIdentifier="leave-selection";
        disconnect.SetTitle("Log out", UIControlState.Normal);
        disconnect.AccessibilityLabel="Log out of account";
        disconnect.Hidden = true;
        disconnect.TouchUpInside += (_, _) => CancelConnection();
        var rule = new UIView { BackgroundColor = UIColor.Separator };
        rule.HeightAnchor.ConstraintEqualTo(1).Active = true;
        response.TextColor = UIColor.SecondaryLabel;
        status.AccessibilityIdentifier = "server-status";
        response.AccessibilityIdentifier = "server-response";
        loginFields=new UIStackView { Axis=UILayoutConstraintAxis.Vertical,Spacing=10,LayoutMarginsRelativeArrangement=true,LayoutMargins=new UIEdgeInsets(20,22,16,22) };
        var panelBackground=new FormPanelBackground(loginPanelArt){TranslatesAutoresizingMaskIntoConstraints=false};
        loginFields.InsertSubview(panelBackground,0);
        NSLayoutConstraint.ActivateConstraints([panelBackground.TopAnchor.ConstraintEqualTo(loginFields.TopAnchor),panelBackground.BottomAnchor.ConstraintEqualTo(loginFields.BottomAnchor),panelBackground.LeadingAnchor.ConstraintEqualTo(loginFields.LeadingAnchor),panelBackground.TrailingAnchor.ConstraintEqualTo(loginFields.TrailingAnchor)]);
        var loginActions=new UIStackView{Axis=UILayoutConstraintAxis.Horizontal,Alignment=UIStackViewAlignment.Center,Spacing=8};
        remember.HorizontalAlignment=UIControlContentHorizontalAlignment.Left;
        remember.HeightAnchor.ConstraintGreaterThanOrEqualTo(44).Active=true;
        remember.SetContentCompressionResistancePriority(750,UILayoutConstraintAxis.Horizontal);
#if MACCATALYST
        signIn.WidthAnchor.ConstraintEqualTo(126).Active=true;
#else
        // On a 320-point phone, preserve Remember me without compressing its text.
        // The shared caption keeps its aspect ratio inside the smaller touch target.
        var preferredSignInWidth=signIn.WidthAnchor.ConstraintEqualTo(126);
        preferredSignInWidth.Priority=749;preferredSignInWidth.Active=true;
        signIn.WidthAnchor.ConstraintGreaterThanOrEqualTo(110).Active=true;
#endif
        loginActions.AddArrangedSubview(remember);loginActions.AddArrangedSubview(new UIView());loginActions.AddArrangedSubview(signIn);
        foreach(var item in new UIView[]{username,loginNameError,password,loginPasswordError,loginActions})loginFields.AddArrangedSubview(item);
#if MACCATALYST
        desktopLoginActions=loginActions;
#endif
        createAccount.SetTitle("Create Account",UIControlState.Normal);
        createAccount.TouchUpInside+=OpenRegistration;

        recoveryButton.SetTitle("Forgot Password",UIControlState.Normal);
        recoveryButton.TouchUpInside+=RecoverPassword;
        var accountActions=new UIStackView{Axis=UILayoutConstraintAxis.Horizontal,Spacing=8,Distribution=UIStackViewDistribution.FillEqually};
        accountActions.AddArrangedSubview(createAccount);accountActions.AddArrangedSubview(recoveryButton);
#if MACCATALYST
        loginFields.AddArrangedSubview(accountActions);
#endif
#if MACCATALYST
        desktopMenuBack=new HudButton();
        desktopMenuBack.SetTitle("Back",UIControlState.Normal);
        foreach(var button in new[]{createAccount,recoveryButton,desktopMenuBack})
#else
        foreach(var button in new[]{createAccount,recoveryButton})
#endif
        {
            button.SetBackgroundImage(loginButtonArt,UIControlState.Normal);
            button.SetTitleColor(UIColor.FromRGB(255,235,185),UIControlState.Normal);
            button.TitleLabel!.Font=EoTypography.Body(14);
            button.HeightAnchor.ConstraintEqualTo(44).Active=true;
        }
#if MACCATALYST
        desktopMenuBack.TouchUpInside+=(_,_)=>ReturnToDesktopStart();
        loginFields.AddArrangedSubview(desktopMenuBack);
#endif
#if !MACCATALYST
        // The credential board owns only credentials, Remember me and Login.
        var credentialPanel=loginFields;
        loginFields=new UIStackView{Axis=UILayoutConstraintAxis.Vertical,Spacing=12};
        loginFields.AddArrangedSubview(credentialPanel);loginFields.AddArrangedSubview(accountActions);
        foreach(var button in new[]{createAccount,recoveryButton})
        {
            StyleLoginButton(button);
            button.TitleLabel!.AdjustsFontSizeToFitWidth=true;button.TitleLabel.MinimumScaleFactor=.7f;
        }
#endif
        foreach(var field in new[]{username,password}){field.LeftView=new UIView(new CGRect(0,0,8,44));field.LeftViewMode=UITextFieldViewMode.Always;field.Font=EoTypography.Body(18.333f);field.BorderStyle=UITextBorderStyle.None;field.Layer.BorderWidth=1;field.Layer.BorderColor=UIColor.FromRGB(135,107,57).CGColor;field.BackgroundColor=UIColor.FromRGB(65,46,29);field.TextColor=UIColor.FromRGB(245,226,177);field.HeightAnchor.ConstraintEqualTo(44).Active=true;}
        // UIKit's secure renderer requires its native masking font. The placeholder
        // remains EO pixel text; entered secrets are always native secure dots.
        password.Font=UIFont.SystemFontOfSize(18);
        password.AttributedPlaceholder=new NSAttributedString("Password",new UIStringAttributes{Font=EoTypography.Body(18.333f),ForegroundColor=UIColor.FromRGB(165,143,116)});
        username.AttributedPlaceholder=new NSAttributedString("Username",new UIStringAttributes{Font=EoTypography.Body(18.333f),ForegroundColor=UIColor.FromRGB(165,143,116)});
        foreach(var b in new[]{signIn,disconnect})StyleLoginButton(b);
        desktopArt.Button(signIn,14,2,120,40);
        StyleLoginButton(signIn);
        signIn.AccessibilityLabel="Sign in";
        remember.SetTitleColor(UIColor.FromRGB(255,235,185),UIControlState.Normal);remember.TitleLabel!.Font=EoTypography.Body(13.75f);
        credits.AccessibilityLabel="View credits";
        desktopArt.Button(credits,13,2,180,40);
        StyleLoginButton(credits);
        credits.SetImage(null,UIControlState.Normal);credits.SetImage(null,UIControlState.Highlighted);
        // Credits now uses the same blank plaque and live lettering as account actions.
        credits.HeightAnchor.ConstraintEqualTo(44).Active=true;
#if MACCATALYST
        credits.TouchUpInside+=(_,_)=>ShowDesktopCredits();
#else
        credits.TouchUpInside+=(_,_)=>PresentViewController(new SafariServices.SFSafariViewController(
            new NSUrl("https://www.endless-online.com/credential.html")),true,null);
#endif
        rosterRegion=new UIView{Hidden=true};
        characterChoices.TranslatesAutoresizingMaskIntoConstraints=false;
        rosterRegion.AddSubview(characterChoices);
        NSLayoutConstraint.ActivateConstraints([
            characterChoices.TopAnchor.ConstraintEqualTo(rosterRegion.TopAnchor),
            characterChoices.BottomAnchor.ConstraintEqualTo(rosterRegion.BottomAnchor),
            characterChoices.TrailingAnchor.ConstraintEqualTo(rosterRegion.TrailingAnchor),
            characterChoices.LeadingAnchor.ConstraintEqualTo(rosterRegion.LeadingAnchor)]);
        var supportingActions=new UIStackView{Axis=UILayoutConstraintAxis.Vertical,Alignment=UIStackViewAlignment.Leading,Spacing=6};
        supportingActions.AddArrangedSubview(credits);
        credits.WidthAnchor.ConstraintEqualTo(193).Active=true;
        foreach (var item in new UIView[] { title, status, detail, loginFields, rosterRegion, supportingActions, disconnect, characters, worldPreview, response }) stack.AddArrangedSubview(item);
        characters.Hidden=true;response.Hidden=true;status.Hidden=detail.Hidden=true;
        foreach(var label in new[]{status,detail}){label.Font=EoTypography.Body(16.5f);label.TextColor=UIColor.FromRGB(255,240,203);label.BackgroundColor=UIColor.FromRGBA(44,31,20,205);}
        scroll.KeyboardDismissMode=UIScrollViewKeyboardDismissMode.OnDrag;
#if !MACCATALYST
        var dismissLoginKeyboard=new UITapGestureRecognizer(()=>View.EndEditing(true))
        {
            CancelsTouchesInView=false,
            DelaysTouchesEnded=false
        };
        dismissLoginKeyboard.ShouldReceiveTouch=(_,touch)=>
            (username.IsFirstResponder || password.IsFirstResponder) && touch.View is {} target &&
            target!=username && target!=password &&
            !target.IsDescendantOfView(username) && !target.IsDescendantOfView(password);
        View.AddGestureRecognizer(dismissLoginKeyboard);
#endif
#if MACCATALYST
        macFormLeading=scroll.LeadingAnchor.ConstraintEqualTo(View.LeadingAnchor);
        macFormWidth=scroll.WidthAnchor.ConstraintEqualTo(360);
        macFormTop=scroll.TopAnchor.ConstraintEqualTo(View.SafeAreaLayoutGuide.TopAnchor);
        NSLayoutConstraint.ActivateConstraints([macFormLeading,macFormWidth,macFormTop,scroll.BottomAnchor.ConstraintEqualTo(View.KeyboardLayoutGuide.TopAnchor)]);
#endif
        NSLayoutConstraint.ActivateConstraints([
#if !MACCATALYST
            scroll.TopAnchor.ConstraintEqualTo(View.SafeAreaLayoutGuide.TopAnchor),
            scroll.BottomAnchor.ConstraintEqualTo(View.KeyboardLayoutGuide.TopAnchor),
            scroll.LeadingAnchor.ConstraintEqualTo(View.LeadingAnchor),
            scroll.TrailingAnchor.ConstraintEqualTo(View.TrailingAnchor),
#endif
            stack.TopAnchor.ConstraintEqualTo(scroll.ContentLayoutGuide.TopAnchor, 8),
            stack.BottomAnchor.ConstraintEqualTo(scroll.ContentLayoutGuide.BottomAnchor, -16),
            stack.LeadingAnchor.ConstraintEqualTo(scroll.ContentLayoutGuide.LeadingAnchor, 24),
            stack.TrailingAnchor.ConstraintEqualTo(scroll.ContentLayoutGuide.TrailingAnchor, -24),
            stack.WidthAnchor.ConstraintEqualTo(scroll.FrameLayoutGuide.WidthAnchor, 1, -48)
        ]);
    }

#if MACCATALYST
    private NSLayoutConstraint? macFormLeading,macFormWidth,macFormTop;
    public override void ViewDidLayoutSubviews()
    {
        base.ViewDidLayoutSubviews();
        if(macFormWidth is null || View is null)return;
        var selection=loginBackdrop?.SelectionMode==true;
        var width=(nfloat)Math.Min(440,View.Bounds.Width*.49);
        macFormWidth.Constant=width;
        macFormLeading!.Constant=selection?View.Bounds.Width-width-12:12;
        macFormTop!.Constant=selection?4:(nfloat)(View.Bounds.Height*.30);
    }
#endif
#if !MACCATALYST
    private sealed class FixedFormScrollView:UIScrollView
    {
        public override void LayoutSubviews()
        {
            base.LayoutSubviews();
            UIView? Focused(UIView parent)
            {
                if(parent.IsFirstResponder)return parent;
                foreach(var child in parent.Subviews)if(Focused(child) is {} field)return field;
                return null;
            }
            // Keyboard avoidance is programmatic only; the page never accepts drags.
            if(Focused(this) is {} focused)
                ScrollRectToVisible(focused.ConvertRectToView(focused.Bounds,this).Inset(-8,-8),false);
            else if(ContentOffset!=CGPoint.Empty)ContentOffset=CGPoint.Empty;
        }
    }
#endif

    // Decorative artwork must follow the form, not impose its 384×512 raster size.
    private sealed class FormPanelBackground(UIImage? image):UIImageView(image)
    {
        public override CGSize IntrinsicContentSize=>new(-1,-1);
    }

    private void UpdateArtworkRegion()
    {
        if(loginBackdrop==null||screenStack==null)return;
        // UIStackView lays out hidden-state transitions independently of the
        // controller, so reserve space after the stack's own final layout pass.
        var visibleBottom=screenStack.ArrangedSubviews.Where(v=>!v.Hidden)
            .Select(v=>v.ConvertRectToView(v.Bounds,View).Bottom).DefaultIfEmpty(0).Max();
        loginBackdrop.ArtworkTop=visibleBottom+10;
        loginBackdrop.SetNeedsLayout();
    }

    private sealed class LayoutStack:UIStackView
    {
        public Action? LaidOut {get;set;}
        public override void LayoutSubviews(){base.LayoutSubviews();LaidOut?.Invoke();}
    }

    public override void ViewDidAppear(bool animated)
    {
        base.ViewDidAppear(animated);
        if(TryShowDiagnosticPreview())return;
#if DEBUG
        if(TryStartLiveDiagnosticLogin())return;
#endif
        // Diagnostic launches bypass remembered sign-in.
        if (!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--check-server-once"))
        {
            launchCheckStarted = true;
            CheckConnection(this, EventArgs.Empty);
            return;
        }
        if (!launchCheckStarted)
        {
            launchCheckStarted = true;
#if MACCATALYST
            AttachDesktopStart();
#else
            var saved = RememberedAccount.Read();
            if (saved != null)
            {
                SetRemember(true);
                username.Text = saved.Username;
                password.Text = saved.Password;
                TestSignIn(this, EventArgs.Empty);
            }
#endif
        }
    }

    private static UITextField AccountField(string placeholder, bool secure) => new()
    {
        Placeholder = placeholder,
        SecureTextEntry = secure,
        TextContentType = secure?UITextContentType.Password:UITextContentType.Username,
        Enabled = true,
        AutocorrectionType = UITextAutocorrectionType.No,
        AutocapitalizationType = UITextAutocapitalizationType.None,
        BorderStyle = UITextBorderStyle.RoundedRect,
        Font = EoTypography.Body(22),
        AccessibilityLabel = placeholder
    };

#if DEBUG
    private static async Task VerifyHudPreviewAsync(GameHudView preview)
    {
        try {NativeWorldImage.Verify();await preview.VerifyInteractionsAsync();}
        catch(Exception error){Console.WriteLine("HUD checks failed: "+error.Message);}
    }
#endif
    public void CancelConnection() { returnToCharacterSelection=false; EndBackgroundSessionAllowance();mapMusic?.Suspend();mapLoops?.Suspend();sceneSounds?.Stop();hud?.StopControls(); password.Text = string.Empty; connectionAttempts.Cancel(); }

    internal void SuspendPresentation()
    {
        sceneActive=false;
        BeginBackgroundSessionAllowance();
        sceneSounds?.Stop();mapMusic?.Suspend();mapLoops?.Suspend();
        hud?.StopControls();hud?.CancelItemChoices();hud?.DismissChatKeyboard();
        stopWorldIntent?.Invoke();
    }

    internal void ResumePresentation()
    {
        sceneActive=true;EndBackgroundSessionAllowance();backgroundSessionAllowanceRequested=false;mapMusic?.Resume();mapLoops?.Resume();
        resumeWorldPresentation?.Invoke();
    }

    private void ShowPendingSignIn(string message)
    {
        status.Hidden=detail.Hidden=false;
        status.Text="Signing in…";
        detail.Text=message;
        response.Text="Waiting for sign-in confirmation";
    }

    private void SetRemember(bool enabled)
    {
        rememberEnabled = enabled;
        remember.SetTitle(enabled ? "☑ Remember me" : "☐ Remember me", UIControlState.Normal);
        remember.AccessibilityValue = enabled ? "On" : "Off";
    }

    private void StyleLoginButton(UIButton button)
    {
        button.SetBackgroundImage(loginButtonArt,UIControlState.Normal);
        button.BackgroundColor=UIColor.Clear;button.Layer.CornerRadius=0;
        button.SetTitleColor(UIColor.FromRGB(255,235,185),UIControlState.Normal);
        button.ContentEdgeInsets=new UIEdgeInsets(0,10,0,10);
        EoTypography.StyleAction(button,16);
    }

    private void AddRoster(IEnumerable<RechargedCharacter> characters,Action<int> select,Action? openCreator=null,Action<int>? delete=null,Action? changePassword=null)
    {
        characterChoices.UserInteractionEnabled=true;
#if MACCATALYST
        foreach(var character in characters)
        {
            var card=new CharacterCard(character,desktopArt!,selectionArtwork!,()=>select(character.Id),delete is null?null:()=>delete(character.Id));
            card.HeightAnchor.ConstraintEqualTo(card.WidthAnchor,123.0f/276).Active=true;
            characterChoices.AddArrangedSubview(card);
        }
        var actions=new UIStackView{Axis=UILayoutConstraintAxis.Horizontal,Spacing=6,Distribution=UIStackViewDistribution.FillEqually};
        void AddAction(string label,int row,Action? action)
        {
            var button=new HudButton{AccessibilityLabel=label,Enabled=action is not null};
            desktopArt!.Button(button,14,row,120,40);
            if(action is not null)button.TouchUpInside+=(_,_)=>action();
            actions.AddArrangedSubview(button);
        }
        if(openCreator is not null || changePassword is not null)
            AddAction("Create character",0,characterChoices.ArrangedSubviews.Length<3?openCreator:null);
        if(changePassword is not null)AddAction("Password",3,changePassword);
        if(actions.ArrangedSubviews.Length>0)
        {
            actions.HeightAnchor.ConstraintEqualTo(40).Active=true;characterChoices.AddArrangedSubview(actions);
        }
        else actions.Dispose();
        if(characterChoices.ArrangedSubviews.Length==0)
            characterChoices.AddArrangedSubview(Label("No characters on this account.",UIFontTextStyle.Body));
        View?.SetNeedsLayout();
#else
        var roster=characters.ToArray();
        if(roster.Length>0)characterChoices.AddArrangedSubview(new CharacterCarousel(roster,desktopArt!,selectionArtwork!,select));
        else
        {
            var welcome=Label("Your adventure starts here.",UIFontTextStyle.Body);
            welcome.TextAlignment=UITextAlignment.Center;welcome.TextColor=UIColor.FromRGB(255,235,185);
            characterChoices.AddArrangedSubview(welcome);
        }
        if(roster.Length>=3)
        {
            var capacity=Label("3 of 3 slots used",UIFontTextStyle.Body);
            capacity.TextAlignment=UITextAlignment.Center;capacity.TextColor=UIColor.FromRGB(255,235,185);
            characterChoices.AddArrangedSubview(capacity);
        }
        if(openCreator is not null)
        {
            var create=new HudButton{AccessibilityLabel="Create character",AccessibilityIdentifier="create-character",Enabled=roster.Length<3};
            create.SetTitle(roster.Length==0?"Create your first character":"Create character",UIControlState.Normal);StyleLoginButton(create);
            create.HeightAnchor.ConstraintEqualTo(44).Active=true;
            create.TouchUpInside+=(_,_)=>openCreator();characterChoices.AddArrangedSubview(create);
        }

        var deleteAccount=new HudButton{AccessibilityIdentifier="delete-account"};
        deleteAccount.SetTitle("Delete account",UIControlState.Normal);
        StyleLoginButton(deleteAccount);
        deleteAccount.HeightAnchor.ConstraintEqualTo(44).Active=true;
        deleteAccount.TouchUpInside+=(_,_)=>ShowAccountDeletionRequest();
        characterChoices.AddArrangedSubview(deleteAccount);
#endif
    }
#if !MACCATALYST
    private void ShowAccountDeletionRequest()
    {
        if(PresentedViewController is not null)return;
        new PhoneConfirmation(null,"Delete account",
            "Request permanent removal of your game account and all its characters from Endless Online support. Use the email registered to your account, include your account name, and ask for account deletion. Keep your password and verification codes private.",
            "Open request form",()=>UIApplication.SharedApplication.OpenUrl(
                new NSUrl("https://www.endless-online.com/contact.html"),new UIApplicationOpenUrlOptions(),null),
            ()=>{}).Open(this);
    }
#endif

    private void ClearCharacterChoices()
    {
        foreach (var view in characterChoices.ArrangedSubviews)
        {
            characterChoices.RemoveArrangedSubview(view);
            view.RemoveFromSuperview();
            view.Dispose();
        }
    }

    private static UIFont PreferredFont(UIFontTextStyle style) =>
        EoTypography.Body(16.5f);

    private static UILabel Label(string text, UIFontTextStyle style) => new()
    {
        Text = text, Font = PreferredFont(style),
        Lines = 0, AdjustsFontForContentSizeCategory = true
    };
}
