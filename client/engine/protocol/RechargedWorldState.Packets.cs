using System.Text;

namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    // Order is intentional: overlapping optional packet families keep first-match precedence.
    private bool ApplyPacket(ReadOnlySpan<byte> packet)
    {
        if (packet.Length < 2) throw new InvalidDataException("Truncated world packet.");
        if(worldWireVersion==RechargedWireVersion.Current0459)
        {
            if(packet[0]==35 && packet[1]==246)return ApplyServerSound(packet[2..]);
            if(packet[0]==ChatFilterPolicyAction && packet[1]==ChatFilterPolicyFamily)return ApplyChatFilterPolicy(packet[2..]);
            if(packet[0]==PlayerGhostModeAction && packet[1]==PlayerGhostModeFamily)return ApplyPlayerGhostMode(packet[2..]);
            if(packet[1]==30 && packet[0]==22)return ReceiveEntryNews(packet[2..]);
            if(packet[1]==217 && packet[0]==38)return ReceiveChannels(packet[2..]);
            if(packet[1]==217 && packet[0]==21)return ReceiveChannelMode(packet[2..]);
            if(packet[1]==217 && packet[0]==2)return ReceiveChannelRefusal(packet[2..]);
            if(packet[1]==215 && packet[0]==21)return ReceiveMechanism(packet[2..]);
            if(packet[1]==216 && packet[0] is 241 or 242)return switches.Apply(packet[0],packet[2..]);
            if(packet[1]==MapPortalFamily)return ReceiveMapMarkers(GroundDeviceKind.Portal,packet[0],packet[2..]);
            if(packet[1]==233 && packet[0]==13)return ReceiveMapMarkers(GroundDeviceKind.Grave,packet[0],packet[2..]);
            if(packet[1]==4 && packet[0] is 21 or 27 or 241)return ReceiveWorldRefresh(packet[0],packet[2..]);
            if(packet[1] is 60 or 70 && packet[0] is 17 or 22 or 27 or 30 or 38 or 45)return ReceiveStatuses(packet[1]==60,packet[0],packet[2..]);
            if(packet[1]==225 && packet[0]==240)return ReceiveGroupSettings(packet[2..]);
            if(packet[1]==221 && packet[0] is 38 or 34 or 35)return ReceiveWaypoints(packet[0],packet[2..]);
            if(packet[1]==56 && packet[0] is 9 or 40)return ReceiveMapProgress(packet[0],packet[2..]);
            if(packet[1]==56 && packet[0] is 7 or 5 or 31)return ReceiveScheduledEvent(packet[0],packet[2..]);
            if(packet[1]==235 && packet[0] is 9 or 15)return ReceiveLootBox(packet);
            if(packet[1]==245 && packet[0]==12)return ReceiveInstrumentNote(packet[2..]);
            if(packet[1]==245 && packet[0] is 36 or 35 or 21 or 22 or 2)return ReceiveJukebox(packet[0],packet[2..]);
            if(packet[0]==36 && packet[1]==53)return ReceiveDungeonBoard(packet[2..]);
            if(packet[1]==140 && packet[0] is 7 or 42)return ReceiveBounties(packet);
            if(packet[0]==31 && packet[1]==59 && ReceiveCombatSlotRefusal(packet[2..]))return true;
            if(packet[1]==104 && packet[0] is 241 or 21)return ReceiveCombatSlots(packet[0],packet[2..]);
            if(packet[1] is 110 or 112 && packet[0] is 13 or 17 or 30)return ReceiveDevices(packet[1],packet[0],packet[2..]);
            if(packet[0]==242 && packet[1]==113)return ReceiveDropHistory(packet[2..]);
            if(packet[0]==241 && packet[1]==52)return ReceiveBossBar(packet[2..]);
            if(packet[1]==80 && packet[0]==55)return ReceiveHazard(packet[2..]);
            if(packet[1]==80 && packet[0]==46)return ReceiveEnvironmentalHit(packet[2..]);
            if(packet[1]==58 && packet[0]==MinigameActivityAction)return ReceiveMinigameActivity(packet[2..]);
            if(packet[1]==58 && packet[0]==241)return ReceiveArenaLayout(packet[2..]);
            if(packet[1]==58 && packet[0] is 3 or 46)return ReceiveArenaResult(packet[0],packet[2..]);
            if(packet[1]==58 && packet[0]==42)return ReceiveFlagEvent(packet[2..]);
            if(packet[1]==58 && packet[0] is 22 or 31 or 35 or 44 or 70)return ReceiveEventMessage(packet[0],packet[2..]);
            if(packet[1]==58 && packet[0] is 5 or 24 or 25 or 40 or 180)return ReceiveEventScore(packet[0],packet[2..]);
            if(ReceiveCharacterInquiry(packet[0],packet[1],packet[2..]))return true;
            if(packet[1] is 201 or 234 && ReceiveDesk(packet[1],packet[0],packet[2..]))return true;
            if(packet[0]==22 && packet[1]==224)return ApplyAppearanceChange(packet[2..]);
            if(packet[1]==227 && packet[0] is 15 or 22 && packet.Length is 42 or 55)
                ApplyAppearanceChange(packet.Slice(2,23));
            if(packet[1]==227 && packet[0]==40 && packet.Length==25)return ApplyAppearanceChange(packet[2..]);
        }
        if(packet[1]==WeddingPrompt.Family && worldWireVersion==RechargedWireVersion.Current0459)return ReceiveWedding(packet[0],packet[2..]);
        if(packet[1]==MarriageOffice.Family && worldWireVersion==RechargedWireVersion.Current0459)return ReceiveLawyer(packet[0],packet[2..]);
        if(packet[1]==WorldInn.Family && worldWireVersion==RechargedWireVersion.Current0459 && ReceiveSpawnRegistration(packet[0],packet[2..]))return true;
        if(packet[1]==WorldInn.Family && worldWireVersion==RechargedWireVersion.Current0459)return ReceiveInn(packet[0],packet[2..]);
        if(packet[1]==BarberOffer.Family && worldWireVersion==RechargedWireVersion.Current0459)return ReceiveBarber(packet[0],packet[2..]);
        if(packet[0]==243 && packet[1]==3 && worldWireVersion==RechargedWireVersion.Current0459)return ReceiveStatusPing();
        if(packet[0]==242 && packet[1]==3 && worldWireVersion==RechargedWireVersion.Current0459)return ReceivePing();
        if(packet[0]==35 && packet[1]==3)
        {
            try
            {
                var information=RechargedServerNotice.Parse(packet)!;
                ServerInformation=information with {Text=WorldQuestText.ForCharacter(information.Text,Player?.Name,Player?.Gender,ConfirmedClassId is {} classId?QuestClassName?.Invoke(classId):null)};
                ServerInformationScene=SceneRevision;ServerInformationIssue=null;CutsceneWarning=null;
                CancelMovementIntent();
            }
            catch(InvalidDataException){ServerInformationIssue="Could not read the server information.";}
            return true;
        }
        if(packet[0]==37 && packet[1]==WorldGuildWelcome.Family && worldWireVersion==RechargedWireVersion.Current0459)
            return ReceiveGuildWindowReset(packet[2..]);
        if(packet[0]==34 && packet[1]==WorldGuildWelcome.Family)return ReceiveGuildDeposit(packet[2..]);
        if(packet[0]==22 && packet[1]==WorldGuildWelcome.Family)return ReceiveActorGuild(packet[2..]);
        if(packet[0]==3 && packet[1]==WorldGuildWelcome.Family)return ReceivePersonalGuildRank(packet[2..]);
        if(packet[0]==33 && packet[1]==WorldGuildWelcome.Family)return ReceiveGuildBankBalance(packet[2..]);
        if(packet[0] is 242 or 243 && packet[1]==WorldGuildWelcome.Family)return ApplyGuildMemberChange(packet[2..],packet[0]==242);
        if(packet[0]==241 && packet[1]==WorldGuildWelcome.Family)return StartFormationWait();
        if(packet[0]==1 && packet[1]==WorldGuildWelcome.Family)return ReceiveGuildOffer(packet[2..],true);
        if(packet[0]==180 && packet[1]==WorldGuildWelcome.Family)return AcceptGuildRankTitles(packet[2..]);
        if(packet[0]==20 && packet[1]==WorldGuildWelcome.Family)return AcceptDescription(packet[2..]);
        if(packet[0]==27 && packet[1]==WorldGuildWelcome.Family)return ConfirmGuildDeparture();
        if(packet[0] is 5 or 16 && packet[1]==WorldGuildWelcome.Family)return AcceptGuildAdmission(packet[2..],formation:packet[0]==16);
        if(packet[0]==2 && packet[1]==WorldGuildWelcome.Family)return AcceptGuildStatus(packet[2..]);
        if(packet[0]==51 && packet[1]==WorldGuildWelcome.Family)return AcceptGuildMembers(packet[2..]);
        if(packet[0]==53 && packet[1]==WorldGuildWelcome.Family)return AcceptGuildInformation(packet[2..]);
        if(packet[0]==36 && packet[1]==WorldGuildWelcome.Family)return AcceptGuildWelcome(packet[2..]);
        if(ApplyHumanVerification(packet))return true;
        if(packet[0]==3 && packet[1]==113)return ApplyItemLookup(packet);
        if(ApplyLuckyCharm(packet))return true;
        if(ApplyLifeNotice(packet))return true;
        if(ApplyFishing(packet))return true;
        if(ApplyAmbientVariant(packet) || ApplyWorldLighting(packet))return true;
        if(ApplyWater(packet))return true;
        if(packet[0]==17 && packet[1]==102)return ApplyRangedTrace(packet);
        if(packet[0]==31 && packet[1]==59)return ApplySkillUseRefusal(packet);
        if(packet[0]==22 && packet[1]==80)return ApplyTileEffects(packet);
        if(packet[0]==21 && packet[1]==80)return ApplyPlayerEffects(packet);
        if(packet[0]==WorldNpcEffectNotice.DomainAction && packet[1]==220)return ApplyNpcEffects(packet);
        if(packet[1]==55)return ApplyGift(packet);
        if(packet[1]==222 && packet[0] is 241 or 242){ReconcileSocialList();return true;}
        if(packet[1]==54)return ApplyAuction(packet);
        if(packet[1]==200)return ApplyChat(packet);
        if(packet[0]==241 && packet[1]==103)return ApplySkills(packet);
        if(packet[1]==241)return ApplyLocker(packet);
        if(packet[1]==103 && ApplySkillTrainer(packet))return true;
        if(packet[1]==235)return ApplyChest(packet);
        if(packet[1]==140)return ApplyBoard(packet);
        if(packet[1]==225)return ApplyParty(packet);
        if(packet[0]==38 && packet[1]==223)return ApplyOnlinePlayers(packet);
        if(packet[0]==160 && packet[1]==57)return ApplyCutscene(packet);
        if(ApplyTransitionsPackets(packet) is {} transitionsResult)return transitionsResult;
        if(packet[0]==3 && packet[1]==214)return ApplyTicketCharge(packet);
        if(packet[0]==36 && packet[1]==214 && transportNpc is {} transportTarget)
        {
            try
            {
                var listing=WorldTransport.Parse(packet);
                if(!npcs.TryGetValue(transportTarget,out var vendor) || canTransport?.Invoke(vendor.DefinitionId)!=true){TransportIssue="Transport NPC unavailable.";return true;}
                Transport=listing with {Payment=TransportPayment?.Invoke(listing.Mode)};TransportIssue=null;transportDeadline=0;
            }
            catch(InvalidDataException){TransportIssue="Destinations unavailable. Close and try again.";transportDeadline=0;}
            return true;
        }
        if(packet[1]==239 && packet[0] is 36 or 2 or LockerUpgradeAction)return ApplyBank(packet);
        if(packet[0]==1 && packet[1]==59)return ApplySkillChant(packet);
        if(packet[0]==2 && packet[1]==59)return ApplySkillVitals(packet);
        if(packet[1]==232 && packet[0] is 38 or 100 or 241 or 242 or 243)return ApplyProgression(packet);
        if(packet[0]==2 && packet[1]==232){Experience=WorldExperience.ParseInitial(packet);return true;}
        if(packet[0]==21 && packet[1]==231)
        {
            Experience=WorldExperience.Parse(packet);
            if(Experience.Reason is 2 or 3)journalRefreshDue=NowMilliseconds+300;
            return true;
        }
        if(packet[0]==9 && packet[1]==100)return ApplyQuestMapItemSpawn(packet);
        if(packet[1]==57)return ApplyQuestPacket(packet);
        if(packet[0]==14 && packet[1]==100)return ApplyInventoryAward(packet);
        if(packet[0]==41 && packet[1]==100)return ApplyQuestPickupAward(packet);
        // Official 0x5086a5..0x5086ee displays 36/3 as a plain server warning.
        if(packet[0]==36 && packet[1]==3)
        {
            if(packet.Length is <3 or >1026)return false;
            var message=Encoding.Latin1.GetString(packet[2..]);
            if(message.Any(c=>char.IsControl(c) && c is not '\n' and not '\r' and not '\t'))return false;
            ServerNotice=message;ServerNoticeRevision++;
            if(shopNpc is not null)ShopStatus=message;
            // Generic warnings have no transaction identity. Keep an in-flight
            // mutation gated until its result or timeout; a warning may be unrelated.
            if(awaitingInitialDialogue && dialogueNpc is not null){conversationDiagnostic?.GenericNotice();DialogueStatus=null;dialogueWaitingAt=0;}
            return true;
        }
        if(packet[1]==242)return ApplyShopPacket(packet);
        if(packet[1]==236)return ApplyTrade(packet);
        if(packet[0]==44 && packet[1]==100)return ApplyDrop(packet);
        if(packet[0]==45 && packet[1]==100)return ApplyDiscard(packet);
        if(ApplyResourcesPackets(packet) is {} resourcesResult)return resourcesResult;
        if (Doors.Apply(packet)){if(Doors.NewlyOpened>0)Sound(24);return true;}
        if (packet[1] == 100 && packet[0] is 13 or 17)
        {
            IReadOnlyList<WorldGroundItem> items;
            try {items = packet[0] == 13 ? WorldGroundItem.ParseAppearance(packet) : [WorldGroundItem.ParseDrop(packet)];}
            catch(InvalidDataException e)
            {
                // An unsupported scenery update must not disconnect a healthy session.
                // Keep the prior atomic snapshot, but disallow pickup until a new scene.
                GroundItemIssue=$"{packet[0]}/100 length {packet.Length}: {e.Message}";
                return true;
            }
            if (groundItems.Count + items.Select(i => i.Id).Distinct().Count(id => !groundItems.ContainsKey(id)) > 2048)
                throw new InvalidDataException("Too many ground items.");
            foreach (var item in items)
            {
                var previous=groundItems.GetValueOrDefault(item.Id);
                var isNewDrop=packet[0]==17 && previous is null;
                groundItems[item.Id]=item with {AppearedMilliseconds=isNewDrop?NowMilliseconds:previous?.AppearedMilliseconds};
                if(isNewDrop)AnnounceGroundDrop(item,packet);
            }
            return items.Count > 0;
        }
        if(packet[0]==242 && packet[1]==227)
        {
            try
            {
                var update=WorldAttributeUpdate.Parse(packet);
                Attributes=update.Attributes;AttributeIssue=null;
                if(Player is {} actor)actors[playerId]=actor with {Hp=update.Hp,MaxHp=update.MaxHp,Tp=update.Tp,MaxTp=update.MaxTp};
                ObserveTraining(attributes:true);
            }
            catch(InvalidDataException){AttributeIssue="Some character stats could not be refreshed.";}
            return true;
        }
        if(packet[0]==2 && packet[1]==103 && ApplyStatResetRefusal(packet))return true;
        if(packet[0]==2 && packet[1]==100){if(WorldTicketCharge.Matches(packet))return ApplyTicketCharge(packet);ApplyItemUse(packet);return true;}
        if(packet[0]==31 && packet[1]==100 && DropPending && dropSent)
        {
            try
            {
                var refusal=WorldItemRefusal.Parse(packet);
                if(refusal.ItemId is {} refusedItem && refusedItem!=dropItem?.ItemId)return true;
                dropItem=null;dropDeadline=0;DropStatus=refusal.Message;
            }
            catch(InvalidDataException){FailDrop();}
            return true;
        }
        if(packet[0]==31 && packet[1]==100 && ItemUsePending && useSent)
        {
            // Current 0x5205c4: one-byte refusal reason; no quantity mutation.
            try
            {
                var refusal=WorldItemRefusal.Parse(packet);
                if(refusal.ItemId is {} refusedItem && refusedItem!=pendingUseItem?.ItemId)return true;
                pendingUseItem=null;useText=null;useTextEffect=null;useDeadline=0;ItemUseStatus=refusal.Message;
            }
            catch(InvalidDataException){FailItemUse();}
            return true;
        }
        if(packet[0]==30 && packet[1]==100)return ApplyInventoryCount(packet);
        if(packet[0]==42 && packet[1]==100)return ApplyPickup(packet);
        if (packet[0] == 27 && packet[1] == 100)
        {
            // Current official 0x51be5a removes a single ground UID.
            if (packet.Length != 4) throw new InvalidDataException("Invalid ground item removal.");
            return groundItems.Remove(EoWire.Number(packet.Slice(2, 2)));
        }
        if(ApplyCombatPackets(packet) is {} combatResult)return combatResult;
        if(packet[0]==38 && packet[1]==227)return ApplyInspectedCompletedQuests(packet[2..]);
        if(packet[1]==227 && packet[0]==40)return ApplyLoadout(packet);
        if(packet[1]==227 && packet[0] is 15 or 22 or 27)
        {
            if(packet[0]==27)ApplyEquipmentRemove(packet);else ApplyEquipmentAdd(packet);return true;
        }
        if(packet[0]==2 && packet[1]==227)
        {
            try {
                Paperdoll=WorldPaperdoll.Parse(packet);if(Paperdoll.PlayerId==playerId)SetConfirmedClass(Paperdoll.ClassId);
                UnsupportedPaperdollLength=null;ObserveCurePaperdoll();
                if(Paperdoll.PlayerId==playerId && Equipment is {} current)
                {
                    // A delayed stats refresh can describe gear from before the current operation.
                    if(equipmentAcknowledged && EquipmentPending && EquipmentMatches(Paperdoll.Equipment))
                    {
                        Equipment=Paperdoll.Equipment with {Mode=current.Mode};
                        equipmentProfile=true;
                    }
                    Paperdoll=Paperdoll with {Equipment=Equipment};
                    ReconcileEquipment();
                }
            }
            catch(InvalidDataException){UnsupportedPaperdollLength=packet.Length;}
            return true;
        }
        if(packet[0]==241 && packet[1]==227)
        {
            try
            {
                Equipment=WorldEquipment.Parse(packet);UnsupportedEquipmentLength=null;
                if(Paperdoll?.PlayerId==playerId)Paperdoll=Paperdoll with {Equipment=Equipment};
            }
            catch(InvalidDataException) { UnsupportedEquipmentLength=packet.Length; }
            return true;
        }
        if(packet[0]==241 && packet[1]==226)return ApplyInventorySnapshot(packet);
        if(packet[0]==21 && packet[1]==232)return ApplyRecovery(packet);
        if(packet[1] is 210 or 211 && packet[0] is 2 or 21 or 37 or 27)return ApplyPosture(packet);
        if(packet[1]==203 && packet[0]==21)return ApplyEmote(packet);
        if(packet[0]==21 && packet[1]==204)
        {
            // Official 0x50fbe1..0x50fd02 reads player short + direction char,
            // then 0x5aff84 changes direction without changing position.
            if(packet.Length<5)throw new InvalidDataException("Truncated player facing update.");
            var id=EoWire.Number(packet.Slice(2,2));
            var direction=EoWire.Number(packet.Slice(4,1));
            if(direction>3)throw new InvalidDataException("Invalid player facing direction.");
            if(!actors.TryGetValue(id,out var actor))return false;
            actors[id]=actor with {Direction=direction,AttackStartedMilliseconds=null,CastStartedMilliseconds=null};
            return true;
        }
        if(packet[0]==21 && packet[1]==102)
        {
            // Official 0x510060..0x5103cc consumes four-byte records:
            // player short, direction char, attack-kind char; 0x5b1c54 animates.
            if((packet.Length-2)%4!=0)throw new InvalidDataException("Truncated attack batch.");
            var updates=new List<WorldActor>();
            var now=NowMilliseconds;
            for(var offset=2;offset<packet.Length;offset+=4)
            {
                var id=EoWire.Number(packet.Slice(offset,2));
                var direction=EoWire.Number(packet.Slice(offset+2,1));
                var kind=EoWire.Number(packet.Slice(offset+3,1));
                if(direction>3)throw new InvalidDataException("Invalid attack direction.");
                // Special/skill attacks require their own animation mapping.
                if(kind==0 && actors.TryGetValue(id,out var actor))
                {
                    // A local write already started this swing. Its server echo
                    // must not restart it or undo a subsequent manual turn.
                    var localEcho=id==playerId && AttackPacketsSent>0 && now-lastAttack is >=0 and <AttackIntervalMilliseconds;
                    updates.Add(actor with {Direction=localEcho?actor.Direction:direction,
                        AttackStartedMilliseconds=localEcho?actor.AttackStartedMilliseconds:now,CastStartedMilliseconds=null});
                }

            }
            foreach(var actor in updates)
            {
                actors[actor.Id]=actor;
                if(actor.Id==playerId || actor.Dead)continue;
                AttackSound(actor);
                StartAttackRay(actor,now);
            }
            return updates.Count>0;
        }
        if(ApplyNpcsPackets(packet) is {} npcsResult)return npcsResult;
        if(ApplyActorsPackets(packet) is {} actorsResult)return actorsResult;
        return false;
    }

}
