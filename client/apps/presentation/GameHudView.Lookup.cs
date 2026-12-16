using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private WorldLookupView lookupView=null!;
    private NpcCatalog lookupNpcs=null!;
    internal SkillCatalog LookupSkills=>skills.Catalog;
    internal ItemCatalog LookupItems=>itemCatalog;
    internal NpcCatalog LookupNpcs=>lookupNpcs;
    private int? lookupWaitingId;
    private WorldItemLookupReply? shownLookup;
    public Func<int,bool>? ItemLookupRequested {get;set;}
    public Func<string>? RangeRequested {get;set;}
    private void SetupLookup(string root)
    {
        lookupNpcs=NpcCatalog.Load(root);lookupView=new(worldChoiceWood,worldChoiceButton);AddSubview(lookupView);
        lookupView.Closed+=()=>lookupWaitingId=null;
    }
    private void LookupItem(int id)
    {
        if(ItemLookupRequested?.Invoke(id)!=true){lookupView.SetText("Item lookup is unavailable or another request is still pending.");return;}
        lookupWaitingId=id;shownLookup=null;lookupView.SetText("Loading server details…");
    }
    public bool HandleLookupCommand(WorldChatSubmission value)
    {
        var text=value.Message.Trim();var parts=text.Split(' ',2,StringSplitOptions.RemoveEmptyEntries);
        if(parts.Length==0)return false;
#if MACCATALYST
        if(value.Channel!=WorldChatChannel.Local || WorldChat.DesktopLocalCommand(text) is not {} command)return false;
        if(command is "#npc" or "#shop" or "#craft")
        {OpenReference(command=="#npc"?ReferenceKind.Npc:ReferenceKind.Shop,parts.Length==2?parts[1]:"");return true;}
        if(command=="#find")
        {
            var name=parts.Length==2?parts[1].Trim():"";
            if(!RechargedWorldState.ValidPresenceName(name))UpdateWorldMessage("Use #find followed by a character name.");
            else if(desktopSocialWorld?.RequestPlayerPresence(name)!=true)UpdateWorldMessage("Player lookup unavailable right now.");
            return true;
        }
        if(command=="#mute")
        {
            if(desktopSocialWorld is {} state && state.ToggleDesktopChatMute())WorldSocialBindings.UpdateChat(state,this);
            return true;
        }
        if(command=="#locker"){OpenRemoteBank();return true;}
        if(command=="#server")
        {
            DesktopInformation("Connected to",DesktopServerAddress is {} server?$"Connected to {server}":"No connected server.");return true;
        }
        if(command=="#readme"){ShowReadme();return true;}
        if(command is "#loc" or "#location")
        {
            if(desktopSocialWorld is {Entered:true,TransitionPending:false,Player:{} player} state)
                DesktopInformation("Location", $"{ClientAssets.For(desktopAssetRoot).MapName(state.CurrentMapId) ?? "Map"} " +
                    $"(ID {state.CurrentMapId}) · X {player.X} · Y {player.Y}");
            else UpdateWorldMessage("Waiting for your current location.");
            return true;
        }
        if(command=="#weather")
        {
            if(desktopSocialWorld is {} state)
            {
                var weather=state.Weather;
                DesktopInformation($"{currentPlayer?.Name}’s Weather",$"{(weather.Active?"ACTIVE":"UNACTIVE")}, Type: {weather.Kind}, lvl: {weather.Level}");
            }
            return true;
        }
        if(command=="#warmth"){ShowWarmth();return true;}
        if(command is "#guide" or "#g")
        {
            if(desktopSocialWorld?.RequestGuideOffice()!=true)UpdateWorldMessage("Guide management unavailable.");return true;
        }
        if(command is "#spawn" or "#spawnpoint" or "#kills" or "#rep" or "#stats" or "#st" or "#score" or "#here" or "#chan" or "#ch" or "#pc")
        {
            var kind=command switch{"#here" or "#chan" or "#ch" or "#pc"=>CharacterInquiry.MapLocation,"#score"=>CharacterInquiry.Score,"#stats" or "#st"=>CharacterInquiry.ClassProgress,"#kills"=>CharacterInquiry.Kills,"#rep"=>CharacterInquiry.Reputation,_=>CharacterInquiry.Spawn};
            if(desktopSocialWorld?.RequestCharacterInquiry(kind)!=true)UpdateWorldMessage("This command requires an active world session.");
            return true;
        }
        if(command=="#clearsoc"){OpenDesktopSocial();social?.ReviewClear();return true;}
        if(command=="#expsoc"){OpenDesktopSocial();social?.ExportLists();return true;}
        if(command=="#impsoc"){OpenDesktopSocial();social?.ChooseImportFile();return true;}
        if(command=="#ping")
        {
            UpdateWorldMessage(desktopSocialWorld?.RequestDesktopPing()??"Ping requires an active world session.",true);
            return true;
        }
        if(command=="#usage")
        {
            var message=desktopSocialWorld?.PlayTimeMinutes is {} minutes
                ?$"Your current usage: {minutes/60}h {minutes%60}m":"Play time is unavailable for this session.";
            UpdateWorldMessage(message,true);return true;
        }
        if(command=="#engine")
        {
            UpdateWorldMessage($"Endless Online {ServerProfile.Official.Version} · Apple silicon Mac · Software renderer",true);
            return true;
        }
#endif
        if(parts[0].Equals("#bank",StringComparison.OrdinalIgnoreCase)){OpenRemoteBank();return true;}
        if(!parts[0].Equals("#item",StringComparison.OrdinalIgnoreCase) && !parts[0].Equals("#range",StringComparison.OrdinalIgnoreCase))return false;
        OpenLookup(parts[0].Equals("#range",StringComparison.OrdinalIgnoreCase),parts.Length==2?parts[1]:"");return true;
    }
    private void OpenLookup(bool range,string query="")
    {
#if MACCATALYST
        referenceKind=null;
#endif
        DismissChatKeyboard();StopControls();TransferOpened?.Invoke();CancelItemChoices();lookupWaitingId=null;
        if(range)
        {lookupView.Show("Range","",false,_=>lookupView.SetText(RangeRequested?.Invoke()??"World unavailable."));lookupView.SetText(RangeRequested?.Invoke()??"World unavailable.");}
        else
        {
            void Search(string query)
            {
                lookupWaitingId=null;var matches=WorldLookupText.Search(itemCatalog,query);
                if(matches.Count==0)lookupView.SetText("No matching item. Try another name or ID.");
                else if(matches.Count==1)LookupItem(matches[0].Id);
                else lookupView.SetChoices(matches);
            }
            lookupView.Show("Item lookup",query,true,Search,LookupItem);if(query.Length>0)Search(query);
        }
        BringSubviewToFront(lookupView);
    }
    public void UpdateItemLookup(WorldItemLookupReply? reply,bool pending,string? status)
    {
        if(lookupView.Hidden || lookupWaitingId is not {} id)return;
        if(reply is not null && reply.ItemId==id && !ReferenceEquals(shownLookup,reply))
        {shownLookup=reply;lookupView.SetText(WorldLookupText.Item(reply,itemCatalog,lookupNpcs));}
        else if(!pending && status is not null)lookupView.SetText(status);
    }
}
