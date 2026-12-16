using Endless.Apple.Protocol;
using Endless.Apple.World;

namespace Endless.Apple.iOS;

/// <summary>Session-owned UI adaptation. Durable values are gated; event notices always drain.</summary>
internal sealed class WorldHudPresenter(RechargedWorldState world,GameHudView hud,ClassCatalog classes,NpcCatalog npcCatalog,Action refreshExchangeListings,WorldArtwork? barberArtwork=null)
{
#if MACCATALYST
    private readonly PresentationValue<long> minigameActivity=new();
#endif
    private readonly Func<int,bool> canUseSkill=world.CanUseSkill;
    private readonly PresentationValue<WorldActor[]> players=new();
    private readonly PresentationValue<(WorldQuestHistory?,bool,string?)> history=new();
    private readonly PresentationValue<(int,bool,string?,bool,string?,bool,string?)> chat=new();
    private readonly PresentationValue<(bool,bool)> guide=new();
    private readonly PresentationValue<(WorldInventory?,bool)> inventory=new();
    private readonly PresentationValue<WorldEquipment?> equipment=new();
    private readonly PresentationValue<(WorldOnlinePlayers?,bool,string?)> online=new();
#if MACCATALYST
    private readonly PresentationValue<WorldDropHistory?> dropHistory=new();
    private readonly PresentationValue<int> inquiryRevision=new();
    private readonly PresentationValue<int> deskRevision=new();
    private readonly PresentationValue<int> weddingRevision=new();
    private readonly PresentationValue<int> marriageRevision=new();
    private readonly PresentationValue<string?> innNotice=new();
    private readonly PresentationValue<string?> barberStatus=new();
    private readonly PresentationValue<int> pingRevision=new();
    private readonly PresentationValue<string?> departureStatus=new();
    private readonly PresentationValue<string?> recruiterStatus=new();
    private readonly PresentationValue<string?> recruitmentStatus=new();
    private readonly PresentationValue<WorldGuildWelcome?> guildWelcome=new();
    private readonly PresentationValue<string?> guildIssue=new();
#endif
    private readonly PresentationValue<int?> questClass=new();
    private readonly PresentationValue<WorldExperience?> xp=new();
    private readonly PresentationValue<WorldAttributes?> attributes=new();
    private readonly PresentationValue<string?> attackStatus=new();
    private readonly PresentationValue<int> ghostingNotice=new();
    private readonly PresentationValue<(WorldQuestDialog?,string?)> dialogue=new();
    private readonly PresentationValue<(CutscenePresentation?,string?)> cutscene=new();
    private readonly PresentationValue<(bool,bool,bool)> announcement=new();
    public void Update(WorldMap map,WorldSceneSnapshot scene)
    {UpdateImmediate(map,scene);UpdatePanels(map,scene);}
    internal void UpdateImmediate(WorldMap map,WorldSceneSnapshot scene)
    {
        hud.UpdateRecovery(world.MovementRecoveryPending,world.RecoveryRequirement);
        hud.UpdateEntityVisibility(world.EntityVisibilityNotice,world.HasUnseenAttacker);
        hud.UpdatePickupMessage(world);
        if(ghostingNotice.Changed(world.GhostingNoticeRevision) && world.GhostingNoticeRevision>0)hud.ShowGhostingPrompt();
        if(attackStatus.Changed(world.AttackStatus) && world.AttackStatus is {} attackNotice)hud.UpdateWorldMessage(attackNotice,true);
        if(dialogue.Changed((world.QuestDialogue,world.DialogueStatus)))hud.UpdateDialogue(world.QuestDialogue,world.DialogueStatus);
        hud.UpdateDialogueNotice(world.DialogueNotice);
        hud.UpdateQuestObjectInteraction(world.QuestObjectRequestRevision,
            world.Entered && !world.TransitionPending && world.LastQuestObjectInteraction is {} inspected && inspected.Scene==world.SceneRevision
                ?(inspected.X,inspected.Y):null);
        hud.UpdateServerNotice(world);
        hud.UpdateAward(world.LastItemAward);
        if(cutscene.Changed((scene.Cutscene,world.CutsceneIssue)))hud.UpdateCutscene(scene.Cutscene,world.CutsceneIssue,npcCatalog);
        var inWorld=world.Entered && !world.TransitionPending;
        hud.UpdateServerInformation(world.ServerInformation,inWorld && world.ServerInformationScene==world.SceneRevision,
            inWorld?world.CutsceneWarning:null);
        hud.UpdateQuestNotification(world.LastQuestNotification,world.Entered && !world.TransitionPending);
        hud.UpdateQuestLimit(world.LastQuestLimit,world.Entered && !world.TransitionPending);
        hud.UpdateQuestTaskNotice(world.LastQuestTaskNotice,world.Entered && !world.TransitionPending);
        UpdateReadiness(map);
    }
    internal void UpdatePanels(WorldMap map,WorldSceneSnapshot scene)
    {
#if MACCATALYST
        if(pingRevision.Changed(world.PingRevision) && world.PingNotice is {} ping)hud.UpdateWorldMessage(ping,true);
        hud.UpdateDesktopStatusSnapshot(world.CurrentMapId,world.Entered && !world.TransitionPending?world.Player:null,world.Inventory,world.Experience,world.DesktopStatusLatency);
        if(guildWelcome.Changed(world.GuildWelcome))
        {
            if(world.GuildWelcome is {} welcome)hud.ShowGuildMaster(welcome.Text);
            else hud.CloseGuildMasterView();
        }
        if(guildIssue.Changed(world.GuildIssue) && world.GuildIssue is {} issue)hud.UpdateWorldMessage(issue);
        if(recruitmentStatus.Changed(world.GuildApplicationStatus) && world.GuildApplicationStatus is {} recruitment)hud.UpdateWorldMessage(recruitment);
        hud.UpdateRecruiterReview(world);
        if(inquiryRevision.Changed(world.CharacterInquiryRevision) && world.CharacterInquiryResult is {} inquiry)
        {
            if(world.LastInquiry==CharacterInquiry.Kills)hud.ShowDesktopMemo($"{world.Player?.Name}’s Kill Status",inquiry);
            else if(world.LastInquiry==CharacterInquiry.Reputation)hud.ShowDesktopMemo($"{world.Player?.Name}’s Reputation",inquiry);
            else if(world.LastInquiry==CharacterInquiry.MapLocation)hud.ShowDesktopMemo(map.Name,inquiry);
            else hud.UpdateWorldMessage(inquiry,true);
        }
        var weatherVisible=world.Entered && !world.TransitionPending;
        hud.UpdateDesktopWeather(weatherVisible?world.Weather:default,world.FrostPulseMilliseconds,allowDrain:weatherVisible,scene:world.SceneRevision);
        hud.UpdateActiveStatuses(world.ActiveStatuses);
        hud.UpdateInstrument(world);hud.UpdateWaterSource(world);
        hud.UpdateMapProgress(world.MapProgress);
        hud.UpdateBossBars(world.BossBars,npcCatalog);
        hud.UpdateEventScore(world.VisibleEventScore);
        hud.UpdateQuestReward(world.VisibleQuestReward,world.VisibleQuestTask);
        var playerLevel=world.PlayerLevel;
        hud.UpdateAreaBanners(map.AreaBanners,world.SceneRevision,world.Entered && !world.TransitionPending?world.Player:null,playerLevel);
        hud.UpdateMapSign(world);
        hud.UpdateHazard(world.Hazard);
        hud.UpdateEnvironmentalTint(world.Entered && !world.TransitionPending?world.EnvironmentalTint:null);
        if(minigameActivity.Changed(world.MinigameActivityRevision) && world.MinigameActivityRevision>0)
            hud.ShowMinigameActivity();
        hud.UpdateEventMessage(world.EventMessage,world.Defeat,npcCatalog);
        if(dropHistory.Changed(world.DropHistory) && world.DropHistory is {} drops)hud.ShowDropHistory(drops);
        hud.UpdateReference(world);
        hud.UpdateEntryNews(world);
        hud.UpdateGroupSettings(world);hud.UpdateChannels(world,map.Name);hud.UpdateWaypoints(world);hud.UpdateEventSchedule(world);hud.UpdateLootBox(world);hud.UpdateJukebox(world);hud.UpdateDungeonBoard(world);hud.UpdateCombatSlots();hud.UpdateBounties(world,npcCatalog);
        hud.UpdateDesktopQuestOffers(world,playerLevel);
        hud.UpdateClassProgress(world,classes,barberArtwork);
        hud.UpdateNpcDesk(world);
        if(deskRevision.Changed(world.DeskRevision) && hud.DeskMessage(world) is {} deskMessage)hud.UpdateWorldMessage(deskMessage);
        hud.UpdateWedding(world);
        if(weddingRevision.Changed(world.WeddingRevision) && hud.WeddingMessage(world) is {} weddingMessage)hud.UpdateWorldMessage(weddingMessage);
        hud.UpdateMarriageOffice(world);
        if(marriageRevision.Changed(world.MarriageNoticeRevision) && hud.MarriageMessage(world) is {} lawMessage)hud.UpdateWorldMessage(lawMessage);
        hud.UpdateInn(world);hud.UpdateSpawnRegistration(world);
        if(innNotice.Changed(world.InnNotice) && world.InnNotice is {} innMessage)hud.UpdateWorldMessage(innMessage);
        if(barberArtwork is not null)hud.UpdateBarber(world,barberArtwork);
        if(barberStatus.Changed(world.BarberStatus) && world.BarberStatus is {} barberNotice)hud.UpdateWorldMessage(barberNotice);
        if(recruiterStatus.Changed(world.RecruiterStatus) && world.RecruiterStatus is {} result)hud.UpdateWorldMessage(result);
        if(departureStatus.Changed(world.DepartureStatus) && world.DepartureStatus is {} departure)hud.UpdateWorldMessage(departure,true);
        hud.UpdateGuildLookup(world);
        hud.UpdateDesktopSocial();
#endif
#if !MACCATALYST
        hud.UpdatePhoneCore(world,barberArtwork,npcCatalog);
#endif
        if(history.Changed((world.QuestHistory,world.QuestHistoryPending,world.QuestHistoryStatus)))hud.UpdateQuestHistory(world.QuestHistory,world.QuestHistoryPending,world.QuestHistoryStatus);
        hud.UpdateSkills(world.Skills,world.SkillsPending,world.SkillsStatus,canUseSkill,world.SkillUseStatus,world.PreparingSkill,world.CanUsePartySkills);
        if(chat.Changed((world.ChatRevision,world.CanSendChat,world.ChatStatus,world.CanSendGlobalChat,world.GlobalChatStatus,world.CanSendPartyChat,world.PartyChatStatus)))WorldSocialBindings.UpdateChat(world,hud);
        if(announcement.Changed((world.AdministrativeRank>=2,world.CanSendChat && world.AdministrativeRank>0,world.AdministrativeRank>0)))hud.UpdateAnnouncementAccess(world.AdministrativeRank>=2,world.CanSendChat && world.AdministrativeRank>0,world.AdministrativeRank>0);
        if(guide.Changed((world.GuideChatAllowed,world.CanSendGuideChat)))hud.UpdateGuideChatAccess(world.GuideChatAllowed,world.CanSendGuideChat);
        var actors=scene.Actors;
        if(players.Changed(actors))hud.UpdatePlayers(actors);
        if(inventory.Changed((world.Inventory,world.InventoryUnsupported)))hud.UpdateInventory(world.Inventory,world.InventoryUnsupported);
        if(equipment.Changed(world.Equipment))hud.UpdateEquipment(world.Equipment);
        hud.UpdatePartyControls(world.Party,world.Party is {} group && world.CanLeaveParty(group),world.PartyControlPending,world.PartyControlStatus??world.PartyIssue);
        hud.UpdatePartyInvitation(world.PartyInvitation,world.PartyInvitation is {} invitation && world.CanAcceptPartyInvitation(invitation),world.PartyAcceptancePending,world.PartyAcceptanceStatus);
        hud.UpdateLuckyCharm(world.LuckyCharm,world.LuckyCharmVisible && world.Entered && !world.TransitionPending,world.LuckyCharmPending,world.LuckyCharmStatus);
        hud.UpdateMarket();
        hud.UpdateItemLookup(world.ItemLookupReply,world.ItemLookupPending,world.ItemLookupStatus);
        hud.UpdateDocument(world.LastDocumentRead,world.Entered && !world.TransitionPending && world.LastDocumentRead?.Scene==world.SceneRevision && !world.CutsceneInputLocked);
        hud.UpdateClassReset(world.ConfirmedClassId);
        if(online.Changed((world.OnlinePlayers,world.OnlinePlayersPending,world.OnlinePlayersStatus)))hud.UpdateOnlinePlayers(world.OnlinePlayers,world.OnlinePlayersPending,world.OnlinePlayersStatus);
        if(questClass.Changed(world.ConfirmedClassId))hud.UpdateQuestClass(world.ConfirmedClassId is {} classId?classes.Find(classId):null);
        hud.UpdateQuestClasses(world.QuestClassOffer,world.ConfirmedClassId);
        refreshExchangeListings();
        hud.UpdateJournal(world.QuestJournal,world.QuestJournalStatus,world.PendingAbandonQuestId);
        if(xp.Changed(world.Experience))hud.UpdateExperience(world.Experience);
        if(attributes.Changed(world.Attributes))hud.UpdateAttributes(world.Attributes);
        hud.UpdateTraining(world.ConfirmedLevel,world.Points,world.CanSpendStatPoint,world.StatSpendStatus??world.ProgressionIssue??world.AttributeIssue,world.StatSpendPending && !world.StatSpendUnconfirmed,available:world.CanOfferStatPoint);
        hud.UpdatePaperdoll(world.Paperdoll);
#if MACCATALYST
        hud.UpdateInspectedQuests(world.InspectedQuestHistoryTargetId,world.InspectedQuestHistory,world.InspectedQuestHistoryPending,world.InspectedQuestHistoryStatus);
#endif
        // Control setters elsewhere can temporarily disable movement/attack.
        // Always reconcile action readiness, even when the actor itself is unchanged.
        UpdateReadiness(map);
        hud.UpdateOverview(scene,world.TransitionPending);
    }
    private void UpdateReadiness(WorldMap map)
    {
        hud.Update(world.DisplayPlayer,world.Entered && !world.CutsceneMovementLocked && !world.TransitionPending && !world.MovePending && world.Player is {} actor && map.CanLeave(actor.X,actor.Y),world.Entered && !world.CutsceneInputLocked && !world.TransitionPending);
    }
}
