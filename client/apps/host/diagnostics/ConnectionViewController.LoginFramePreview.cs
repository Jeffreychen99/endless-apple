#if DEBUG && MACCATALYST
using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;
public sealed partial class ConnectionViewController
{
    private async void CheckMusicRecovery()
    {
        try
        {
            if(!AudioSettings.MusicEnabled || AudioSettings.MusicVolume<=0)
                throw new InvalidOperationException("Music preferences are muted; test did not change them.");
            var root=ClientBundle.WorldAssets;
            var map=WorldMapCache.LoadBundled(root,15); // Actual Aeven map: track 8 with the corrected header offsets.
            using var music=new MapMusicPlayer(root);music.Update(map);
            await System.Threading.Tasks.Task.Delay(2000);
            if(!music.Advancing)throw new InvalidOperationException($"Baseline MIDI did not advance: track={map.MusicId}, control={map.MusicControl}, started={music.Started}.");
            var started=music.Started;
            music.HandleInterruption(true,false);
            music.HandleInterruption(false,false);
            await System.Threading.Tasks.Task.Delay(100);
            if(music.Advancing || music.Started!=started)throw new InvalidOperationException("Non-resumable interruption restarted music.");
            music.HandleInterruption(false,true);
            await System.Threading.Tasks.Task.Delay(2000);
            if(!music.Advancing || music.Started!=started+1)throw new InvalidOperationException("Resumable interruption failed to restart MIDI.");
            music.Suspend();music.HandleInterruption(true,false);music.HandleInterruption(false,true);
            if(music.Advancing)throw new InvalidOperationException("Music restarted in background.");
            music.Resume();await System.Threading.Tasks.Task.Delay(2000);
            if(!music.Advancing)throw new InvalidOperationException("Foreground music failed to advance.");
            Console.WriteLine("MUSIC_RECOVERY_CHECK_PASSED");Environment.Exit(0);
        }
        catch(Exception error){Console.WriteLine("MUSIC_RECOVERY_CHECK_FAILED: "+error.Message);Environment.Exit(1);}
    }
    private void ShowHudCapPreview(bool redesign=false)
    {
        var root=ClientBundle.WorldAssets;
        var canvas=new UIView(new CGRect(0,0,redesign?806:1183,230)){BackgroundColor=UIColor.FromRGB(30,28,22)};
        View!.AddSubview(canvas);
        using var board=new DesktopLoginArt(root,"classic").WoodBoard();
        var insets=redesign?new[]{59,59}:new[]{0,20,59};
        for(var i=0;i<insets.Length;i++)
        {
            var phoneWidth=redesign?393:new[]{320,393,430}[i];
            var screenX=redesign?i*413:new[]{0,340,753}[i];
            var screen=new UIView(new CGRect(screenX,0,phoneWidth,230));canvas.AddSubview(screen);
            screen.AddSubview(new UIImageView(board){Frame=screen.Bounds});
            var top=insets[i]+14;
            var frame=new DesktopWoodFrame(root,"classic"){Frame=screen.Bounds,RoundedTop=false,CornerWidth=64,
                TopInset=8,TopTimberHeight=top-8,BlackOutlines=true,HorizontalSeams=[top+52]};
            var statusInset=16;
            var statusWidth=phoneWidth-2*statusInset;
            var statusSource=ClientAssets.For(root).Archive("gfx/gfx002.egf").Bitmap(58);
            for(var meter=0;meter<4;meter++)
            {
                var statusImage=DesktopHudArt.Crop(statusSource,meter*110,0,107,13,false);
                var columnWidth=(statusWidth-66)/2.0;
                var meterFrame=new CGRect(statusInset+(meter%2)*(columnWidth+12),top-3+(meter/2)*25,columnWidth,22);
                if(!redesign || i==1)
                {
                    var cell=new PhoneStatusMeter(
                        PhoneHudArtwork.StatusIcon(root,meter),
                        PhoneHudArtwork.StatusTile(root,meter,false),
                        PhoneHudArtwork.StatusTile(root,meter,true),repeats:meter!=2){Frame=meterFrame};
                    screen.AddSubview(cell);cell.LayoutIfNeeded();
                    var builds=cell.GeometryBuilds;
                    for(var repeat=0;repeat<20;repeat++){cell.SetNeedsLayout();cell.LayoutIfNeeded();}
                    if(cell.GeometryBuilds!=builds)throw new InvalidOperationException("Unchanged meter rebuilt geometry.");
                    if(cell.TrackWidth<=0)throw new InvalidOperationException("Status track has no fill area.");
                    foreach(var value in new[]{0.0,.5,1.0})
                    {
                        cell.Fraction=value;
                        if(Math.Abs((double)cell.FillWidth-(double)cell.TrackWidth*value)>.01)
                            throw new InvalidOperationException("Status fill geometry mismatch.");
                    }
                    cell.Fraction=new[]{.76,.61,.9,.38}[meter];
                }
                else
                {
                    screen.AddSubview(new UIImageView(statusImage){Frame=meterFrame});
                    if(redesign)
                    {
                        var fraction=new[]{.76,.61,.9,.38}[meter];
                        var clip=new UIView(new CGRect(meterFrame.X,meterFrame.Y,meterFrame.Width*(.18+.82*fraction),meterFrame.Height)){ClipsToBounds=true};
                        clip.AddSubview(new UIImageView(DesktopHudArt.Crop(statusSource,meter*110,14,107,13,false)){Frame=new CGRect(0,0,meterFrame.Width,meterFrame.Height)});screen.AddSubview(clip);
                    }
                }
            }
            screen.AddSubview(new UIView(new CGRect(7,top+58,phoneWidth-14,240)){BackgroundColor=UIColor.FromRGB(47,70,38)});
            screen.AddSubview(frame);
            using var rail=DesktopHudArt.Crop(ClientAssets.For(root).Archive("classic/gfx002.egf").Bitmap(1),100,0,440,8,false);
            var divider=new UIImageView(rail.CreateResizableImage(UIEdgeInsets.Zero,UIImageResizingMode.Tile)){Frame=new CGRect(10,top+49,phoneWidth-20,8)};
            divider.Layer.BorderWidth=.5f;divider.Layer.BorderColor=UIColor.FromRGB(47,31,15).CGColor;screen.AddSubview(divider);
            var exit=new HudButton{Frame=new CGRect(statusInset+statusWidth-44,top-1.5,44,44)};
            exit.SetBackgroundImage(new DesktopLoginArt(root,"classic").BlankPlaque(control:true),UIControlState.Normal);
            EoTypography.StyleAction(exit,16.5f);exit.SetImage(PhoneHudArtwork.ReturnArrow(),UIControlState.Normal);exit.ImageView!.ContentMode=UIViewContentMode.Center;exit.SetTitleColor(UIColor.FromRGB(245,226,177),UIControlState.Normal);screen.AddSubview(exit);

            screen.AddSubview(new UILabel{Frame=new CGRect(24,top+85,345,28),Text=redesign?(i==0?"Current framing":"Implemented framing"):$"{phoneWidth}pt · safe top {insets[i]}",TextColor=UIColor.White,Font=EoTypography.Body(14)});
            frame.SetNeedsLayout();frame.LayoutIfNeeded();
        }
        using var format=new UIGraphicsImageRendererFormat{Scale=2,Opaque=true};
        using var renderer=new UIGraphicsImageRenderer(canvas.Bounds.Size,format);
        using var image=renderer.CreateImage(context=>canvas.Layer.RenderInContext(context.CGContext));
        using var png=image.AsPNG();File.WriteAllBytes(redesign?"/tmp/eo-status-redesign.png":"/tmp/eo-hud-cap.png",png!.ToArray());
        Console.WriteLine("HUD_CAP_PREVIEW_SAVED");Environment.Exit(0);
    }
    private void ShowLoginFramePreview()
    {
        foreach(var child in View!.Subviews)child.RemoveFromSuperview();
        var root=ClientBundle.WorldAssets;var art=new DesktopLoginArt(root,"classic");
        using var panel=art.CleanPanel();using var plaque=art.BlankPlaque();
        // Exercise the real background view in Auto Layout; a 512px source must
        // not inflate a three-row credential form.
        using(var form=new UIStackView{Axis=UILayoutConstraintAxis.Vertical,Spacing=10,
            LayoutMarginsRelativeArrangement=true,LayoutMargins=new UIEdgeInsets(20,22,16,22)})
        {
            var background=new FormPanelBackground(panel){TranslatesAutoresizingMaskIntoConstraints=false};
            form.InsertSubview(background,0);
            NSLayoutConstraint.ActivateConstraints([background.TopAnchor.ConstraintEqualTo(form.TopAnchor),background.BottomAnchor.ConstraintEqualTo(form.BottomAnchor),background.LeadingAnchor.ConstraintEqualTo(form.LeadingAnchor),background.TrailingAnchor.ConstraintEqualTo(form.TrailingAnchor)]);
            for(var row=0;row<3;row++){var control=new UIView();control.HeightAnchor.ConstraintEqualTo(44).Active=true;form.AddArrangedSubview(control);}
            var size=form.SystemLayoutSizeFittingSize(new CGSize(345,0),1000,50);
            if(Math.Abs(size.Height-188)>1)throw new InvalidOperationException($"Credential panel expanded to {size.Height}.");
            Console.WriteLine($"LOGIN_PANEL_FITTING_HEIGHT={size.Height}");
        }
        var canvas=new UIView(new CGRect(0,0,806,852)){BackgroundColor=UIColor.FromRGB(44,34,23)};View.AddSubview(canvas);
        for(var i=0;i<2;i++)
        {
            var screen=new UIView(new CGRect(i*413,0,393,852));canvas.AddSubview(screen);
            var backdrop=new DesktopLoginBackdrop(root,"classic",phoneLayout:true){Frame=screen.Bounds,SelectionMode=i==1,ArtworkTop=480};screen.AddSubview(backdrop);
            void Button(string text,CGRect frame)
            {
                var button=new HudButton{Frame=frame};button.SetBackgroundImage(plaque,UIControlState.Normal);
                EoTypography.StyleAction(button,17);button.SetTitle(text,UIControlState.Normal);screen.AddSubview(button);
            }
            if(i==0)
            {
                screen.AddSubview(new UIImageView(panel){Frame=new CGRect(24,190,345,180)});
                foreach(var (caption,y) in new[]{("Account",210),("Password",262)})
                    screen.AddSubview(new UILabel{Text=caption,Font=EoTypography.Body(17),TextColor=UIColor.FromRGB(245,225,178),BackgroundColor=UIColor.FromRGB(49,38,22),Frame=new CGRect(44,y,305,44)});
                Button("Connect",new CGRect(223,314,126,44));Button("Create Account",new CGRect(24,386,166,44));
                Button("Forgot Password",new CGRect(202,386,167,44));Button("View Credits",new CGRect(24,442,193,44));
            }
            else
            {
                var actor=new WorldActor(1,"Traveler",0,0,0,1,0,1,1,0,0,new int[9]);
                screen.AddSubview(new CharacterCard(new RechargedCharacter(1,"Traveler"){Level=12,Appearance=actor},art,new WorldArtwork(root),()=>{},verticalPadding:8){Frame=new CGRect(24,195,345,174)});
                Button("Create Character",new CGRect(24,382,345,44));Button("Logout",new CGRect(24,438,166,44));
            }
        }
        void Layout(UIView view){view.SetNeedsLayout();view.LayoutIfNeeded();foreach(var child in view.Subviews)Layout(child);}
        Layout(canvas);
        using var format=new UIGraphicsImageRendererFormat{Scale=2,Opaque=true};
        using var renderer=new UIGraphicsImageRenderer(canvas.Bounds.Size,format);
        using var image=renderer.CreateImage(context=>canvas.Layer.RenderInContext(context.CGContext));
        using var png=image.AsPNG();File.WriteAllBytes("/tmp/eo-login-selection-frame.png",png!.ToArray());
        Console.WriteLine("LOGIN_FRAME_PREVIEW_SAVED");Environment.Exit(0);
    }
}
#endif
