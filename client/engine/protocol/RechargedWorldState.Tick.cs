namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    // Feature owners decide expiry/outcomes; the scheduler only selects ready work.
    private async Task TickSessionAsync(Stream stream,RechargedSession session,
        Action<RechargedWorldState>? changed,Action<RechargedWorldState>? tick,CancellationToken token)
    {
        CheckVerificationDeadline();
        var mechanismNow=NowMilliseconds;
        if(ExpireFishing(mechanismNow))changed?.Invoke(this);
        if(ExpireTrapPulse(mechanismNow))changed?.Invoke(this);
        if(TickMechanismSounds(mechanismNow) | switches.ExpireMechanisms(mechanismNow))changed?.Invoke(this);
        if(CheckGroupSettings())changed?.Invoke(this);
        if(ExpireChannels())changed?.Invoke(this);
        if(ExpireWaypoints())changed?.Invoke(this);
        if(ExpireLootBox())changed?.Invoke(this);
        if(ExpireJukebox())changed?.Invoke(this);
        ExpireDungeonBoard();
        if(AdvanceEventMessage() | CheckScoreboardExpiry(mechanismNow))changed?.Invoke(this);
        if(ExpireStatuses())changed?.Invoke(this);
        if(ExpireBounty())changed?.Invoke(this);
        if(CheckCombatSlot())changed?.Invoke(this);
        if(ExpireDevices())changed?.Invoke(this);
        if(RefreshBossBars())changed?.Invoke(this);
        if(TickNpcImpacts(mechanismNow) | TickPlayerVisibility(mechanismNow))changed?.Invoke(this);
        if(CheckDesk())changed?.Invoke(this);
        if(CheckWedding())changed?.Invoke(this);
        if(CheckLawyer())changed?.Invoke(this);
        if(CheckInn() | ExpireSpawnRegistration())changed?.Invoke(this);
        if(CheckBarber())changed?.Invoke(this);
        if(CheckPingDeadline() | ExpirePlayerPresence())changed?.Invoke(this);
        if(ExpireGift())changed?.Invoke(this);
        if(ReconcileAuctionBuy())changed?.Invoke(this);
        if(ReconcileAuctionSelling())changed?.Invoke(this);
        if(ExpireAuction())changed?.Invoke(this);
        if(ReconcileSocialList() | AdvanceImport())changed?.Invoke(this);
        if(ExpireItemLookup())changed?.Invoke(this);
        if(HumanVerificationRequired){tick?.Invoke(this);return;}
        if(ObserveGiftAvailability())changed?.Invoke(this);
        if(TakeAppearanceRequest(session) is {} appearanceRequest)
        {try{await stream.WriteAsync(appearanceRequest,token);}finally{System.Security.Cryptography.CryptographicOperations.ZeroMemory(appearanceRequest);}}
        await TickWater(stream,session,token);
        token.ThrowIfCancellationRequested();
        if(cutscene?.Advance(NowMilliseconds,Npcs,Player)==true)changed?.Invoke(this);
        if(cutscene?.TakeRefresh()==true && DesktopActorTiming && !cutsceneInterruptedForCombat &&
            !TransitionPending && session.WireVersion==RechargedWireVersion.Current0459)
        {
            await stream.WriteAsync(session.RequestWorldRefresh(),token);
            WorldRefreshRequestsSent++;
            nextWorldRefresh=Math.Max(nextWorldRefresh,NowMilliseconds+10000);
        }
        if(cutscene?.TakeCompletion() is {} completedScene)
        {
            await stream.WriteAsync(session.CompleteCutscene(completedScene),token);
            changed?.Invoke(this);
        }
        if(transportDeadline>0 && NowMilliseconds>=transportDeadline)
        {
            transportDeadline=0;travelQueued=false;Transport=null;transportNpc=null;
            TransportIssue="Travel not confirmed. Close and try again.";changed?.Invoke(this);
        }
        if(ExpireLocker(NowMilliseconds))changed?.Invoke(this);
        if(ExpireRecruiterApproval(NowMilliseconds) | ExpireGuildApplication(NowMilliseconds))changed?.Invoke(this);
        if(ExpireGuildEdit())changed?.Invoke(this);
        if(ExpireGuildDeparture())changed?.Invoke(this);
        if(ExpireRegistration())changed?.Invoke(this);
        if(ExpireGuild())changed?.Invoke(this);
        if(ExpireBank(NowMilliseconds))changed?.Invoke(this);
        if(ExpireQuestClassProfile(NowMilliseconds))changed?.Invoke(this);
        if(ExpireChest(NowMilliseconds))changed?.Invoke(this);
        if(ExpireQuestExit())changed?.Invoke(this);
        if(ExpirePartyControl(NowMilliseconds))changed?.Invoke(this);
        if(ExpirePartyInvitation(NowMilliseconds))changed?.Invoke(this);
        if(ExpireOnlinePlayers(NowMilliseconds))changed?.Invoke(this);
        if(ExpireBoardWrite(NowMilliseconds) | ExpireBoard(NowMilliseconds))changed?.Invoke(this);
        if(ExpireTransfers(NowMilliseconds))changed?.Invoke(this);
        if(ExpireQuestHistory(NowMilliseconds) | ExpireInspectedCompletedQuests(NowMilliseconds))changed?.Invoke(this);
        if(ExpireSkillTrainer(NowMilliseconds))changed?.Invoke(this);
        RequestTrainerDependencies(NowMilliseconds);
        if(ExpireDash(NowMilliseconds))changed?.Invoke(this);
        if(ExpireSkills(NowMilliseconds))changed?.Invoke(this);
        var castStatus=SkillUseStatus;
        if(AdvanceSkillUse(session,NowMilliseconds) is {} preparedCast)
        {await WriteSkillUseAsync(stream,session,preparedCast,token);}
        if(castStatus!=SkillUseStatus)changed?.Invoke(this);
        if(ExpireGlobalChat(NowMilliseconds))changed?.Invoke(this);
        if(ExpireItemUse(NowMilliseconds))changed?.Invoke(this);
        if(ExpireTraining(NowMilliseconds))changed?.Invoke(this);
        if(ExpirePosture())changed?.Invoke(this);
        if(LoadoutPending && (NowMilliseconds>=loadoutDeadline || SceneRevision!=loadoutScene || Player is not {Hp:>0}))
        {EndLoadout("Loadout change unconfirmed. Refresh your equipment before switching again.");changed?.Invoke(this);}
        if(await AdvanceEquipmentAsync(stream,session,token))changed?.Invoke(this);
        if(abandonDeadline>0 && NowMilliseconds>=abandonDeadline)
        {
            PendingAbandonQuestId=null;abandonDeadline=0;abandonSent=false;
            QuestJournalStatus="Cancellation not confirmed. Refresh Quests before trying again.";changed?.Invoke(this);
        }
        if(journalRefreshDue>0 && NowMilliseconds>=journalRefreshDue && Entered && !TransitionPending && !journalRequested)
        {
            journalRefreshDue=0;journalRequested=true;QuestJournalStatus="Loading quests…";
            await stream.WriteAsync(session.RequestQuestJournal(),token);
            journalDeadline=NowMilliseconds+WorldRequestTimeouts.JournalMilliseconds;changed?.Invoke(this);
        }
        if(Harvest.TakeDue(Player,SceneRevision,NowMilliseconds) is {} gather)
        {
            await stream.WriteAsync(session.ConfirmHarvest(gather.Challenge,gather.Resource),token);
            Harvest.ReplyWritten(gather.Resource);
        }
        if(shopDeadline>0 && NowMilliseconds>=shopDeadline)
        {
            if(shopTradeInFlight)InventoryUnsupported=true;
            shopOpenInFlight=false;shopTradeInFlight=false;shopCraft=null;ShopPending=false;shopDeadline=0;Shop=null;
            if(shopNpc is not null)ShopStatus=InventoryUnsupported?"Transaction unconfirmed. Reconnect before trading.":"No response from this shop. Close and try again.";
            changed?.Invoke(this);
        }
        if(dialogueWaitingAt>0 && NowMilliseconds>=dialogueWaitingAt)
        {dialogueWaitingAt=0;DialogueStatus=CompletedConversationFeedback()??(quietDialogueOpening?null:dialogueWaitingText);changed?.Invoke(this);}
        if(dialogueDeadline>0 && NowMilliseconds>=dialogueDeadline)
        {
            var initial=awaitingInitialDialogue;var quiet=quietDialogueOpening;
            var completedQuest=DialogueReplyIssue is null && CompletedConversationFeedback() is not null;
            if(initial)FinishConversationDiagnostic("timeout");
            DismissDialogue();
            if(initial && !completedQuest && (!quiet || DialogueReplyIssue is not null) && dialogueNoticeRevision==ServerNoticeRevision)DialogueNotice=DialogueReplyIssue is not null
                ? "Received NPC dialogue, but could not match the conversation."
                : "No response from this NPC. Try again.";changed?.Invoke(this);
        }
        if(journalDeadline>0 && NowMilliseconds>=journalDeadline)
        {
            journalDeadline=0;journalRequested=false;QuestJournalStatus="Quest journal did not respond. Open Quests to retry.";changed?.Invoke(this);
        }
        var npcSoundReady=TickNpcDeathSounds() | TickNpcAttackSounds(mechanismNow);
        if(Entered)npcSoundReady|=TickNpcIdleSounds();
        if(npcSoundReady)changed?.Invoke(this);
        if(PurgeDeadNpcs())changed?.Invoke(this);
        tick?.Invoke(this);
    }
}
