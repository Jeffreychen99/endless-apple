using System.Text.Json;
using Endless.Apple.Protocol;
using Endless.Apple.World;

namespace Endless.Apple.Playtest;

public sealed partial class PlaytestController
{
    private WorldQuestLimit? observedQuestLimit;
    private long questLimitRevision;
    private object? QuestLimitObservation(RechargedWorldState w)
    {
        if(w.LastQuestLimit is not {} limit)return null;
        if(!ReferenceEquals(observedQuestLimit,limit)){observedQuestLimit=limit;questLimitRevision++;}
        return new {revision=questLimitRevision,kind=limit.Kind.ToString(),limit.QuestId,message=limit.Message()};
    }

    private string ChestEntryKey(RechargedWorldState w,ChestEntry e)=>Key(new {w.SceneRevision,w.CurrentMapId,chest=w.Chest,entry=e});

    private Dictionary<string,object?> State(RechargedWorldState w,WorldMap? map=null)=>new()
    {
        ["recovery-combat"]=EmergencyCombatObservation(),
        ["emergency-loot"]=activity.Loot.Reserve is not null && emergencyKills.Count>0,
        ["attackRestriction"]=w.Player is {} attacker?WorldAttackRules.Restriction(attacker,items):null,
        ["lucky-charm"]=new {pending=w.LuckyCharmPending,visible=w.LuckyCharmVisible,status=w.LuckyCharmStatus,snapshot=w.LuckyCharm},
        ["worldRefresh"]=new {pending=w.WorldRefreshPending,sent=w.WorldRefreshRequestsSent},
        ["giftbox"]=new {pending=w.GiftBoxPending,claimPending=w.GiftClaimPending,status=w.GiftBoxStatus,key=w.GiftBox is {} box?Key(box):null,entries=w.GiftBox?.Entries.Select(e=>new {key=ItemKey(e.Item),id=e.Item.ItemId,name=Name(e.Item.ItemId),e.Amount,e.Note,e.OpaqueValue}),claimed=w.GiftClaimed},
        ["auction"]=new {pending=w.AuctionPending,status=w.AuctionStatus,key=w.Auction is {} auction?Key(auction):null,snapshot=w.Auction,itemName=w.Auction is {} listed?Name(listed.RequestedItemId):null,mutationPending=w.AuctionMutationPending,purchaseStatus=w.AuctionPurchaseStatus,purchased=w.AuctionPurchased,deliveryConfirmed=w.AuctionDeliveryConfirmed},
        ["cutscene"]=w.Cutscene is {} scene?new {scene.Id,scene.Status,scene.Caption,scene.SpeakerDefinition,scene.Playing}:null,
        ["cutsceneIssue"]=w.CutsceneIssue,
        ["chest"]=new {w.Chest,w.ChestStatus,w.ChestPending,w.ChestOutcome,w.ChestOpenRequestRevision,entries=w.Chest?.Entries.Select(e=>new {key=ChestEntryKey(w,e),id=e.Descriptor.ItemId,name=Name(e.Descriptor.ItemId),e.Amount})},
        ["transport"]=w.Transport is {} travel?new {key=Key(new {listing=travel,travel.SessionId}),listing=travel}:null,
        ["bank"]=new {key=BankKey(w),balance=w.Bank?.Balance,cash=w.BankCash,pending=w.BankPending,status=w.BankStatus},
        ["training"]=new {key=TrainingKey(w),pending=w.StatSpendPending,unconfirmed=w.StatSpendUnconfirmed,status=w.StatSpendStatus},
        ["pending"]=new {w.StatSpendPending,w.MovePending,w.TransitionPending,w.PosturePending,w.EquipmentPending,w.DropPending,w.PendingPickup,harvestPending=w.Harvest.Pending,controllerAction=activity.Command?.Op,controllerActivity=activity.Kind.ToString()},
        ["collection"]=new {requestRevision=w.CollectionRequestRevision,pending=w.Harvest.Pending,issue=w.GatheringIssue},
        ["issues"]=new {w.GroundItemIssue,w.NpcCombatIssue,w.CutsceneInputLocked},
        ["safety"]=new {immediateDanger=InMeleeRange(w,map) || Environment.TickCount64-lastDamage<3000},
        ["nearby"]=Nearby(w),["scene"]=w.SceneRevision,["map"]=w.CurrentMapId,["ready"]=w.Entered&&!w.TransitionPending,
        ["player"]=w.Player is {} p?new {p.X,p.Y,p.Direction,p.Sitting,p.Hp,p.MaxHp,p.Tp,p.MaxTp,p.Stamina,p.MaxStamina}:null,
        ["inventory"]=w.Inventory is {} bag?new {bag.Weight,bag.Capacity,bag.WeightConfirmed,unsupported=w.InventoryUnsupported,
            items=bag.Entries.Select((e,i)=>new {index=i,key=e.Descriptor is {} d?ItemKey(d):null,id=e.ItemId,name=Name(e.ItemId),e.Amount,
                bowAmmo=items.Find(e.ItemId) is {} item && WorldAttackRules.IsArrow(item) && EquipmentRules.CanFit(item.Type,EquipmentSlot.Shield)})}:null,
        ["equipment"]=w.Equipment?.Slots.Select((id,i)=>new {slot=((EquipmentSlot)i).ToString(),id,name=Name(id)}),
        ["quests"]=w.QuestJournal,["experience"]=w.Experience,
        ["quest-limit"]=QuestLimitObservation(w),
        ["recovery"]=w.RecoveryRequirement.ToString(),["action-latency"]=w.ActionLatency?.Snapshot(),
        ["levelProgress"]=w.Experience is {} experience ? WorldLevelProgress.FromTotal(experience.Total) : null,
        ["attributes"]=w.Attributes,["attributeIssue"]=w.AttributeIssue,
        ["skills"]=new {pending=w.SkillsPending,status=w.SkillsStatus,useStatus=w.SkillUseStatus,entries=w.Skills?.Entries},
        ["skill-trainer"]=new {pending=w.SkillTrainerPending,status=w.SkillTrainerStatus,offers=w.SkillTrainer?.Offers.Select(o=>new {key=Key(new {w.SceneRevision,w.CurrentMapId,w.SkillTrainer.Context,offer=o}),offer=o,eligible=w.CanLearnSkill(o)})},
        ["progression"]=new {level=w.ConfirmedLevel,points=w.Points,issue=w.ProgressionIssue},
        ["class"]=new {id=w.ConfirmedClassId},
        ["class-offer"]=w.QuestClassOffer is {} classOffer?new {key=Key(new {w.SceneRevision,w.CurrentMapId,offer=classOffer,current=w.ConfirmedClassId}),current=w.ConfirmedClassId,choices=Enumerable.Range(1,252).Where(w.CanChooseQuestClass).Select(id=>new {id})}:null,
        ["server-information"]=w.ServerInformationScene==w.SceneRevision?w.ServerInformation:null,
        ["dialogue-diagnostics"]=w.LastConversationDiagnostic,
        ["dialogue"]=w.QuestDialogue is {} dialog?new {key=Key(dialog),dialog.QuestId,dialog.Titles,dialog.Pages,dialog.Choices}:null,
        ["shop"]=w.Shop is {} shop?new {shop.Name,shop.Items,sales=shop.SellableEntries(w.Inventory,w.GeneralSellPrice).Select(row=>new {key=ItemKey(row.Entry.Descriptor!),row.Entry.ItemId,name=Name(row.Entry.ItemId),row.Entry.Amount,row.Offer.SellPrice}),purchases=shop.Items.Where(offer=>offer.BuyPrice>0).Select(offer=>new {key=Key(new {shop.SessionId,offer}),offer.ItemId,name=Name(offer.ItemId),offer.BuyPrice,offer.Limit,unitWeight=items.Find(offer.ItemId)?.Weight}),recipes=shop.Recipes.Select((value,recipe)=>new {index=recipe,
            key=Key(new {shop.SessionId,recipe,value}),value.ItemId,name=Name(value.ItemId),value.Cost,value.Ingredients})}:null
        ,["lockerWire"]=w.LockerWire is {} locker?new {locker.Action,locker.Length,prefix=Convert.ToHexString(locker.Prefix)}:null,
        ["openedLocker"]=w.OpenedLocker is {} opened?new {opened.X,opened.Y}:null,["lockerTransactionPending"]=w.LockerTransactionPending
        ,["locker"]=w.Locker is {} lockerContents?new {lockerContents.X,lockerContents.Y,lockerContents.BankEons,lockerContents.Slots,
            lockerContents.Weight,lockerContents.Capacity,items=lockerContents.Entries.Select(e=>new {key=ItemKey(e.Descriptor),id=e.Descriptor.ItemId,name=Name(e.Descriptor.ItemId),e.Amount})}:null,
        ["lockerStatus"]=w.LockerStatus,["lockerIssue"]=w.LockerIssue
    };
    private Dictionary<string,object?> Changes(RechargedWorldState w,WorldMap map)
    {
        var changes=new Dictionary<string,object?>();
        foreach(var (key,value) in State(w,map))
        {
            var encoded=JsonSerializer.Serialize(value);
            if(previous.GetValueOrDefault(key)!=encoded){changes[key]=value;previous[key]=encoded;}
        }
        return changes;
    }
    private object Nearby(RechargedWorldState w)
    {
        int Distance(int x,int y)=>w.Player is {} p?Math.Abs(x-p.X)+Math.Abs(y-p.Y):int.MaxValue;
        return new {
            npcs=w.Npcs.Where(n=>Distance(n.X,n.Y)<=12).OrderBy(n=>Distance(n.X,n.Y)).ThenBy(n=>n.Id)
                .Select(n=>new {n.Id,n.DefinitionId,walkBlocking=w.IsWalkOccupied(n.X,n.Y),aggressive=npcs.Type(n.DefinitionId)==2,name=npcs.Name(n.DefinitionId),n.X,n.Y,n.HealthPercent,dead=n.DiedMilliseconds is not null,followingPlayer=FollowingPlayer(w,n,Environment.TickCount64),attackTargetIsPlayer=n.AttackTargetKind==1 && n.AttackTargetId==w.Player?.Id}),
            items=w.GroundItems.Where(i=>Distance(i.X,i.Y)<=12).OrderBy(i=>Distance(i.X,i.Y)).ThenBy(i=>i.Id)
                .Select(i=>new {i.Id,i.ItemId,i.X,i.Y,i.Amount,name=Name(i.ItemId)})
        };
    }
    private object MiningLure(PlaytestCommand c,RechargedWorldState w,WorldMap map)
    {
        var guards=w.Npcs.Where(n=>n.DiedMilliseconds is null && npcs.Type(n.DefinitionId)==2).Select(n=>(n.X,n.Y)).ToArray();
        if(c.Target is not {} id || map.ResourceById(id) is not {} node || w.Player is not {} p)return new {available=false};
        var candidates=w.Npcs.Where(n=>n.DiedMilliseconds is null && npcs.Type(n.DefinitionId)==2).ToArray();
        var selected=candidates.FirstOrDefault(n=>n.Id==c.PreferredTarget)
            ??candidates.OrderBy(n=>PlaytestMiningThreats.AttackSteps(map,w.Doors,c.X??node.X,c.Y??node.Y,[(n.X,n.Y)])).FirstOrDefault();
        var urgent=PlaytestMiningLure.UrgentPursuer(selected?.Id,candidates.Select(n=>(n.Id,
            PlaytestMiningThreats.AttackSteps(map,w.Doors,p.X,p.Y,[(n.X,n.Y)])??33)).ToArray());
        if(urgent is {} imminent)selected=candidates.First(n=>n.Id==imminent);
        var requestedStage=c.Section![12..];
        var urgentSteps=urgent is null || selected is null?(int?)null:PlaytestMiningThreats.AttackSteps(map,w.Doors,p.X,p.Y,[(selected.X,selected.Y)]);
        var evade=PlaytestMiningLure.UseDefensiveDraw(requestedStage,urgentSteps);
        var stage=evade?"draw":requestedStage;
        var focus=stage=="circle" || selected is null?guards:new[]{(selected.X,selected.Y)};
        var avoid=(c.LureAvoidTiles??[]).Take(65536).Where(t=>t is {Length:2} && t[0]>=0 && t[0]<map.Width && t[1]>=0 && t[1]<map.Height)
            .Select(t=>(t[0],t[1])).ToHashSet();
        var point=PlaytestMiningLure.Choose(map.Width,map.Height,p.X,p.Y,node.X,node.Y,stage,focus,
            (fx,fy,x,y)=>(stage=="circle" || !avoid.Contains((x,y))) && PlaytestMiningThreats.ClearOfMelee(x,y,guards) && CanHuntStep(w,map,fx,fy,x,y),
            (x,y)=>PlaytestRestSite.IsTerrain(map,x,y),
            (x,y)=>PlaytestMiningThreats.AttackSteps(map,w.Doors,x,y,focus) is {} reach && reach<=4,guards);
        return new {available=point is not null,point,width=map.Width,height=map.Height,focusGuardianId=selected?.Id,evade,stage,
            playerGuardianAttackSteps=PlaytestMiningThreats.AttackSteps(map,w.Doors,p.X,p.Y,focus),
            focusNodeAttackSteps=selected is null?(int?)null:PlaytestMiningThreats.AttackSteps(map,w.Doors,c.X??node.X,c.Y??node.Y,[(selected.X,selected.Y)]),
            guardians=candidates.Select(n=>new {n.Id,n.DefinitionId,n.X,n.Y}),guardianAttackSteps=PlaytestMiningThreats.AttackSteps(map,w.Doors,c.X??node.X,c.Y??node.Y,guards),
            guardianDistance=guards.Length==0?(int?)null:guards.Min(g=>Math.Abs(g.X-node.X)+Math.Abs(g.Y-node.Y)),
            nodeDistance=Math.Abs(p.X-node.X)+Math.Abs(p.Y-node.Y)};
    }

    private object MiningStatus(RechargedWorldState w)=>new {map=w.CurrentMapId,ready=w.Entered&&!w.TransitionPending,
        player=w.Player is {} miner?new {miner.X,miner.Y,miner.Hp,miner.MaxHp,miner.Sitting}:null,
        largestHit,idleDangerRadius=IdleDangerRadius,guardianContacts=guardianEvidence.Samples,harvestPending=w.Harvest.Pending,inventoryUnsupported=w.InventoryUnsupported};
    private static IEnumerable<object> MiningResources(RechargedWorldState w,WorldMap map)
        =>map.Resources.Select(r=>new {r.Id,r.X,r.Y,r.Type,amount=w.ResourceAmount(r.Id),depleted=w.ResourceDepleted(r.Id),capacity=r.Capacity});
    private IEnumerable<object> MiningApproaches(PlaytestCommand c,RechargedWorldState w,WorldMap map)
    {
        var guards=w.Npcs.Where(n=>n.DiedMilliseconds is null && npcs.Type(n.DefinitionId)==2).Select(n=>(n.X,n.Y)).ToArray();
        var handCollection=c.ResourceTypes is {Length:>0} types && types.All(t=>t is >=0 and <=2);
        var radius=c.ThreatRadius is >=8 and <=20?c.ThreatRadius.Value:8;
        var budgetedHand=c.HandCollection && PlaytestGatherSafety.IsBudgetedHand("walk",c.ResourceTypes,c.GatherReserveHp);
        bool Clear(int x,int y)=>budgetedHand?PlaytestMiningThreats.ClearOfMelee(x,y,guards):GroundResourceClear(w,x,y,radius);
        return map.Resources.Where(r=>(c.ResourceTypes??[3]).Contains(r.Type)).SelectMany(r=>Enumerable.Range(0,4).Select(d=>{
                var x=r.X+(d==1?1:d==3?-1:0);var y=r.Y+(d==2?1:d==0?-1:0);
                var route=w.Player is {} p?WorldPathfinder.RouteWithCost(map.Width,map.Height,p.X,p.Y,x,y,
                    (fx,fy,tx,ty)=>!w.IsOccupied(tx,ty)&&CanTravelStep(w,map,fx,fy,tx,ty,planDoorOpening:true)&&!IsHuntPortal(map,tx,ty)
                        &&(!handCollection || Clear(tx,ty)),
                    (tx,ty)=>guards.Sum(n=>Math.Max(0,7-Math.Abs(n.X-tx)-Math.Abs(n.Y-ty))*8)):null;
                var terrainValid=map.CanWalk(x,y)&&!IsHuntPortal(map,x,y)
                    &&(!handCollection || Clear(x,y));
                var occupied=w.IsOccupied(x,y);
                var attackSteps=PlaytestMiningThreats.AttackSteps(map,w.Doors,x,y,guards);
                var handClearance=!budgetedHand || PlaytestGatherSafety.CanStartHand(attackSteps);
                var reachable=route is not null || w.Player is {} at && at.X==x && at.Y==y;
                return new {node=r.Id,x,y,direction=d,terrainValid,occupied,reachable,budgetedHand,
                    guardianAttackSteps=attackSteps,guardianDistance=guards.Length>0?guards.Min(n=>Math.Abs(n.X-x)+Math.Abs(n.Y-y)):(int?)null,
                    steps=route?.Path.Steps,routeRisk=route is {} planned?planned.Cost-planned.Path.Steps:(int?)null,
                    exposure=guards.Sum(n=>Math.Max(0,8-Math.Abs(n.X-x)-Math.Abs(n.Y-y))),
                    valid=terrainValid&&!occupied&&reachable&&handClearance};
            }));
    }

    private void Observe(PlaytestCommand c,RechargedWorldState w,WorldMap map)
    {
        if(c.Section=="range"){Reply(c,"observed",changes:new {map=w.CurrentMapId,text=WorldLookupText.Range(w,items,npcs)});return;}
        if(c.Section=="mining-status")miningTelemetry=true;
        if(c.Section=="mining-memory")
        {
            var accepted=c.MapId==w.CurrentMapId;
            if(accepted)miningRestMemory.Load(w.CurrentMapId,map.Width,map.Height,c.MiningPursuitBits);
            Reply(c,"observed",null,new {accepted});return;
        }
        if(c.Section=="mining-check")
        {
            miningTelemetry=true;
            var began=System.Diagnostics.Stopwatch.GetTimestamp();
            var state=State(w,map);
            if(c.IsolatedFight)
            {
                var threats=RetreatThreats(w).Select(n=>n.Id).ToHashSet();
                state["clearingCreatures"]=w.Npcs.Where(n=>npcs.Type(n.DefinitionId) is 1 or 2)
                    .Select(n=>new {n.Id,n.DefinitionId,name=npcs.Name(n.DefinitionId),n.X,n.Y,n.HealthPercent,
                        aggressive=npcs.Type(n.DefinitionId)==2,threatening=threats.Contains(n.Id),dead=n.DiedMilliseconds is not null}).ToArray();
            }
            var safety=MiningStatus(w);
            var resources=MiningResources(w,map).ToArray();
            var approaches=MiningApproaches(c,w,map).ToArray();
            Reply(c,"observed",changes:new {state,safety,resources,approaches,scene=w.SceneRevision,
                planningMs=System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds});
            return;
        }
        object? value=c.Section switch
        {
            "hunt-position"=>HuntPosition(w,map,c.OpportunityDefinitions,c.Kite),
            "hunt-unstuck"=>HuntUnstuck(w,map),
            "competition"=>new {mapId=w.CurrentMapId,
                alive=w.Npcs.Count(n=>(c.OpportunityDefinitions ?? []).Contains(n.DefinitionId) && n.DiedMilliseconds is null),
                competitors=competitionHits.Where(k=>k.Key.Map==w.CurrentMapId && (c.OpportunityDefinitions ?? []).Contains(k.Key.Definition) && Environment.TickCount64-k.Value<=60000).Select(k=>k.Key.Attacker).Distinct().Count()},
            "hunt-target"=>HuntTarget(w,map,c.Target,c.ExcludeTargets,c.OpportunityDefinitions,c.MinFightHp,c.PreferredTarget,c.PrimaryDefinitions,c.HuntContinuation,c.Kite,c.NearestRangedTarget),
            "wait-site" or "rest-site"=>new {safe=w.Entered && !w.TransitionPending && !w.MovePending
                && w.Player is {} resting && resting.MaxHp>0 && (c.Section=="rest-site" ? resting.Hp>0 : resting.Hp>=(c.MinFightHp is {} waitHp && waitHp>0 && waitHp<=resting.MaxHp ? Math.Max(waitHp,(int)Math.Ceiling(resting.MaxHp*.25)) : (int)Math.Ceiling(resting.MaxHp*.95)))
                && (RestSiteSafe(w,map,Environment.TickCount64)
                    || c.Section=="rest-site" && c.HoldPosition && c.MapId==w.CurrentMapId
                    && (c.X,c.Y)==(resting.X,resting.Y) && QuietHoldRest(w,map,resting,Environment.TickCount64)),
                threatened=Threatened(w),terrainSafe=w.Player is {} terrainActor && PlaytestRestSite.IsTerrain(map,terrainActor.X,terrainActor.Y),
                damageQuiet=Environment.TickCount64-lastDamage>=3000,
                mapId=w.CurrentMapId,x=w.Player?.X,y=w.Player?.Y},
            "population"=>new {otherPlayers=w.Actors.Count(a=>a.Id!=w.Player?.Id),npcs=w.Npcs.Select(n=>new {n.Id,n.DefinitionId,name=npcs.Name(n.DefinitionId),n.X,n.Y,n.HealthPercent,dead=n.DiedMilliseconds is not null,followingPlayer=FollowingPlayer(w,n,Environment.TickCount64),attackTargetIsPlayer=n.AttackTargetKind==1 && n.AttackTargetId==w.Player?.Id,attackAgeMs=n.AttackObservedMilliseconds is {} attackAt?(long?)(Environment.TickCount64-attackAt):null})},
            "diagnostics"=>new {playerId=w.Player?.Id,unhandledMovement=w.UnhandledMovementNotice is {} movementNotice?new {movementNotice.Action,movementNotice.Fields}:null,w.CurrentMapId,w.TransitionPending,w.MovePending,w.GroundItemIssue,w.NpcCombatIssue,
                w.LastSingleNpcAppearance,w.SceneNpcAppearancePackets,w.SceneNpcAppearanceRecords,w.SceneNpcVisibilityUpdates,w.LastVisibleNpcIds,
                w.HumanVerificationRequired,w.HumanVerificationReceivedMilliseconds,w.EquipmentPending,w.ItemUsePending,w.CutsceneInputLocked,w.PosturePending,w.PostureStatus,w.DialogueStatus,w.ServerNotice,
                controllerAction=activity.Command?.Op,expectedX=activity.Movement.ExpectedX,expectedY=activity.Movement.ExpectedY,
                movementOrigin=w.Player is {} origin?new {origin.X,origin.Y,origin.Mounted,origin.Downed,canRequest=w.CanRequestMovement,tileType=map.TileTypes.GetValueOrDefault((origin.X,origin.Y)),canLeave=map.CanLeave(origin.X,origin.Y),
                    neighbors=Enumerable.Range(0,4).Select(d=>{
                        var x=origin.X+(d==1?-1:d==3?1:0);var y=origin.Y+(d==2?-1:d==0?1:0);
                        return new {direction=d,x,y,canStep=CanTravelStep(w,map,origin.X,origin.Y,x,y,planDoorOpening:true),occupied=w.IsOccupied(x,y)};})}:null,
                harvestPending=w.Harvest.Pending,
                harvestTarget=w.Player is {} actor?map.GatheringTarget(actor,items):null,
                resourceSnapshot=w.LastResourceSnapshot is {} snapshot?new {snapshot.MapId,snapshot.Records,snapshot.Applied}:null,
                packets=w.PacketCounts.Select(p=>new {action=p.Key.Item1,family=p.Key.Item2,count=p.Value})},
            "skill-diagnostics"=>new {dash=w.LastDashDiagnostic,refresh=w.LastSkillRefreshDiagnostic},
            "auction-selling"=>AuctionSellingObservation(w),
            "nearby"=>Nearby(w),
            "ground-resource-check"=>GroundResourceCheck(c,w,map),
            "groundItems"=>w.GroundItems.OrderBy(i=>i.Id)
                .Select(i=>new {i.Id,i.ItemId,i.X,i.Y,i.Amount,name=Name(i.ItemId)}),
            "landmarks"=>w.Npcs.Where(n=>n.DiedMilliseconds is null && !npcs.IsCreature(n.DefinitionId))
                .OrderBy(n=>n.Id).Select(n=>new {n.Id,name=npcs.Name(n.DefinitionId),n.X,n.Y}),
            "objects"=>map.TileTypes.Where(t=>t.Value is 60 or 61 or 62 or 64 or 67 or >=70 and <=77).Select(t=>new {t.Key.X,t.Key.Y,type=t.Value,questInteraction=t.Value is 60 or 61}),
            "mining-lure-approach" or "mining-lure-pace" or "mining-lure-draw" or "mining-lure-circle" or "mining-lure-verify"=>MiningLure(c,w,map),
            "mining-status"=>MiningStatus(w),
            "mining-approaches"=>MiningApproaches(c,w,map),
            "resources"=>MiningResources(w,map),
            "quest-actions"=>new {pending=w.PendingAbandonQuestId,status=w.QuestJournalStatus,
                entries=w.QuestJournal?.Entries.Select(entry=>new {entry.QuestId,entry.StateId,entry.Text,
                    key=Key(new {w.SceneRevision,w.CurrentMapId,entry})})},
            "waypoints"=>new {pending=w.WaypointPending,status=w.WaypointStatus,waystones=w.Waystones,directory=w.Waypoints},
            "quest-history"=>new {pending=w.QuestHistoryPending,status=w.QuestHistoryStatus,questIds=w.QuestHistory?.QuestIds},
            "map"=>new {map.Name,map.Width,map.Height,map.Portals,map.Resources,openPortals=w.Doors.Snapshot().Select(p=>new {p.X,p.Y})},
            "all"=>State(w,map),
            null or "changes"=>Changes(w,map),
            _=>State(w,map).GetValueOrDefault(c.Section)
        };
        Reply(c,"observed",changes:value);
    }
}
