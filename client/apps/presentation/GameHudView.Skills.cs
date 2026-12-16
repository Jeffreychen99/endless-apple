using UIKit;
using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private SkillsView skills=null!;
    public void RestoreQuickCast(string server,int characterId)=>skills.RestoreQuickCast(server,characterId);
    private UIImage? quickCastPlaceholder;
    public Func<int,string?>? SkillUnavailableReason {get=>skills.UnavailableReason;set=>skills.UnavailableReason=value;}
    public Func<int,int>? SkillCooldownRemainingMilliseconds {get=>skills.CooldownRemainingMilliseconds;set=>skills.CooldownRemainingMilliseconds=value;}
    private int? unavailableQuickCastSlot;
    private void RefreshQuickCast()
    {
        for(var slot=0;slot<quickCasts.Length;slot++)
        {
#if MACCATALYST
            if(skills.DesktopItem(slot) is {} item)
            {
                var count=currentInventory?.Entries.FirstOrDefault(e=>e.Descriptor==item)?.Amount??0;
                var name=itemCatalog.Find(item.ItemId)?.Name??"Item";
                quickCasts[slot].Present(desktopItemArt?.Get(item.ItemId),$"{SkillsView.SlotLabel(slot)}: {name}",$"{count} in bag",!sceneLocked,count>0,0);
                continue;
            }
#endif
            var state=skills.QuickCastAt(slot);var data=state.Id is {} spell?skills.Catalog.Find(spell):null;
            quickCasts[slot].Present(data is null?quickCastPlaceholder:skills.Icon(data.Icon)??quickCastPlaceholder,
                state.Id is null?$"Assign spell slot {slot+1}":$"Spell slot {slot+1}: {data?.Name??"spell"}",state.Status,!sceneLocked,state.Ready,state.Remaining,state.Id is {} id?skills.ResourceRestriction?.Invoke(id):null,state.Id is not null,state.RemainingMilliseconds,state.DurationMilliseconds);
            if(unavailableQuickCastSlot==slot && (state.Id is null || state.Ready))
            {unavailableQuickCastSlot=null;SetWorldNotice(null,NoticeSource.SkillAvailability);}
        }
    }
    private void QuickCast(int slot)
    {
        if(sceneLocked)return;
#if MACCATALYST
        if(skills.DesktopItem(slot) is {} item)
        {
            if(currentInventory?.Entries.Any(e=>e.Descriptor==item && e.Amount>0)==true)
            {
                ShowHotkeyNotice(desktopItemArt?.Get(item.ItemId),ItemName(item.ItemId));
                ActivateInventoryItem(item);
            }
            else UpdateWorldMessage("That item is no longer in your bag.");
            return;
        }
#endif
        var state=skills.QuickCastAt(slot);
        if(state.Id is not {} id){ShowSkills();return;}
        if(!state.Ready){unavailableQuickCastSlot=slot;SetWorldNotice(state.Status,NoticeSource.SkillAvailability,repeat:true);return;}
        unavailableQuickCastSlot=null;SetWorldNotice(null,NoticeSource.SkillAvailability);
#if MACCATALYST
        if(skills.Catalog.Find(id) is {} spell)ShowHotkeyNotice(skills.Icon(spell.Icon),spell.Name);
#endif
        if(SkillDefinition(id)?.Mode==WorldSkillUseMode.Dash)
        {StopAttack();UseSkill(id);return;}
        DismissChatKeyboard();StopControls();expanded=false;RefreshPanel();UseSkill(id);
    }
    private sealed record ActorSkillTarget(WorldPlayerSkillTarget? Player,WorldNpcSkillTarget? Npc)
    {
        public string Key=>Player is {} player?$"{player.PlayerId}":$"npc-{Npc!.NpcId}";
        public string Name=>Player?.Name??$"{Npc!.Name} ({Npc.X}, {Npc.Y})";
    }
    private SkillTargetView<ActorSkillTarget> playerSkillTargets=null!;
    private SkillTargetView<WorldNpcSkillTarget> npcSkillTargets=null!;
    private int selectingNpcSkill;
    public Func<int,IReadOnlyList<WorldNpcSkillTarget>>? ChooseNpcSkillTargets {get;set;}
    public Func<int,WorldNpcSkillTarget,bool>? CanUseNpcSkill {get;set;}
    public event Action<int,WorldNpcSkillTarget>? NpcSkillRequested;
    private int selectingPlayerSkill;
    private Func<int,bool>? skillCanUse;
    public Func<int,IReadOnlyList<WorldPlayerSkillTarget>>? ChoosePlayerSkillTargets {get;set;}
    public Func<int,WorldPlayerSkillTarget,bool>? CanUsePlayerSkill {get;set;}
    public event Action<int,WorldPlayerSkillTarget>? PlayerSkillRequested;
    internal int? SkillChantPreparation(int id)=>skills.Catalog.Find(id)?.Preparation;
    internal string? SkillChant(int id)=>skills.Catalog.Find(id)?.Chant;
    internal WorldSkillUse? SkillDefinition(int id)=>skills.Catalog.Find(id)?.Use;
    internal int? SkillPreparation(int id)=>SkillDefinition(id)?.PreparationMilliseconds;
    internal bool SupportsSkill(int id)=>SkillPreparation(id) is not null;
#if DEBUG
    internal void VerifyHeldDashInput()
    {
        UpdateSkills(new WorldSkills([new WorldSkill(6,0)],Environment.TickCount64),false,null,_=>true);
        for(var slot=0;slot<quickCasts.Length;slot++)
        {
            skills.ToggleQuickCast(6,slot);
            var casts=0;void Cast(int id){if(id==6)casts++;}
            SkillRequested+=Cast;
            try{var action=quickCasts[slot];joystick.VerifyConcurrentAction(()=>action.SendActionForControlEvents(UIControlEvent.TouchUpInside));}
            finally{SkillRequested-=Cast;}
            if(casts!=1)throw new InvalidOperationException("Held direction did not dispatch exactly one Dash input.");
        }
        foreach(var action in quickCasts)action.AccessibilityValue="Held Dash input passed";
    }
    internal void SetSkillPreviewValue(string value)=>skills.SetPreviewValue(value);
    internal void VerifyTargetRefresh(){if(!playerSkillTargets.Hidden)playerSkillTargets.VerifyStableRefresh();else npcSkillTargets.VerifyStableRefresh();}
#endif
    public Func<int,string?>? SkillResourceRestriction {get=>skills.ResourceRestriction;set=>skills.ResourceRestriction=value;}
    public event Action? SkillsRequested;
    public event Action<int>? SkillRequested;
    public event Action? SkillCanceled;
    private void SetupSkills(string root)
    {
        skills=new SkillsView(root);drawer.AddSubview(skills);playerSkillTargets=new(root,"player-skill","target",t=>t.Key,t=>t.Name);AddSubview(playerSkillTargets);
        npcSkillTargets=new(root,"npc-skill","creature",t=>$"{t.NpcId}",t=>$"{t.Name} ({t.X}, {t.Y})");AddSubview(npcSkillTargets);
        void UpdateBackground()
        {
            if(hudDisposed)return;
            // Keep the drawer and camera fixed, but avoid cropped Skills text
            // peeking around the narrower actor-selection modal.
            var choosing=!playerSkillTargets.Hidden || !npcSkillTargets.Hidden;
            skills.Alpha=panelTitle.Alpha=choosing?0:1;
        }
        playerSkillTargets.VisibilityChanged+=UpdateBackground;npcSkillTargets.VisibilityChanged+=UpdateBackground;
        npcSkillTargets.SelectionChanged+=target=>SetSpellHighlight(selectingNpcSkill,target is null?null:new(true,target.NpcId,target.Name,target.DefinitionId));
        playerSkillTargets.SelectionChanged+=target=>SetSpellHighlight(selectingPlayerSkill,target?.Player is {} player?new(false,player.PlayerId,player.Name):target?.Npc is {} npc?new(true,npc.NpcId,npc.Name,npc.DefinitionId):null);
        skills.QuickCastChanged+=RefreshQuickCast;RefreshQuickCast();
        skills.RefreshRequested+=()=>{CancelTileSkillSelection();SkillsRequested?.Invoke();};skills.UseRequested+=UseSkill;
        npcSkillTargets.Requested+=(id,target)=>NpcSkillRequested?.Invoke(id,target);
        skills.UseCanceled+=()=>{CancelTileSkillSelection();SkillCanceled?.Invoke();};playerSkillTargets.Requested+=(id,target)=>{if(target.Player is {} player)PlayerSkillRequested?.Invoke(id,player);else if(target.Npc is {} npc)NpcSkillRequested?.Invoke(id,npc);};
    }
    private void UseSkill(int id)
    {
#if MACCATALYST
        if(SkillDefinition(id)?.Mode is WorldSkillUseMode.PlayerSupport or WorldSkillUseMode.ActorDamage
            or WorldSkillUseMode.Npc or WorldSkillUseMode.NpcInspect)
        {
            if(skillCanUse?.Invoke(id)!=true)return;
            StopControls();
            desktopTargetSpell=id;
            skills.SetTileSelection(id);
            SetWorldNotice($"Choose a target for {skills.Catalog.Find(id)?.Name??"spell"}.",NoticeSource.SkillTarget,true);
            return;
        }
#endif
        if(SkillDefinition(id)?.Mode is WorldSkillUseMode.Npc or WorldSkillUseMode.NpcInspect)
        {
            if(skillCanUse?.Invoke(id)!=true || ChooseNpcSkillTargets?.Invoke(id) is not {Count:>0} creatures)return;
            selectingNpcSkill=id;
            ShowModal(npcSkillTargets,()=>npcSkillTargets.Show(id,skills.Catalog.Find(id)?.Name??"Spell",creatures,target=>CanUseNpcSkill?.Invoke(id,target)==true,reviewRequired:SkillDefinition(id)?.Mode!=WorldSkillUseMode.NpcInspect));return;
        }
        if(SkillDefinition(id)?.Mode==WorldSkillUseMode.Coordinate){BeginTileSkill(id);return;}
        if(SkillDefinition(id)?.Mode is not (WorldSkillUseMode.PlayerSupport or WorldSkillUseMode.ActorDamage)){SkillRequested?.Invoke(id);return;}
        if(skillCanUse?.Invoke(id)!=true)return;
        var targets=(ChoosePlayerSkillTargets?.Invoke(id)??[]).Select(t=>new ActorSkillTarget(t,null))
            .Concat((ChooseNpcSkillTargets?.Invoke(id)??[]).Select(t=>new ActorSkillTarget(null,t))).ToArray();
        if(targets.Length==0)return;
        bool Allowed(ActorSkillTarget target)=>target.Player is {} player?CanUsePlayerSkill?.Invoke(id,player)==true:target.Npc is {} npc && CanUseNpcSkill?.Invoke(id,npc)==true;
        selectingPlayerSkill=id;
        ShowModal(playerSkillTargets,()=>playerSkillTargets.Show(id,skills.Catalog.Find(id)?.Name??"Spell",targets,Allowed));
    }
    public void UpdateSkills(WorldSkills? value,bool pending,string? status,Func<int,bool>? canUse=null,string? useStatus=null,int? preparingSkill=null,bool partyAvailable=false)
    {skillCanUse=canUse;skills.Update(value,pending,status,canUse,useStatus,preparingSkill,partyAvailable);playerSkillTargets.Update(!pending && canUse?.Invoke(selectingPlayerSkill)==true);npcSkillTargets.Update(!pending && canUse?.Invoke(selectingNpcSkill)==true);UpdateTileSkillSelection();}
    private void LoadSkillsIfMissing(){if(!skills.HasRoster)SkillsRequested?.Invoke();}
    public void ShowSkills(){selected="Skills";expanded=true;RefreshPanel();LoadSkillsIfMissing();}
}
