#if MACCATALYST
using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    internal void ShowDropHistory(WorldDropHistory history)
    {
        string map=ClientAssets.For(desktopAssetRoot).MapName(history.MapId)??$"Map {history.MapId}";
        string Age(int total)
        {
            var age=TimeSpan.FromMinutes(total);
            return age.Days>0?$"{age.Days}d {age.Hours:00}h {age.Minutes:00}m":age.Hours>0?$"{age.Hours}h {age.Minutes:00}m":$"{age.Minutes}m";
        }
        serverInformation.Show($"Drop history · {map}",history.Entries.Count==0?"No recorded drops.":
            string.Join("\n",history.Entries.Select(row=>$"{itemCatalog.Find(row.ItemId)?.Name??$"Item {row.ItemId}"} · {Age(row.MinutesAgo)} ago")));
        StopControls();BringSubviewToFront(serverInformation);
    }
    private ReferenceKind? referenceKind;
    private ReferenceResult? displayedReference;
    private int referenceNpc;
    private bool referenceWaiting;
    private string? referenceStatus;
    private void OpenReference(ReferenceKind kind,string input)
    {
        DismissChatKeyboard();StopControls();TransferOpened?.Invoke();CancelItemChoices();
        lookupWaitingId=null;referenceWaiting=false;referenceKind=kind;displayedReference=null;referenceStatus=null;
        void Search(string text)
        {
            if(desktopSocialWorld is not {} world)return;
            referenceWaiting=false;
            string query=text.Trim();referenceNpc=0;
            bool sent;
            if(kind==ReferenceKind.Npc)
            {
                if(!int.TryParse(query,out referenceNpc))
                {
                    if(query.Length<3){lookupView.SetText("Enter an NPC name or ID.");return;}
                    var ids=Enumerable.Range(1,lookupNpcs.Count);
                    referenceNpc=ids.FirstOrDefault(i=>string.Equals(lookupNpcs.Name(i),query,StringComparison.OrdinalIgnoreCase));
                    if(referenceNpc==0)referenceNpc=ids.FirstOrDefault(i=>lookupNpcs.Name(i)?.Contains(query,StringComparison.OrdinalIgnoreCase)==true);
                }
                if(string.IsNullOrWhiteSpace(lookupNpcs.Name(referenceNpc))){lookupView.SetText("No matching NPC.");return;}
                sent=world.RequestNpcLookup(referenceNpc);
            }
            else sent=world.RequestShopLookup(query);
            if(!sent){lookupView.SetText(world.ItemLookupStatus??"Lookup unavailable or another request is pending.");return;}
            referenceWaiting=true;displayedReference=null;referenceStatus=null;
            lookupView.SetText(kind==ReferenceKind.Npc?$"{NpcSummary(referenceNpc)}\nLoading server details…":"Loading shop details…");
        }
        string hint=kind==ReferenceKind.Npc?"NPC name or ID":"Shop name";
        lookupView.Show(kind==ReferenceKind.Npc?"NPC lookup":"Shop and crafting lookup",input,true,Search,placeholder:hint);
        lookupView.SetText(hint);BringSubviewToFront(lookupView);
        if(input.Length>0)Search(input);
    }
    private string NpcSummary(int id)
    {
        var stats=lookupNpcs.ReferenceStats(id);int? type=lookupNpcs.Type(id);
        var lines=new List<string>{lookupNpcs.Name(id)??$"NPC {id}"};
        if(stats is {Level:>0})lines.Add($"Level {stats.Level}");
        lines.Add(type switch{0=>"Friendly",1=>"Passive",2=>"Aggressive",5=>"Crafting",6=>"Shopkeeper",15=>"Quest NPC",20=>"Transport",_=>"Other"});
        if(lookupNpcs.HasSleepingPose(id))lines.Add("Sleepy");
        if(stats is {Undead:true})lines.Add("Undead");
        if(stats is not null && type is >=1 and <5)
        {
            lines.Add($"XP {stats.Experience:N0} · HP {stats.Hp:N0} · TP {stats.Tp:N0}");
            lines.Add($"Damage {stats.MinDamage:N0}–{stats.MaxDamage:N0}");
            if(stats.Armor>0)lines.Add($"Armor {stats.Armor:N0}");
            if(stats.HitRate>0)lines.Add($"Hitrate {stats.HitRate:N0}");
            if(stats.Evade>0)lines.Add($"Evade {stats.Evade:N0}");
        }
        return string.Join("\n",lines);
    }
    internal void UpdateReference(RechargedWorldState state)
    {
        if(!referenceWaiting || lookupView.Hidden || referenceKind is null)return;
        if(state.ReferenceLookupReply is {} reply && reply.Kind==referenceKind && !ReferenceEquals(reply,displayedReference) &&
            (reply.Kind!=ReferenceKind.Npc || reply.NpcId==referenceNpc))
        {
            referenceWaiting=false;displayedReference=reply;
            string Item(int id)=>itemCatalog.Find(id)?.Name??$"Item {id}";
            var lines=new List<string>();
            if(reply.Kind==ReferenceKind.Npc)
            {
                lines.Add(NpcSummary(referenceNpc));
                lines.AddRange(reply.Drops.Select(i=>$"Drop: {Item(i.ItemId)} · {i.Value/100.0:g}%"));
                lines.AddRange(reply.Shared.Select(i=>$"Shared: {Item(i.ItemId)} · {i.Value/100.0:g}%"));
                if(reply.Maps+reply.Spots>0)
                {
                    lines.Add($"Spawns: {reply.Spots} spots across {reply.Maps} maps");
                    lines.Add(reply.Respawn switch{0=>"Respawn: varies",<5=>"Respawn: instant",_=>$"Respawn: {reply.Respawn} seconds"});
                }
            }
            else
            {
                lines.Add(reply.Shop);
                lines.AddRange(reply.Locations.Select(l=>$"{l.NpcName} · {(l.MapName.Length==0?$"Map {l.Map}":l.MapName)} ({l.X}, {l.Y})"));
                lines.AddRange(reply.Goods.Select(i=>$"Buy: {Item(i.ItemId)} · {i.Value:N0}"));
                lines.AddRange(reply.Crafts.Select(i=>$"Craft: {Item(i)}"));
            }
            lookupView.SetText(string.Join("\n",lines));
        }
        else if(!state.ItemLookupPending && state.ItemLookupStatus is {} issue && issue!=referenceStatus)
        {referenceStatus=issue;lookupView.SetText(issue);}
    }
}
#endif
