using System.Security.Cryptography;

namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private int? usageAtEntry;
    private long usageEntryTime;
    public long? PlayTimeMinutes=>Entered?usageAtEntry+Math.Max(0,NowMilliseconds-usageEntryTime)/60000:null;
    private RechargedWireVersion? worldWireVersion;
    private void ResetWorldServices()
    {
        serverPlayerGhostWalk=false;
        EntryNews=null;ChannelMode=WorldChannelMode.Unknown;ResetChannels();CloseGroupSettings();Waypoints=null;EndWaypoint(null);CloseUpcomingEvents();
        lastSignQuest=null;lastJournalOffer=null;questOfferGroups=null;QuestRepository=null;
        lootPayment.Clear();CloseLootBox();ResetJukebox();CloseDungeonBoard();
        Bounties=null;ClearBountyRequest(null);ClearDevices();DropHistory=null;
        ClearBossBars();scoreboard=null;Defeat=null;questReward=null;questTaskUntil=0;ClearEventMessages();CloseClassProgress();
        awaitingRefreshActor=false;CloseInstrument();instrumentSounds.Clear();nextInstrumentNote=0;
        ClearFishingRequest();FishingStatus=null;FishingCatch=null;
        switches=new();ResetStatuses();MapProgress=null;MapLight=null;serverWeather=null;environmentalTint=null;AmbientVariant=0;TrapPulseUntil=0;TrapPhaseReceived=false;ambientGroups.Clear();
        CharacterInquiryResult=null;LastInquiry=null;pendingMapLocation=null;ClearPlayerPresence();collectNpcCommand=null;
        ResetDesk();ResetWedding();ResetLawyer();ResetInn();ResetSpawnRegistration();ResetBarber();ResetPing();ResetStatusPing();
    }
    public async Task RunAsync(Stream stream, RechargedSession session, RechargedWelcome welcome,
        Action<RechargedWorldState>? changed, CancellationToken token, Func<int,int,bool>? canWalk = null,
        Func<RechargedMapTransition,CancellationToken,Task>? prepareMap = null,
        Action<RechargedWorldState>? tick = null, Func<int,int,bool>? canOpenDoor = null, Func<WorldActor,int?>? harvestTarget = null, Func<int,int,int,int,bool>? canStep = null, Func<int,int,bool>? canLeave = null, Func<int,int,bool>? canOpenChest = null, Action<int,int>? doorBlocked = null, Func<int,int,bool>? canInspectObject = null, Func<int,int,int?>? noticeBoardAt = null, Func<int,int,bool>? canExitQuestObject = null, Func<int,int,bool>? canInteractPortal = null, Func<int,(int X,int Y)?>? collectionTarget=null,Func<int,int,bool>? canPredictMovement=null,Func<int,int,bool>? canPredictEntry=null)
    {
        ResetWorldServices();usageAtEntry=welcome.UsageMinutes;usageEntryTime=NowMilliseconds;
        EndCombatSlot(null);EquippedCombatSkills=null;ConfirmedClassId=welcome.ClassId;
        worldWireVersion=session.WireVersion;SetGuildRank(null);OwnGuildTag=worldWireVersion==RechargedWireVersion.Current0459?welcome.GuildTag:null;EndSocialEdits();SocialDirectory=session.SocialDirectory;
        using var boundedStream=new WorldWriteDeadlineStream(stream,timeProvider??TimeProvider.System,TrafficMeter);stream=boundedStream;
        predictionAllowed=canPredictMovement;predictionEntryAllowed=canPredictEntry;
        CurrentMapId = welcome.MapId;chestAllowed=canOpenChest;questObjectAllowed=canInspectObject;boardAt=noticeBoardAt;questExitAllowed=canExitQuestObject;this.collectionTarget=collectionTarget;
        boardModerationAllowed=welcome.BoardModerationAllowed==true;Attributes=welcome.Attributes;Points=welcome.Points;
        GuideChatAllowed=welcome.GuideChatAllowed==true;AdministrativeRank=welcome.AdministrativeRank is >=0 and <=7?welcome.AdministrativeRank.Value:0;
        Experience=welcome.Experience;playerStamina=welcome.Stamina;playerMaxStamina=welcome.MaxStamina;
        await stream.WriteAsync(session.EnterWorld(welcome),token);
        var pipeline=PipelineTimings;
        Action? frameReceived=pipeline is null?null:pipeline.FrameReceived;
        var reading = EoWire.ReadFrameAsync(stream,token,frameReceived);
        var command = moves.Reader.WaitToReadAsync(token).AsTask();
        var noDeadline = new TaskCompletionSource().Task;
        Task moveDeadline = noDeadline;
        Task heldDeadline=noDeadline;long? heldDue=null;
        MovementRecoveryPending=false;
        Task transitionDeadline = noDeadline;
        Task pickupDeadline = noDeadline;
        // Expire death visuals even when no new NPC packets or input callbacks arrive.
        Task ticking = SessionDelay(100,token);
        session.PacketReceived+=ObserveDiagnosticPacket;
        var work=new SessionWorkScheduler();
        try
        {
        while (true)
        {
            // WhenAny picks the first completed entry. With a buffered/flooded
            // socket that can indefinitely starve controls and timeout recovery.
            // Peek keeps queued input immediately selectable even while a
            // channel waiter continuation is waiting for a thread-pool turn.
            // The sole consumer takes the item only when input wins selection.
            FlushBufferedDash();
            FlushHeldMovement();
            var nextHeld=HeldMovementDue;
            if(BufferedDashDue is {} dashDue)nextHeld=nextHeld is {} moveDue?Math.Min(moveDue,dashDue):dashDue;
            if(nextHeld!=heldDue)
            {
                heldDue=nextHeld;
                heldDeadline=nextHeld is {} at?SessionDelay(TimeSpan.FromMilliseconds(Math.Max(1,at-NowMilliseconds)),token):noDeadline;
            }
            FlushBufferedFace();
            if(bufferedFace is null)FlushBufferedAttack();
            await work.WaitAsync(reading,moves.Reader.TryPeek(out _)?Task.CompletedTask:command,
                moveDeadline,transitionDeadline,pickupDeadline,ticking,heldDeadline);
            var completed=work.TakeReady();
            if(completed==SessionWork.HeldMovement)
            {token.ThrowIfCancellationRequested();heldDue=null;heldDeadline=noDeadline;continue;}
            if(completed==SessionWork.PickupTimeout)
            {
                token.ThrowIfCancellationRequested();pickupDeadline=noDeadline;
                if(PendingPickup is not null){PendingPickup=null;PickupStatus="Pickup not confirmed. The item may be protected or unavailable.";changed?.Invoke(this);}
                continue;
            }
            if (completed==SessionWork.Tick)
            {
                await TickSessionAsync(stream,session,changed,tick,token);
                ticking = SessionDelay(NextTickDelay(),token);
                continue;
            }
            if (completed==SessionWork.TransitionTimeout)
            {
                token.ThrowIfCancellationRequested();
                throw new SessionRecoveryException(SessionFailureCause.WorldLoadingTimeout, "The destination did not finish loading. Reconnect to continue.");
            }
            if(completed==SessionWork.MovementTimeout)
            {
                token.ThrowIfCancellationRequested();
                if(!MovementRecoveryPending)
                {
                    // Recover an omitted movement acknowledgement from an authoritative
                    // own-player snapshot; silence never authorizes another step.
                    MovementRecoveryPending=true;changed?.Invoke(this);
                    await stream.WriteAsync(session.RequestAppearances([playerId],[]),token);
                    moveDeadline=SessionDelay(WorldRequestTimeouts.Movement,token);
                    continue;
                }
                throw new SessionRecoveryException(SessionFailureCause.MovementConfirmationTimeout, "The server did not confirm movement. Reconnect before trying again.");
            }
            if (completed==SessionWork.Input)
            {
                if(!moves.Reader.TryRead(out var input))
                {
                    token.ThrowIfCancellationRequested();
                    // Scene replacement/cancellation may drain ready input
                    // before its waiter continuation runs. Rearm that stale
                    // readiness signal; it is not a disconnected command queue.
                    if(command.IsCompleted && !await command)throw new IOException("The session command queue closed.");
                    command=moves.Reader.WaitToReadAsync(token).AsTask();continue;
                }
                if(input.Kind==CommandKind.Attack)queuedAttacks=Math.Max(0,queuedAttacks-1);
                if(input.Kind==CommandKind.Emote)emoteQueued=false;
                command = moves.Reader.WaitToReadAsync(token).AsTask();
                if(input.Kind==CommandKind.HeldMovementWake)continue;
                if(input.Kind==CommandKind.Move && queuedMovementGeneration==input.Generation)queuedMovementGeneration=null;
                if(input.Kind==CommandKind.Face && input.IntentGeneration>=0 && !TakeManualFace(input))continue;
                if(input.Kind==CommandKind.GroupSettings)
                {
                    await DispatchGroupSettings(input,session,stream,token);changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.Channel)
                {
                    if(DispatchChannel(input,session) is {} channel)await stream.WriteAsync(channel,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.Waypoint)
                {
                    if(DispatchWaypoint(input,session) is {} waypoint)await stream.WriteAsync(waypoint,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.LootBox)
                {
                    if(DispatchLootBox(input,session) is {} purchase)await stream.WriteAsync(purchase,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.InstrumentNote)
                {
                    if(DispatchInstrument(input,session) is {} note)await stream.WriteAsync(note,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.Jukebox)
                {
                    if(DispatchJukebox(input,session) is {} jukebox)await stream.WriteAsync(jukebox,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.JournalOffer)
                {
                    if(DispatchJournalOffer(input,session) is {} offer)await stream.WriteAsync(offer,token);
                    continue;
                }
                if(input.Kind==CommandKind.SignQuest)
                {
                    if(DispatchSignQuest(input,session) is {} offer)await stream.WriteAsync(offer,token);
                    continue;
                }
                if(input.Kind==CommandKind.DungeonBoard)
                {
                    if(DispatchDungeonBoard(input,session) is {} query)await stream.WriteAsync(query,token);
                    continue;
                }
                if(input.Kind==CommandKind.Bounty)
                {
                    if(DispatchBounty(input,session) is {} bounty)await stream.WriteAsync(bounty,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.CombatSlot)
                {
                    if(DispatchCombatSlot(session) is {} edit)await stream.WriteAsync(edit,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.CharacterInquiry)
                {
                    if(DispatchCharacterInquiry(input,session) is {} inquiry)
                        await stream.WriteAsync(inquiry,token);
                    continue;
                }
                if(input.Kind==CommandKind.PlayerReport)
                {
                    if(input.Report is {} report && Entered && !TransitionPending && !HumanVerificationRequired && input.Generation==SceneRevision)
                    {
                        await stream.WriteAsync(session.ReportPlayer(report),token);
                        AddChat(new(++chatId,WorldChatChannel.System,"Client",$"Report about {report.Name} sent."));
                        changed?.Invoke(this);
                    }
                    continue;
                }
                if(input.Kind==CommandKind.ClearContacts)
                {
                    if(DispatchClearContacts(session,input) is {} clearPacket)await stream.WriteAsync(clearPacket,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.SocialPanel)
                {
                    if(Entered && !TransitionPending && !HumanVerificationRequired && input.Generation==SceneRevision)
                        await stream.WriteAsync(session.OpenSocialPanel(),token);
                    continue;
                }
                if(input.Kind==CommandKind.NpcDesk)
                {
                    if(DispatchDesk(input,session) is {} deskPacket)await stream.WriteAsync(deskPacket,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.CollectNpc)
                {
                    if(DispatchNpcCollection(input,session) is {} collectPacket)await stream.WriteAsync(collectPacket,token);
                    continue;
                }
                if(input.Kind==CommandKind.Wedding)
                {
                    if(DispatchWedding(input,session) is {} weddingPacket)await stream.WriteAsync(weddingPacket,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.Lawyer)
                {
                    if(DispatchLawyer(input,session) is {} lawPacket)await stream.WriteAsync(lawPacket,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.SpawnRegistration)
                {
                    if(DispatchSpawnRegistration(input,session) is {} spawnPacket)await stream.WriteAsync(spawnPacket,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.Inn)
                {
                    if(DispatchInn(input,session) is {} innPacket)await stream.WriteAsync(innPacket,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind is CommandKind.OpenBarber or CommandKind.BuyHaircut)
                {
                    if(DispatchBarber(input,session) is {} request)await stream.WriteAsync(request,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.StatusPing)
                {
                    if(DispatchStatusPing(session) is {} request)await stream.WriteAsync(request,token);
                    continue;
                }
                if(input.Kind==CommandKind.Ping)
                {
                    if(HumanVerificationRequired || TransitionPending)
                    {ResetPing();ReportPing("Ping canceled.");changed?.Invoke(this);continue;}
                    pingStarted=NowMilliseconds;
                    await stream.WriteAsync(session.RequestDesktopPing(),token);continue;
                }
                if(HumanVerificationRequired)continue;
                if(input.Kind==CommandKind.Attack && (input.IntentGeneration>=0 && input.IntentGeneration!=movementGeneration
                    || input.Expires>0 && NowMilliseconds>=input.Expires))continue;
                if(input.Kind is CommandKind.Face or CommandKind.Attack && input.Generation>=0 && input.Generation!=movementGeneration)continue;
                if(input.Kind==CommandKind.Move && input.Generation!=movementGeneration){ActionLatency?.Cancel(input.TraceId);continue;}
                // Only a current input can cancel prepared/retained skill intent.
                // Old queued walking/turning must not erase a newer Dash press.
                if(input.Kind is not (CommandKind.SkillUse or CommandKind.Skills))CancelUnsentSkillUse();
                if(input.Kind is CommandKind.Move or CommandKind.Face or CommandKind.Attack or CommandKind.Talk)pendingDoorStep=null;
                var direction = input.Value;
                if(input.Kind is CommandKind.TradeRequest or CommandKind.TradeAccept or CommandKind.TradeOffer or CommandKind.TradeRemove or CommandKind.TradeAgree or CommandKind.TradeCancel)
                {
                    if(DispatchTrade(input,session,out var tradePacket) && tradePacket is not null)
                    {
                        await stream.WriteAsync(tradePacket,token);
                        if(input.Kind==CommandKind.TradeCancel && !Trade.Active){Trade.Clear();FinishTrade("Trade canceled.");}
                    }
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.WorldRefresh)
                {
                    if(PrepareWorldRefresh(input,session) is {} refreshPacket)
                    {await stream.WriteAsync(refreshPacket,token);WorldRefreshRequestsSent++;}
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.Discard)
                {
                    if(DispatchDiscard(input,session,out var discardPacket) && discardPacket is not null)await stream.WriteAsync(discardPacket,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.Drop)
                {
                    if(DispatchDrop(input,session,out var dropPacket) && dropPacket is not null)await stream.WriteAsync(dropPacket,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind is CommandKind.LockerOpen or CommandKind.LockerView or CommandKind.LockerDeposit or CommandKind.LockerWithdraw)
                {
                    if(DispatchLocker(input,session,out var lockerPacket) && lockerPacket is not null)await stream.WriteAsync(lockerPacket,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind is CommandKind.ChestOpen or CommandKind.ChestDeposit or CommandKind.ChestTake)
                {
                    if(DispatchChest(input,session,out var chestPacket) && chestPacket is not null)
                    {await stream.WriteAsync(chestPacket,token);if(input.Kind==CommandKind.ChestOpen)ChestOpenRequestRevision++;}
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.CollectResource)
                {
                    if(PrepareCollection(input,session,out var collectionPacket) && collectionPacket is not null)
                    {await stream.WriteAsync(collectionPacket,token);CollectionRequestRevision++;}
                    changed?.Invoke(this);continue;
                }
                if(input.Kind is CommandKind.QuestObject or CommandKind.QuestExit)
                {
                    if(input.Generation==SceneRevision && input.IntentGeneration==movementGeneration && QuestObjectReady && (input.Kind==CommandKind.QuestExit?NearQuestExit(input.Value,input.Amount):NearQuestObject(input.Value,input.Amount)))
                    {
                        await stream.WriteAsync((input.Kind==CommandKind.QuestExit?session.ExitQuestObject(input.Value,input.Amount):session.InspectQuestObject(input.Value,input.Amount)),token);
                        LastQuestObjectInteraction=input.Kind==CommandKind.QuestObject?(input.Value,input.Amount,SceneRevision):null;
                        QuestObjectRequestRevision++;changed?.Invoke(this);
                    }
                    continue;
                }
                if(input.Kind==CommandKind.PartyControl)
                {
                    if(DispatchPartyControl(input,session,out var controlPacket) && controlPacket is not null)await stream.WriteAsync(controlPacket,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.PartyAccept)
                {
                    if(DispatchPartyAcceptance(input,session,out var partyPacket) && partyPacket is not null)await stream.WriteAsync(partyPacket,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind is CommandKind.GiftBrowse or CommandKind.GiftClaim)
                {
                    if(DispatchGift(input,session,out var giftPacket) && giftPacket is not null)await stream.WriteAsync(giftPacket,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.SocialEdit)
                {
                    if(DispatchSocialEdit(session,input) is {} social)await stream.WriteAsync(social,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.AuctionOpen)
                {
                    auctionOpenQueued=false;
                    if(!AuctionPending || input.IntentGeneration!=auctionGeneration)continue;
                    if(session.WireVersion!=RechargedWireVersion.Current0459 || !TransferBaseReady || InventoryTransferBusy ||
                        HumanVerificationRequired || input.Generation!=SceneRevision)
                    {EndAuction("Session changed before opening the market.");changed?.Invoke(this);continue;}
                    auctionSent=true;
                    await stream.WriteAsync(session.OpenAuctionBoard(),token);
                    await stream.WriteAsync(session.RequestAuctionBoardUpdate(),token);
                    auctionDeadline=NowMilliseconds+15000;changed?.Invoke(this);continue;
                }
                if(input.Kind is CommandKind.AuctionOwn or CommandKind.AuctionSell)
                {
                    if(DispatchAuctionSelling(input,session,out var sellingPacket) && sellingPacket is not null)
                    {
                        await stream.WriteAsync(sellingPacket,token);
                    }
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.AuctionBuy)
                {
                    if(DispatchAuctionBuy(input,session,out var auctionPacket) && auctionPacket is not null)await stream.WriteAsync(auctionPacket,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.AuctionBrowse)
                {
                    if(!AuctionPending || input.IntentGeneration!=auctionGeneration)continue;
                    if(!TransferBaseReady || InventoryTransferBusy || input.Generation!=SceneRevision)
                    {EndAuction("Session changed before auction request.");changed?.Invoke(this);continue;}
                    auctionSent=true;
                    await stream.WriteAsync(input.Value!=0?session.BrowseAuction(input.Value,input.Amount):auctionRecent?session.RequestAuctionBoardUpdate():session.BrowseAuctionCategory(input.Amount),token);
                    auctionDeadline=NowMilliseconds+15000;changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.ItemLookup)
                {
                    if(!ItemLookupPending || input.IntentGeneration!=lookupGeneration)continue;
                    if(!Entered || TransitionPending || HumanVerificationRequired || input.Generation!=SceneRevision)
                    {EndItemLookup("Session changed before lookup was sent.");changed?.Invoke(this);continue;}
                    lookupSent=true;
                    await stream.WriteAsync(session.LookupReference(lookupKind,input.Value,lookupShop),token);
                    lookupDeadline=NowMilliseconds+15000;changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.OnlinePlayers)
                {
                    if(!OnlinePlayersPending || input.IntentGeneration!=onlinePlayersGeneration)continue;
                    if(!Entered || TransitionPending || CutsceneInputLocked || input.Generation!=SceneRevision){InterruptOnlinePlayers();changed?.Invoke(this);continue;}
                    await stream.WriteAsync(session.RequestOnlinePlayers(),token);changed?.Invoke(this);continue;
                }
                if(input.Kind is CommandKind.BoardOpen or CommandKind.BoardPost or CommandKind.BoardWrite or CommandKind.BoardDelete)
                {
                    if(DispatchBoard(input,session,out var boardPacket) && boardPacket is not null)
                    {
                        await stream.WriteAsync(boardPacket,token);
                        if(TakeBoardWriteVerification(session) is {} verifyBoard)await stream.WriteAsync(verifyBoard,token);
                    }
                    changed?.Invoke(this);continue;
                }
                if(input.Kind is CommandKind.GuildTextRead or CommandKind.GuildTextSave or CommandKind.GuildAssignRank or CommandKind.GuildRemoveMember or CommandKind.GuildTransferOwner or CommandKind.GuildDeposit or CommandKind.GuildBanner)
                {
                    if(PrepareGuildEdit(input,session) is {} packet)
                    {
                        var verification=memberRank is {} rank?session.LookupGuild(rank.Ticket,rank.Profile.Tag,true):
                            guildBanner is {} banner?session.LookupGuild(GuildWelcome!.Ticket,banner.Profile.Tag,false):null;
                        await stream.WriteAsync(packet,token);
                        if(verification is not null)await stream.WriteAsync(verification,token);
                    }
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.GuildRegister)
                {
                    if(PrepareRegistration(input,session) is {} register)await stream.WriteAsync(register,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.GuildLeave)
                {
                    if(PrepareGuildDeparture(input,session) is {} leavePacket)await stream.WriteAsync(leavePacket,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.GuildApprove)
                {
                    if(PrepareGuildApproval(input,session) is {} approval)await stream.WriteAsync(approval,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.GuildApply){await DispatchGuildApplication(input,stream,session,token);changed?.Invoke(this);continue;}
                if(input.Kind is CommandKind.GuildOpen or CommandKind.GuildLookup or CommandKind.GuildMembers)
                {
                    if(guildOpen.Command==input && !guildOpen.Sent && GuildContext(input) && !HumanVerificationRequired)
                    {
                        guildOpen.MarkSent(NowMilliseconds);
                        if(input.Kind==CommandKind.GuildOpen)await stream.WriteAsync(session.OpenGuildMaster(input.Value),token);
                        else if(GuildWelcome is {} guild && guildTag is {} tag)
                            await stream.WriteAsync(session.LookupGuild(guild.Ticket,tag,input.Kind==CommandKind.GuildMembers),token);
                    }
                    continue;
                }
                if(input.Kind is CommandKind.SkillTrainerOpen or CommandKind.SkillLearn or CommandKind.SkillForget)
                {
                    if(DispatchSkillTrainer(input,session,out var trainerPacket) && trainerPacket is not null)await stream.WriteAsync(trainerPacket,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.LuckyCharm){await DispatchLuckyCharm(input,stream,session,token);changed?.Invoke(this);continue;}
                if(input.Kind==CommandKind.WhisperRefusal)
                {
                    if(DispatchWhisperRefusal(input,session) is {} refusal)await stream.WriteAsync(refusal,token);
                    continue;
                }
                if(input.Kind==CommandKind.Chat)
                {await DispatchChat(input,stream,session,token);changed?.Invoke(this);continue;}
                if(input.Kind==CommandKind.GlobalChat)
                {await DispatchGlobalChat(input,stream,session,token);changed?.Invoke(this);continue;}
                if(input.Kind==CommandKind.QuestClass)
                {await DispatchQuestClass(input,stream,session,token);changed?.Invoke(this);continue;}
                if(input.Kind is CommandKind.BankOpen or CommandKind.BankTransfer or CommandKind.BankLockerUpgrade)
                {await DispatchBank(input,stream,session,token);changed?.Invoke(this);continue;}
                if(input.Kind==CommandKind.SwitchLoadout)
                {
                    if(DispatchLoadout(input,session) is {} packet)await stream.WriteAsync(packet,token);
                    changed?.Invoke(this);continue;
                }
                var combatInput=input.Kind is CommandKind.Attack or CommandKind.Move or CommandKind.Face;
                if(input.Kind!=CommandKind.Inspect && (combatInput?CombatTransferBusy:InventoryTransferBusy))continue;
                if(input.Kind==CommandKind.StatPoint)
                {
                    if(input!=pendingTraining)continue;
                    if(!TrainingReady || input.Generation!=SceneRevision || trainingAllocation is not {} allocation
                        || Attributes!=trainingAttributes || Points!=trainingPoints)
                    {if(!trainingSent)ExpireTraining(long.MaxValue);changed?.Invoke(this);continue;}
                    trainingSent=true;trainingDeadline=NowMilliseconds+10000;
                    await stream.WriteAsync(session.SpendStatPoints(allocation),token);
                    changed?.Invoke(this);continue;
                }
                if(CutsceneInputLocked && !(input.Kind==CommandKind.Move && CutsceneAllowsWalking))continue;
                if(input.Kind==CommandKind.QuestAbandon)
                {
                    if(!Entered || TransitionPending || questJournalStale || input.Generation!=SceneRevision
                        || QuestJournal?.Entries.Any(q=>q.QuestId==input.Value && q.StateId==input.Amount)!=true)
                    {PendingAbandonQuestId=null;QuestJournalStatus="Quest changed. Open Quests and try again.";changed?.Invoke(this);continue;}
                    abandonSent=true;abandonDeadline=NowMilliseconds+WorldRequestTimeouts.JournalMilliseconds;
                    await stream.WriteAsync(session.AbandonQuest(input.Value),token);
                    journalRefreshDue=NowMilliseconds+300;changed?.Invoke(this);continue;
                }
                if (!Entered || TransitionPending || Player is not { } player) continue;
                if(input.Kind==CommandKind.Move && input.Generation!=movementGeneration)continue;
                if(input.Kind==CommandKind.ItemUse)
                {
                    if(ItemType(pendingUseItem?.ItemId??0)!=useType || !SpecialItemReady(useType,pendingUseItem?.ItemId??0) || !ItemUsePending || input.Item!=pendingUseItem || input.Generation!=SceneRevision || !ItemUseReady || (useType==32 && !CureEquipmentReady)
                        || useType==8 && (useClass==0? !ResetReady || itemEffectTarget?.Invoke(pendingUseItem?.ItemId??0)!=0
                            :input.Value!=useClass || itemEffectTarget?.Invoke(pendingUseItem?.ItemId??0)!=1 || ClassResetAllowed?.Invoke(useClass)!=true || ConfirmedClassId!=classResetBaseline)
                        || useType==34 && itemEffectTarget?.Invoke(pendingUseItem?.ItemId??0)!=useDocumentGraphic
                        || useType==35 && itemEffectTarget?.Invoke(pendingUseItem?.ItemId??0)!=useSound
                        || useType==45 && OwnPlayerEffectActive
                        || useType==40 && (useFront is null || useFrontMovementGeneration!=movementGeneration || useFront.Item!=pendingUseItem || !FrontItemCurrent(useFront))
                        || useType==33 && (useText is null || WorldTextItem.Validate(useText) is not null || itemEffectTarget?.Invoke(pendingUseItem?.ItemId??0)!=useTextEffect)
                        || Inventory!.Entries.SingleOrDefault(e=>e.Descriptor==pendingUseItem)?.Amount!=useAmount)
                    {FailItemUse();changed?.Invoke(this);continue;}
                    useSent=true;
                    await stream.WriteAsync(useText is not null?session.UseTextItem(pendingUseItem!,useText):useClass>0?session.ResetClass(pendingUseItem!,useClass):session.UseItem(pendingUseItem!),token);
                    changed?.Invoke(this);continue;
                }
                if((EquipmentPending || ItemUsePending) && input.Kind is CommandKind.Move or CommandKind.Attack or CommandKind.Pickup)continue;
                if(input.Kind==CommandKind.Emote)
                {
                    emoteQueued=false;
                    if(input.Generation==SceneRevision && EmoteEligible && NowMilliseconds>=nextEmote && Player is {} emoter)
                    {
                        nextEmote=NowMilliseconds+WorldEmote.DurationMilliseconds;
                        await stream.WriteAsync(session.Emote(input.Value),token);
                        actors[playerId]=emoter with {Emote=new(input.Value,NowMilliseconds)};
                        changed?.Invoke(this);
                    }
                    continue;
                }
                if(input.Kind==CommandKind.Posture)
                {
                    if(PosturePending && input.Generation==SceneRevision && Player is {Hp:>0,Downed:false} resting)
                    {
                        if(pendingChair is {} chair)
                        {
                            if(resting.Sitting || IsOccupied(chair.X,chair.Y) || CanSitOnChair?.Invoke(resting.X,resting.Y,chair.X,chair.Y)!=true)
                            {postureDeadline=0;pendingChair=null;PostureStatus="This seat is unavailable.";changed?.Invoke(this);continue;}
                            await stream.WriteAsync(session.SetSitting(true,chair.X,chair.Y,chair:true),token);
                        }
                        else await stream.WriteAsync(session.SetSitting(input.Value==1,resting.X,resting.Y,chair:resting.ChairSitting),token);
                    }
                    continue;
                }
                if((PosturePending || Player is {Sitting:true}) && input.Kind is CommandKind.Move or CommandKind.Attack or CommandKind.Face)continue;
                if(input.Kind==CommandKind.Fishing)
                {
                    if(PrepareFishing(input,session) is {} fishingPacket)await stream.WriteAsync(fishingPacket,token);
                    continue;
                }
                if(input.Kind==CommandKind.Transport)
                {
                    if(input.Generation==SceneRevision && this.transportNpc==input.Value && npcs.TryGetValue(input.Value,out var transportNpc)
                        && transportNpc.DiedMilliseconds is null && canTransport?.Invoke(transportNpc.DefinitionId)==true)
                        await stream.WriteAsync(session.RequestTransport(input.Value),token);
                    continue;
                }
                if(input.Kind==CommandKind.Travel)
                {
                    if(input.Generation==SceneRevision && Transport is {} listing && input.Value>=0 && input.Value<listing.Options.Count
                        && listing.CanSelect(input.Value,Inventory))
                        await stream.WriteAsync(session.SelectTransport(listing,input.Value),token);
                    Transport=null;changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.SkillUse)
                {
                    if(DispatchSkillUse(input,session) is {} cast)
                    {
                        if(DashPending)changed?.Invoke(this); // Publish local Dash before awaiting the socket.
                        await WriteSkillUseAsync(stream,session,cast,token);
                    }
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.Skills)
                {
                    if(input.Generation!=SceneRevision)continue;
                    if(SkillsPending && Entered && !TransitionPending && !CutsceneInputLocked)
                        await WriteSkillRefreshAsync(stream,session,token);
                    else InterruptSkills();
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.QuestHistory)
                {
                    if(input.Generation!=SceneRevision)continue;
                    if(QuestHistoryPending && Entered && !TransitionPending && !CutsceneInputLocked)
                        await stream.WriteAsync(session.RequestQuestJournal(2),token);
                    else InterruptQuestHistory();
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.Journal)
                {
                    await stream.WriteAsync(session.RequestQuestJournal(),token);
                    journalDeadline=NowMilliseconds+WorldRequestTimeouts.JournalMilliseconds;changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.ShopCraft)
                {
                    if(input.Generation!=shopGeneration || Shop is not {} craftShop)continue;
                    if(!CanCraft(input.Value))
                    {ShopPending=false;ShopStatus="Ingredients changed. Select the recipe again.";changed?.Invoke(this);continue;}
                    shopCraft=new ShopCraftTransaction(craftShop.Recipes[input.Value],Inventory!);
                    shopDeadline=NowMilliseconds+WorldRequestTimeouts.ShopMilliseconds;
                    shopTradeInFlight=true;
                    await stream.WriteAsync(session.ShopCraft(input.Value,craftShop.Recipes[input.Value].ItemId,craftShop.SessionId),token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.ShopTrade)
                {
                    if(input.Generation!=shopGeneration || Shop is not {} shop || input.Item is not {} item)continue;
                    if(!CanTrade(input.Value==1,item,input.Amount))
                    {ShopPending=false;ShopStatus="Inventory changed. Select the item again.";changed?.Invoke(this);continue;}
                    shopDeadline=NowMilliseconds+WorldRequestTimeouts.ShopMilliseconds;
                    shopTradeInFlight=true;
                    await stream.WriteAsync(session.ShopTrade(input.Value==1,item,input.Amount,shop.SessionId),token);changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.ShopOpen)
                {
                    if(input.Generation!=shopGeneration || shopNpc!=input.Value || !npcs.TryGetValue(input.Value,out var merchant)
                        || merchant.DiedMilliseconds is not null || canShop?.Invoke(merchant.DefinitionId)!=true)continue;
                    Harvest.Cancel();pendingDoorStep=null;shopDeadline=NowMilliseconds+WorldRequestTimeouts.ShopMilliseconds;
                    shopOpenInFlight=true;
                    await stream.WriteAsync(session.OpenShop(input.Value),token);changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.Talk)
                {
                    if(input.Generation!=dialogueGeneration)continue;
                    talkQueued=false;
                    if(!npcs.TryGetValue(input.Value,out var npc) || npc.DiedMilliseconds is not null || !CanRequestConversation(npc.DefinitionId,input.Amount))
                    {FinishConversationDiagnostic("not-dispatched");continue;}
                    Harvest.Cancel();QuestDialogue=null;dialogueNpc=npc.Id;dialogueNpcDefinition=npc.DefinitionId;
                    dialogueNoticeRevision=ServerNoticeRevision;BeginDialogueWait("Waiting for dialogue…",quiet:true);
                    conversationDiagnostic?.WriteStarted(NowMilliseconds);
                    await stream.WriteAsync(session.TalkToNpc(npc.Id,input.Amount),token);
                    conversationDiagnostic?.WriteCompleted(NowMilliseconds);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.QuestSelect)
                {
                    if(input.Generation!=dialogueGeneration || dialogueNpc is not {} npcId || !ReferenceEquals(input.Dialogue,QuestDialogue))continue;
                    await stream.WriteAsync(session.TalkToNpc(npcId,input.Value),token);
                    QuestDialogue=null;dialogueLinkedQuest=input.Value;BeginDialogueWait("Loading quest…");
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.QuestReply)
                {
                    if(input.Generation!=dialogueGeneration || input.Dialogue is not {} dialog || !ReferenceEquals(dialog,QuestDialogue))continue;
                    await stream.WriteAsync(session.ReplyToQuest(dialog,input.Value<0?null:input.Value),token);
                    questClassContext=dialog;
                    journalRefreshDue=NowMilliseconds+300;
                    QuestDialogue=null;awaitingInitialDialogue=false;DialogueStatus=null;dialogueDeadline=NowMilliseconds+WorldRequestTimeouts.DialogueMilliseconds;
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.InspectCompletedQuests)
                {
                    if(input.Generation!=SceneRevision || inspectedCompletedPending!=input.Value)continue;
                    if(Entered && !TransitionPending && !CutsceneInputLocked && Paperdoll?.PlayerId==input.Value)
                    {
                        inspectedCompletedSent=true;
                        await stream.WriteAsync(session.InspectCompletedQuests(input.Value),token);
                    }
                    else ClearInspectedCompletedQuests();
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.Inspect)
                {
                    if(NowMilliseconds<nextInspection || !actors.ContainsKey(input.Value))continue;
                    await stream.WriteAsync(session.InspectPaperdoll(input.Value),token);
                    nextInspection=NowMilliseconds+1000;
                    continue;
                }
                // An opening conversation is a read request, not a movement
                // lock. Keep receiving its reply while the player walks/turns.
                if(MovePending && input.Kind==CommandKind.Attack && input.Generation<0)
                {BufferAttackUntilMovement(input.TraceId);continue;}
                if(MovePending && !(input.Kind==CommandKind.Move && PredictLocalMovement && MovementWindowAvailable) || shopNpc is not null || QuestDialogue is not null
                    || DialogueStatus is not null && input.Kind is not (CommandKind.Move or CommandKind.Face))continue;
                if(input.Kind is CommandKind.Move or CommandKind.Face)Harvest.Cancel();
                if(input.Kind==CommandKind.Pickup)
                {
                    if(PendingPickup is not null || InventoryUnsupported || Inventory is null || !groundItems.TryGetValue(input.Value,out var item)
                        || Math.Abs(player.X-item.X)+Math.Abs(player.Y-item.Y)>1)continue;
                    await stream.WriteAsync(item.IsQuestItem?session.PickUpQuestMapItem(item.Id,item.X,item.Y):session.PickUpItem(item.Id),token);
                    pendingQuestPickup=item.IsQuestItem?item:null;
                    Harvest.Cancel();ConfirmedHarvest=null;PendingPickup=item.Id;ConfirmedPickup=null;PickupStatus="Picking up…";
                    pickupDeadline=SessionDelay(WorldRequestTimeouts.Pickup,token);
                    changed?.Invoke(this);continue;
                }
                if(input.Kind==CommandKind.Face)
                {
                    if(player.Direction!=direction)
                    {
                        await stream.WriteAsync(session.Face(direction),token);
                        actors[playerId]=player with {Direction=direction,AttackStartedMilliseconds=null,CastStartedMilliseconds=null};
                        changed?.Invoke(this);
                    }
                    continue;
                }
                if (input.Kind == CommandKind.Attack)
                {
                    var now = NowMilliseconds;
                    if (player.Hp <= 0 || now-lastAttack < AttackIntervalMilliseconds) continue;
                    AttackStatus=AttackRestriction?.Invoke(player);
                    if(AttackStatus is not null){changed?.Invoke(this);continue;}
                    // Official 0.4.58 0x4e439e cancels the old gathering timer
                    // before each permitted explicit swing (including held input).
                    Harvest.Cancel();
                    lastAttack = now; // Reserve readiness before an asynchronous write can yield.
                    ActionLatency?.Sent(input.TraceId,NowMilliseconds);
                    await stream.WriteAsync(session.Attack(player.Direction),token);
                    ActionLatency?.Written(input.TraceId,NowMilliseconds);
                    AttackPacketsSent++;
                    if(harvestTarget?.Invoke(player) is {} resource && CanAttemptResource(resource))
                    {
                        Harvest.Begin(resource,player,SceneRevision,now);
                        ConfirmedHarvest=null;ConfirmedPickup=null;PickupStatus=null;
                    }
                    actors[playerId]=player with {AttackStartedMilliseconds=now,CastStartedMilliseconds=null};
                    AttackSound(player);
                    StartAttackRay(player,now);
                    changed?.Invoke(this);
                    continue;
                }
                if(player.Hp<=0 || player.Sitting)continue;
                var confirmedPlayer=player;
                if(PredictLocalMovement && predictedSteps.Count>0)
                {
                    var previous=predictedSteps[^1];player=player with {X=previous.X,Y=previous.Y,Direction=previous.Direction};
                }
                if (canWalk == null || !(canLeave?.Invoke(player.X,player.Y) ?? (canWalk(player.X,player.Y) || canOpenDoor?.Invoke(player.X,player.Y)==true))) continue;
                var x = player.X + (direction == 1 ? -1 : direction == 3 ? 1 : 0);
                var y = player.Y + (direction == 2 ? -1 : direction == 0 ? 1 : 0);
                var terrainLegal=canWalk(x,y) && canStep?.Invoke(player.X,player.Y,x,y)!=false;
                var mapGhostWalk=session.SupportsPlayerGhosting && AllowsPlayerGhostWalk;
                var heldGhostStep=false;
                var ghostingNotice=GhostingNoticeRevision;
                if(!mapGhostWalk && terrainLegal && input.AllowGhosting && predictedSteps.Count==0 && session.SupportsPlayerGhosting)
                    heldGhostStep=CanGhostPlayer(x,y,direction);
                else playerGhosting.Clear();
                if(ghostingNotice!=GhostingNoticeRevision)changed?.Invoke(this);
                if (!terrainLegal || !heldGhostStep && IsWalkOccupied(x,y,mapGhostWalk))
                {
                    if(predictedSteps.Count>0)continue;
                    if(player.Direction!=direction)
                    {
                        await stream.WriteAsync(session.Face(direction),token);
                        // Like the desktop turn path, update facing after the write.
                        // No displacement and no movement-confirmation deadline.
                        actors[playerId]=confirmedPlayer with {Direction=direction,CastStartedMilliseconds=null};
                        changed?.Invoke(this);
                    }
                    if(input.Generation!=movementGeneration)continue;
                    if(!Doors.IsOpen(x,y))doorBlocked?.Invoke(x,y);
                    if(!IsOccupied(x,y) && canInteractPortal?.Invoke(x,y)==true && !Doors.IsOpen(x,y)
                        && NowMilliseconds>=nextDoorRequest)
                    {
                        await stream.WriteAsync(session.InteractPortal(x,y),token);
                        nextDoorRequest=NowMilliseconds+1000;
                        // This is an interaction, not an opening acknowledgement or a step.
                        continue;
                    }
                    if (!IsOccupied(x,y) && canOpenDoor?.Invoke(x,y)==true && !Doors.IsOpen(x,y)
                        && NowMilliseconds>=nextDoorRequest)
                    {
                        await stream.WriteAsync(session.OpenDoor(x,y),token);
                        pendingDoorStep=(player.X,player.Y,direction,NowMilliseconds+2000);
                        nextDoorRequest=NowMilliseconds+1000;
                    }
                    continue;
                }
                // Recheck after any asynchronous facing/door work and reserve before
                // writing: a slow socket must not admit more steps.
                if(input.Generation!=movementGeneration || !WalkCadenceReady)continue;
                if(PredictLocalMovement)
                {
                    if(predictedSteps.Count>=PredictedMovementLimit)continue;
                    if(predictedSteps.Count>0 && (predictionAllowed?.Invoke(x,y)!=true && predictionEntryAllowed?.Invoke(x,y)!=true || (x,y)==(confirmedPlayer.X,confirmedPlayer.Y)
                        || predictedSteps.Any(step=>step.X==x && step.Y==y)))continue;
                }
                // Server pacing applies even when replies arrive immediately and
                // presentation prediction is disabled (for example, the farmer).
                var ghostStep=mapGhostWalk || heldGhostStep;
                lastWalkSent=NowMilliseconds;
                if(PredictLocalMovement)RecordPredictedStep(x,y,direction,!ghostStep && predictionAllowed?.Invoke(x,y)==true);
                MovePending = true;
                pendingMoveDestination=(x,y);
                actors[playerId]=confirmedPlayer with {CastStartedMilliseconds=null};
                playerGhosting.Clear();
                ActionLatency?.Sent(input.TraceId,NowMilliseconds);
                await stream.WriteAsync(ghostStep?session.GhostWalk(direction,x,y):session.Walk(direction,x,y),token);
                ActionLatency?.Written(input.TraceId,NowMilliseconds);
                if(StepSound?.Invoke(player.X,player.Y,x,y) is {} stepSound)Sound(stepSound);
                PresentSplashStep(playerId,x,y);
                PresentSurfaceStep(x,y);
                PresentFootprint(playerId,player.X,player.Y,direction);
                UpdateTerrainPress(player.X,player.Y,x,y);
                MovementRecoveryPending=false;
                if(!PredictLocalMovement)moveDeadline=SessionDelay(TimeSpan.FromMilliseconds(Math.Max(1,lastWalkSent+(long)WorldRequestTimeouts.Movement.TotalMilliseconds-NowMilliseconds)),token);
                else if(predictedSteps.Count==1 && PredictedMovementDeadline is {} movementDue)
                    moveDeadline=SessionDelay(TimeSpan.FromMilliseconds(Math.Max(1,movementDue-NowMilliseconds)),token);
                requestedDirection = direction;
                changed?.Invoke(this);
                continue;
            }
            var frame = await reading;
            TrafficMeter?.Receive(frame.Length+2);
            // Map preparation may own the stream until its file arrives. Do not prefetch a competing read.
            pipeline?.DecodeStarted();
            var body = session.Decode(frame);
            var timingId=pipeline?.Decoded()??0;
            var predictionBefore=predictionRevision;
            try
            {
                if (body.Length < 2) throw new InvalidDataException("Truncated world packet.");
                var opcode = (body[0],body[1]);
                PacketCounts[opcode] = PacketCounts.GetValueOrDefault(opcode)+1;
                if (body[0] == 21 && body[1] == 1)
                    await stream.WriteAsync(session.AnswerKeepalive(body),token);
                else if (RechargedSession.IsSynchronizationRequest(body))
                    await stream.WriteAsync(session.Synchronize(),token);
                else if (body[0] == 5 && body[1] == 30)
                {
                    if (Entered) throw new InvalidDataException("Duplicate world entry completion.");
                    session.CompleteWorldEntry(body);
                    await stream.WriteAsync(session.ConfirmWorld(),token);
                    Entered = true;
                    journalRefreshDue=NowMilliseconds+300;
                    changed?.Invoke(this);
                }
                else if (ApplyObserved(body,pipeline,timingId))
                {
                    if(TakeVerificationResponse(session) is {} verificationReply)
                    {await stream.WriteAsync(verificationReply,token);VerificationResponseSent();}
                    // Position recovery settles the old request; it does not retain
                    // a destination whose enemies/occupancy may have changed.
                    // Both held input and automation must choose from fresh state.
                    if(!MovePending)MovementRecoveryPending=false;
                    if (body[0] == 3 && body[1] == 216 && PendingTransition is {} transition)
                    {
                        // Apply drains stale input. Retain the one pending
                        // readiness waiter; the command branch rearms a signal
                        // that completed for an item discarded by the transition.
                        changed?.Invoke(this); // Cancel held input before loading/acknowledging.
                        using var preparation = CancellationTokenSource.CreateLinkedTokenSource(token);
                        preparation.CancelAfter(WorldRequestTimeouts.Area);
                        if (transition.Kind == 2)
                        {
                            if (prepareMap == null) throw new IOException("Destination map loading is unavailable.");
                            await prepareMap(transition,preparation.Token);
                        }
                        await stream.WriteAsync(session.AcceptMapTransition(transition),token);
                        transitionDeadline = SessionDelay(WorldRequestTimeouts.Area,token);
                    }
                    // Complete the originally requested step after opening, even if the touch was released.
                    // A newer input, map change, displaced player or delayed acknowledgement cancels it.
                    if(body[1]==213 && pendingDoorStep is {} pending)
                    {
                        var dx=pending.Direction==1?-1:pending.Direction==3?1:0;
                        var dy=pending.Direction==2?-1:pending.Direction==0?1:0;
                        if(Doors.IsOpen(pending.X+dx,pending.Y+dy))pendingDoorStep=null;
                        if(!command.IsCompleted && !TransitionPending && !MovePending && Player is {} atDoor
                            && atDoor.X==pending.X && atDoor.Y==pending.Y && atDoor.Direction==pending.Direction
                            && NowMilliseconds<=pending.Until && Doors.IsOpen(pending.X+dx,pending.Y+dy))
                            RequestMove(pending.Direction);
                    }
                    // Publish decoded combat before auxiliary refresh writes can yield.
                    // Outcomes are authoritative already; unrelated inspection I/O must
                    // not hold back HP bars or hit feedback.
                    var combatPublished=body[1]==220 && body[0] is 35 or 46;
                    if(combatPublished)changed?.Invoke(this);
                    if(TakeBoardWriteVerification(session) is {} boardVerification)await stream.WriteAsync(boardVerification,token);
                    if(titleRefreshDue)
                    {
                        titleRefreshDue=false;
                        await stream.WriteAsync(session.InspectPaperdoll(playerId),token);
                    }
                    if(classResetRefreshDue)
                    {
                        classResetRefreshDue=false;
                        await stream.WriteAsync(session.InspectPaperdoll(playerId),token);
                        classResetRefreshSent=true;
                    }
                    if(cureRefreshDue)
                    {
                        cureRefreshDue=false;
                        await stream.WriteAsync(session.RequestAppearances([playerId],[]),token);
                        await stream.WriteAsync(session.InspectPaperdoll(playerId),token);
                        cureRefreshSent=true;
                    }
                    if(hairRefreshDue)
                    {
                        hairRefreshDue=false;
                        await stream.WriteAsync(session.RequestAppearances([playerId],[]),token);
                        hairRefreshSent=true;
                    }
                    if(equipmentRefresh || confirmedEquipmentProfileRefresh && !EquipmentPending)
                    {
                        if(equipmentRefresh)
                            await stream.WriteAsync(session.RequestAppearances([playerId],[]),token);
                        equipmentRefresh=confirmedEquipmentProfileRefresh=false;
                        await stream.WriteAsync(session.InspectPaperdoll(playerId),token);
                    }
                    if (TakeAppearanceRequest(session) is {} request)
                    {
                        try { await stream.WriteAsync(request,token); }
                        finally { CryptographicOperations.ZeroMemory(request); }
                    }
                    if(!combatPublished)changed?.Invoke(this);
                }
            }
            finally {
                pipeline?.Processed(timingId);
                if(PredictLocalMovement && predictionRevision!=predictionBefore && PredictedMovementDeadline is {} due)
                    moveDeadline=SessionDelay(TimeSpan.FromMilliseconds(Math.Max(1,due-NowMilliseconds)),token);
                if(PendingPickup is null)pickupDeadline=noDeadline; if(!TransitionPending)transitionDeadline=noDeadline; if(!MovePending)moveDeadline=noDeadline; CryptographicOperations.ZeroMemory(frame); CryptographicOperations.ZeroMemory(body); }
            reading = EoWire.ReadFrameAsync(stream,token,frameReceived);
            if(work.YieldAfterNetwork())await Task.Yield();
        }
        }
        finally {EndCombatSlot(null);EquippedCombatSkills=null;ResetWorldServices();EndAuctionSelling("Session ended; check My Listings before listing again.");WorldRefreshPending=false;EndGift("Session ended; reconcile pending collection.");InterruptAuctionBuy("Session ended; reconcile pending purchase.");EndAuction("Session ended.");bufferedFace=null;EndItemLookup("Session ended.");FinishSkillDiagnostic(dashDiagnostic,"session-ended");FinishSkillDiagnostic(skillsDiagnostic,"session-ended");ActionLatency?.CancelOtherScenes(int.MinValue);ClearVerificationAnswer();ClearPredictedMovement();queuedAttacks=0;MovementRecoveryPending=false;Entered=false;MovePending=false;pendingMoveDestination=null;requestedDirection=null;session.PacketReceived-=ObserveDiagnosticPacket;FinishConversationDiagnostic("session-ended");InterruptRecruiter(true);departure=null;departureDeadline=0;departureSent=false;SetGuildRank(null);OwnGuildTag=null;InterruptGuild();registration=null;application=null;applicationDeadline=0;applicationSent=admissionConfirmed=false;EndGuildEdit(null);discardMemberReply=false;untaggedGuildStatusAmbiguous=false;InterruptBank();GuideChatAllowed=false;AdministrativeRank=0;EndSocialEdits();InterruptPartyControl(true);InterruptPartyInvitation(true);InterruptParty();InterruptOnlinePlayers();InterruptItemUse();InterruptLuckyCharm();InterruptSkillTrainer();InterruptBoard();InterruptChest();InterruptQuestHistory();ClearInspectedCompletedQuests();InterruptSkills();InterruptChat();ChatSelfMuted=false;EndGlobalChat();ambientGroups.Clear();ClearCutscene();CancelMovementIntent();}
    }
}
