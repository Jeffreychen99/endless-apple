using System.Text;

namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    // Null means unhandled; false remains a handled packet without an applied update.
    private bool? ApplyTransitionsPackets(ReadOnlySpan<byte> packet)
    {
        if (packet[0] == 3 && packet[1] == 216)
        {
            var transition = RechargedMapTransition.Parse(packet);
            var sameMap=transition.Kind==0 || transition.MapId==CurrentMapId;
            var retainedSceneNpcs=sameMap?npcs.Values.Where(n=>n.MapLocal).ToArray():Array.Empty<WorldNpc>();
            WorldRefreshPending=false;
            if (TransitionPending && !awaitingRefreshActor) throw new InvalidDataException("Overlapping map transitions.");
            InterruptPartyControl(false);InterruptPartyInvitation(false);InterruptOnlinePlayers();InterruptTraining();InterruptChat();InterruptGlobalChatQueue();InterruptSkills();InterruptSkillTrainer();InterruptQuestHistory();ClearInspectedCompletedQuests();
            EntryNews=null;ResetChannels();CloseInstrument();instrumentSounds.Clear();CloseGroupSettings();CloseWaypoints();CloseUpcomingEvents();CloseLootBox();CloseJukebox();MusicCue=null;CloseDungeonBoard();CloseBounties();ClearDevices();DropHistory=null;ClearBossBars();scoreboard=null;Defeat=null;questReward=null;questTaskUntil=0;ClearEventMessages();CloseClassProgress();socialPanelOpen=false;collectNpcCommand=null;CloseNpcDesk();ResetWedding();CloseLawyer();CloseInn();CloseSpawnRegistration();CloseBarber();ClearCutscene();DismissDialogue();DismissShop();InterruptLocker();InterruptChest();InterruptRecruiter(false);InterruptGuild();InterruptBank();InterruptBoard();journalRequested=false;journalDeadline=0;
            InterruptLuckyCharm();BeginItemUseTransition();
            transitionPlayer=Player??transitionPlayer;awaitingRefreshActor=false;
            PendingTransition = transition;
            if(transition.Kind==2){serverPlayerGhostWalk=false;MapLight=null;MapProgress=null;TrapPulseUntil=0;TrapPhaseReceived=false;ambientGroups.Clear();}
            GroundItemIssue=null;NpcSpeechIssue=null;SkillChantIssue=null;
            Transport=null;TransportIssue=null;transportNpc=null;travelQueued=false;transportDeadline=0;
            ClearFishingRequest();FishingStatus=null;FishingCatch=null;
            ClearPredictedMovement();
            SceneRevision++;
            gameplaySounds.Clear();pendingChair=null;postureDeadline=0;PostureStatus=null;Harvest.Cancel();ResourceAmounts.Clear();depletedResources.Clear();ConfirmedHarvest=null;actors.Clear();playerPresences.Clear(); npcs.Clear();foreach(var localNpc in retainedSceneNpcs)npcs[localNpc.Id]=localNpc;npcPresences.Clear(); groundItems.Clear();questMapItemId=63003;pendingQuestPickup=null; Doors.Clear(); InterruptTransfers(); PendingPickup=null;PickupStatus=null;ConfirmedPickup=null;nextDoorRequest=0;pendingDoorStep=null;
            ClearAppearanceRecovery();
            LastSingleNpcAppearance=null;
            SceneNpcAppearancePackets=0;SceneNpcAppearanceRecords=0;SceneNpcVisibilityUpdates=0;LastVisibleNpcIds=[];
            requestedDirection = null; MovePending = false;
            while (moves.Reader.TryRead(out var discarded))
                if(discarded.Kind==CommandKind.Ping){ResetPing();ReportPing("Ping canceled during the map change.");}
                else if(discarded.Kind==CommandKind.StatusPing)CancelQueuedStatusPing();
                else if(discarded.Kind==CommandKind.Attack)queuedAttacks=Math.Max(0,queuedAttacks-1);
            return true;
        }
        if (packet[0] == 22 && packet[1] == 216 && PendingTransition is {} pending)
        {
            pending.ValidateCompletion(packet);
            if(pending.Kind==2)
            {
                if(worldWireVersion==RechargedWireVersion.Current0459)
                {
                    switches.EnterMap(packet[19..],NowMilliseconds);
                    SetMapProgress(EoWire.Number(packet.Slice(7,1)),EoWire.Number(packet.Slice(10,2)),EoWire.Number(packet.Slice(8,2)));
                }
                if(EoWire.Number(packet.Slice(16,1)) is >=0 and <=3 and var phase)WorldLightPhase=phase;
                if(worldWireVersion==RechargedWireVersion.Current0459)
                {
                    var weatherKind=EoWire.Number(packet.Slice(17,1));
                    // A zero completion value leaves the destination map's authored weather in effect.
                    serverWeather=weatherKind==0?null:new(weatherKind,EoWire.Number(packet.Slice(18,1)));
                }
            }
            if (pending.Kind == 2) CurrentMapId = pending.MapId;
            PendingTransition = null;
            // Official54c688/54cd5a releases deferred preludes at map completion,
            // even when no subsequent NPC appearance packet is sent.
            cutscene?.Ready(NowMilliseconds);
            // The server can send destination appearances before 22/216. They
            // belong to the scene begun by 3/216 and must survive confirmation.
            awaitingMapPlayer = Player == null;
            // Some destinations omit our actor from their initial appearance batch.
            // Request it explicitly; never infer arrival coordinates from a portal.
            if(awaitingMapPlayer)missingPlayers=[playerId];
            ReconcileTeleportUse();
            return true;
        }
        return null;
    }
}
