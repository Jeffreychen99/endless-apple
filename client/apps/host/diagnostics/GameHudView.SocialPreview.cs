#if DEBUG && MACCATALYST
using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    internal void ShowGuildRosterPreview()
    {
        SelectDesktopPlayers();players.SetMode(true);players.UpdateRosterContext("Adventurer",["Visitor"],"SUN");
        var members=new WorldOnlinePlayers([
            new("Visitor","Scout",0,1,"SUN"),new("Marin","Navigator",0,2,"SUN"),
            new("Faraway","",0,2,"MOON"),new("Traveler","",0,1,"")
        ]);
        UpdateOnlinePlayers(members,false,null);
        players.SelectRosterFilter(OnlineRosterFilter.Guild);
        players.VerifyGuildRoster("Marin","Visitor");
        UpdateOnlinePlayers(new(members.Entries.Select(p=>p.Name switch
        {
            "Visitor"=>p with {Guild=""},"Traveler"=>p with {Guild="SUN"},_=>p
        }).ToArray()),false,null);
        players.VerifyGuildRoster("Marin","Traveler");
    }

    internal async void ShowDesktopSocialPreview()
    {
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        var sample=string.Join(';',Enumerable.Range(1,100).Select(n=>$"Friend{n:000}"))+";";
        session.Decode(RechargedSession.Transform([231,48,..System.Text.Encoding.ASCII.GetBytes(sample)],6,true));
        session.Decode(RechargedSession.Transform([232,48,.."Visitor;"u8.ToArray()],6,true));
        OpenDesktopSocial();social!.Directory=session.SocialDirectory;social.Update(true);
        await social.VerifyPreview();
    }
}
#endif
