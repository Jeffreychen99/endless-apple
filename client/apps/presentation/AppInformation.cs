using Foundation;
using UIKit;
namespace Endless.Apple.iOS;

internal static class AppInformation
{
    internal static void Show(ServerInformationView view)
    {
        var parts=new List<string>{"On this device\nRemembered sign-in details are optional and stored in the device Keychain. Audio preferences and quick-cast choices are saved locally.\n\nOnline play\nSign-in, character actions and chat are sent to the game service. A random installation identifier is sent when connecting. Removing the app does not delete your game account. These local facts do not describe the service operator's retention policy."};
#if MACCATALYST
        parts.Add("Local chat transcript\nWhen enabled in More, the app saves new chat lines, including whispers, on this Mac. This setting starts off. Turning it off leaves the existing file in place. File: "+DesktopChatTranscript.DefaultPath);
#else
        parts.Insert(0,"Game credits\nThis iOS client is maintained by an independent developer and has no affiliation with the Endless Online team. Credit for the original game goes to Vult-r, Aengie, Amanda panda, DwD chaos, Sakura, and all contributors listed on the Endless Online website. Tap View Credits on the sign-in screen to open the official credits.");
#endif
        foreach(var (file,title) in new[]{("Acknowledgments/EndlessClient-MIT.txt","EndlessClient — MIT"),("Acknowledgments/eo-protocol-MIT.txt","eo-protocol — MIT"),("Fonts/CarterOne-OFL.txt","Carter One — OFL"),("Fonts/HandPainted-OFL.txt","Hand-painted pixel font — OFL"),("Assets/Audio/GeneralUser-GS-LICENSE.txt","GeneralUser GS")})
        {
            var path=Path.Combine(NSBundle.MainBundle.ResourcePath??NSBundle.MainBundle.BundlePath,file);
            parts.Add(title+"\n"+(File.Exists(path)?File.ReadAllText(path):"License text unavailable in this build."));
        }
        var publisher=NSBundle.MainBundle.ObjectForInfoDictionary("EOPublisherName")?.ToString();
        var support=NSBundle.MainBundle.ObjectForInfoDictionary("EOSupportEmail")?.ToString();
        if(!string.IsNullOrWhiteSpace(publisher))parts.Insert(0,"Publisher: "+publisher);
        if(!string.IsNullOrWhiteSpace(support))parts.Insert(0,"Support: "+support);
        var policy=NSBundle.MainBundle.ObjectForInfoDictionary("EOPrivacyPolicyURL")?.ToString();
        var valid=Uri.TryCreate(policy,UriKind.Absolute,out var uri) && uri.Scheme==Uri.UriSchemeHttps && !string.IsNullOrWhiteSpace(uri.Host) && string.IsNullOrEmpty(uri.UserInfo);
        view.Show("Privacy & licenses",string.Join("\n\n",parts),valid?"Privacy policy":null,valid?()=>UIApplication.SharedApplication.OpenUrl(new NSUrl(policy!),new UIApplicationOpenUrlOptions(),null):null);
    }
}
