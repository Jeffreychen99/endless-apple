#if MACCATALYST
using UIKit;
using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
#if DEBUG
    internal void CaptureDesktopPreview(string filename)
    {
        if(Window is not {} window)throw new InvalidOperationException("Offline preview has no window.");
        window.LayoutIfNeeded();
        using var renderer=new UIGraphicsImageRenderer(window.Bounds.Size);
        using var image=renderer.CreateImage(_=>window.DrawViewHierarchy(window.Bounds,true));
        using var png=image.AsPNG();
        using var path=Foundation.NSUrl.FromFilename(Path.Combine(Path.GetTempPath(),filename+".png"));
        if(png?.Save(path,true)!=true)throw new IOException("Offline preview capture failed.");
        Console.WriteLine($"Offline preview capture: {path.Path}");
    }
    internal void PreviewPlayerLists(bool partyMode)
    {
        if(partyMode)
        {
            players.UpdateParty(new WorldParty([
                new(0,1,"Adventurer"){IsLeader=true,Level=29,MapId=392,HealthPercent=100,ManaPercent=65},
                new(1,2,"Ranger"){Level=24,MapId=391,HealthPercent=37,ManaPercent=80},
                new(2,3,"Cleric"){Level=31,MapId=15,HealthPercent=72,ManaPercent=50}
            ]),true,null);
            players.SetPartyMode();
        }
        else
        {
            players.SetMode(true);
            players.UpdateOnline(new WorldOnlinePlayers([
                new("Adventurer","Explorer",0,1,"SUN"),
                new("Ranger","Forest guardian",0,4,"MOON"),
                new("Cleric","",0,2,"SUN"),
                new("Traveler","Collector",0,3,"")
            ]),false,null);
        }
        SelectDesktopPlayers();
        CaptureDesktopPreview(partyMode?"eo-party-roster-offline":"eo-online-roster-offline");
    }
#endif
    private void SaveDesktopScreenshot()
    {
        if(Window is null || Bounds.IsEmpty)return;
        try
        {
            var directory=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),"Endless Online");
            Directory.CreateDirectory(directory);
            var filename=$"Endless-{DateTime.Now:yyyyMMdd-HHmmss-fff}.png";
            using var renderer=new UIGraphicsImageRenderer(Bounds.Size);
            using var screenshot=renderer.CreateImage(_=>DrawViewHierarchy(Bounds,true));
            using var data=screenshot.AsPNG()??throw new IOException("The game window could not be captured.");
            using var destination=Foundation.NSUrl.FromFilename(Path.Combine(directory,filename));
            if(!data.Save(destination,true))throw new IOException("Could not write the image.");
            UpdateWorldMessage($"Screenshot saved to Pictures/Endless Online/{filename}");
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException)
        {UpdateWorldMessage(e.Message,true);}
    }
}
#endif
