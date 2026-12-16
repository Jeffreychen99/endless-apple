using Endless.Apple.Protocol;
using Endless.Apple.World;

namespace Endless.Apple.iOS;

/// <summary>Displayed-frame picking and typed interaction dispatch, independent of login/transport UI.</summary>
internal sealed class WorldInteractionRouter(RechargedWorldState state,GameHudView hud,WorldInteractionIntent intent,
    Func<WorldMap> currentMap,Func<WorldView?> displayedView,Func<WorldPicking?> picking,NpcCatalog npcCatalog,ItemCatalog items,
    Action stopIntent,WorldTransferController transfers,Func<int,int,bool> canOpenChest,Func<int,int,bool> canOpenPortal,Action<int,int> blockedPortal)
{
#if MACCATALYST
    public DesktopTileCursor? GridCursorAt(double x,double y)
    {
        if(displayedView() is not {} view || !state.Entered || state.TransitionPending)return null;
        var map=currentMap();var tile=view.TileAt(x*view.Camera.Width,y*view.Camera.Height);
        var tx=(int)Math.Floor(tile.X+.5);var ty=(int)Math.Floor(tile.Y+.5);
        if(!map.CanLeave(tx,ty))return null;
        var frame=state.GroundItemAt(tx,ty) is not null?DesktopCursorFrame.Item:
            !map.CanWalk(tx,ty,state.Doors) || state.IsWalkOccupied(tx,ty)?DesktopCursorFrame.Blocked:DesktopCursorFrame.Available;
        return DesktopTileCursor.Project(view,tx,ty,frame);
    }
    public string? DescribePointer(double x,double y)
    {
        if(displayedView() is not {} view || !state.Entered || state.TransitionPending)return null;
        var px=x*view.Camera.Width;var py=y*view.Camera.Height;
        var pick=picking();
        if(pick?.NpcAt(px,py) is {} npcId &&
            state.Npcs.FirstOrDefault(n=>n.Id==npcId) is {} npc)return npcCatalog.Name(npc.DefinitionId);
        if(pick?.ActorAt(px,py) is >0 and var actorId)return state.Actors.FirstOrDefault(a=>a.Id==actorId)?.DisplayName;
        var tile=view.TileAt(px,py);
        var at=pick?.ObjectAt(px,py)??(X:(int)Math.Floor(tile.X+.5),Y:(int)Math.Floor(tile.Y+.5));
        if(currentMap().SpawnPoint is {} point && (point.X,point.Y)==at)return "Wayfarer point";
        if(currentMap().SignAt(at.X,at.Y) is {} sign && state.SignVisible(sign.QuestId,sign.Condition))return sign.Title;
        if(currentMap().ResourceAt(at.X,at.Y) is {} node)
            return WorldResourceInspection.Describe(node,items,state.ResourceAmount(node.Id)).Description;
        if(state.GroundItemAt(at.X,at.Y) is {} item)
            return items.Find(item.ItemId)?.Name;
        if(state.GroundDevices.FirstOrDefault(d=>d.X==at.X && d.Y==at.Y) is {} device)
            return device.Describe(device.Kind==GroundDeviceKind.Trap?hud.LookupSkills.Find(device.Graphic)?.Name:null);
        return null;
    }
    public void InspectPointer(double x,double y)
    {
        if(displayedView() is not {} view || !state.Entered || state.TransitionPending)return;
        var id=picking()?.ActorAt(x*view.Camera.Width,y*view.Camera.Height);
        if(id==state.Player?.Id && state.Player is {} self)hud.InspectPlayer(self);
        else if(id is >0 && state.Actors.FirstOrDefault(a=>a.Id==id) is {} actor)
            hud.ShowPlayerOptions(actor,x,y);
    }
#endif
    public void Tap(double x,double y)
    {
        if(displayedView() is not {} view || !state.Entered || state.TransitionPending)return;
        var camera=view.Camera;
        var displayedPicking=picking();var map=currentMap();
        var tile=view.TileAt(x*camera.Width,y*camera.Height);
#if MACCATALYST
        if(hud.TryChooseDesktopTarget(displayedPicking?.ActorAt(x*camera.Width,y*camera.Height)??0,
            displayedPicking?.NpcAt(x*camera.Width,y*camera.Height)))return;
#endif
        var groundTile=(X:(int)Math.Floor(tile.X+.5),Y:(int)Math.Floor(tile.Y+.5));
        if(hud.TryChooseSkillTile(groundTile.X,groundTile.Y))return;
        var px=x*camera.Width;var py=y*camera.Height;
        var pickedNpc=displayedPicking?.NpcAt(px,py);
#if !MACCATALYST
        if(pickedNpc is null && displayedPicking is not null && displayedPicking.ActorAt(px,py)==0
            && displayedPicking.ObjectAt(px,py) is null && displayedPicking.LockerAt(px,py) is null && displayedPicking.DoorAt(px,py) is null)
            pickedNpc=NpcInteraction.WorkshopAt(npcCatalog,state.Npcs,groundTile.X,groundTile.Y)?.Id;
#endif
        if(pickedNpc is {} npcId)
        {
            stopIntent();
            intent.RouteTarget=null;intent.Approach=null;hud.SetDestination(null,camera);
            if(state.Npcs.FirstOrDefault(n=>n.Id==npcId) is not {} npc)return;
            var interaction=NpcInteraction.Resolve(npcCatalog,npc.DefinitionId,state.QuestJournal);
#if MACCATALYST
            if(npcCatalog.IsCollectibleNpc(npc.DefinitionId))
            {
                if(state.RequestNpcCollection(npc.Id,npcCatalog.Name(npc.DefinitionId)??"creature") is {} issue)
                    hud.UpdateWorldMessage(issue);
                return;
            }
            if(npcCatalog.DeskKind(npc.DefinitionId) is not null)
            {
                hud.StopControls();
                if(!state.RequestNpcDesk(npcId))hud.UpdateWorldMessage("NPC service unavailable.");
                return;
            }
#endif
            if(npcCatalog.IsWeddingPriest(npc.DefinitionId))
            {
                hud.StopControls();
                if(!state.RequestPriest(npcId))hud.UpdateWorldMessage("Priest unavailable.");
                return;
            }
            if(npcCatalog.IsMarriageLawyer(npc.DefinitionId))
            {
                hud.StopControls();
                if(!state.RequestLawyer(npcId))hud.UpdateWorldMessage("Registration service unavailable.");
                return;
            }
            if(npcCatalog.IsInnkeeper(npc.DefinitionId))
            {
                hud.StopControls();
                if(!state.RequestInn(npcId))hud.UpdateWorldMessage("Innkeeper unavailable.");
                return;
            }
            if(npcCatalog.CanCutHair(npc.DefinitionId))
            {
                hud.StopControls();
                if(!state.RequestBarber(npcId))hud.UpdateWorldMessage("Barber unavailable.");
                return;
            }
#if MACCATALYST
            if(npcCatalog.CanVisitGuildMaster(npc.DefinitionId))
            {
                hud.StopControls();
                if(!state.RequestGuildMaster(npcId))hud.UpdateWorldMessage("Guild Master unavailable.");
                return;
            }
            if(npcCatalog.Type(npc.DefinitionId) is 1 or 2 or 4 && DesktopInputSettings.ClickAttack && state.Player is {} fighter)
            {
                var weapon=items.Find(fighter.Equipment.ElementAtOrDefault(3));
                if(NpcInteraction.MouseAttackFacing(fighter,npc,weapon?.Subtype??0) is not {} direction)
                {
                    if(npcCatalog.Name(npc.DefinitionId) is {} name)hud.UpdateWorldMessage(name);
                    return;
                }
                if(fighter.Direction==direction || state.RequestFace(direction,true))state.RequestAttack(true);
                return;
            }
#endif
            if(interaction.Kind==NpcInteractionKind.Conversation)
            {hud.StopControls();state.RequestTalk(npc.Id,interaction.QuestId);}
            else if(interaction.Kind==NpcInteractionKind.Shop)
            {
                hud.StopControls();
                if(state.RequestShop(npc.Id))transfers.UpdateShop();
                else hud.UpdateWorldMessage("Shop unavailable. Finish the current action and tap again.");
            }
            else if(interaction.Kind==NpcInteractionKind.Skills)
            {hud.StopControls();state.RequestSkillTrainer(npc.Id);transfers.Update();}
            else if(interaction.Kind==NpcInteractionKind.Transport)
            {hud.StopControls();state.RequestTransport(npc.Id);transfers.UpdateTransport();}
            else if(interaction.Kind==NpcInteractionKind.Bank)
            {hud.StopControls();state.RequestBank(npc.Id);transfers.UpdateBank();}
            else if(interaction.Kind==NpcInteractionKind.Unsupported)
                hud.UpdateWorldMessage("This NPC has no quest dialogue.",true);
            return;
        }
        var actorId=displayedPicking?.ActorAt(x*camera.Width,y*camera.Height)??0;
#if MACCATALYST
        if(state.Player is {} owner && actorId==owner.Id)
        {
            hud.InspectPlayer(owner);
            return;
        }
#endif
        if(actorId!=state.Player?.Id && state.Actors.FirstOrDefault(a=>a.Id==actorId) is {} actor)
        {
            stopIntent();
            intent.RouteTarget=null;intent.Approach=null;hud.SetDestination(null,camera);hud.ShowPlayerOptions(actor,x,y);return;
        }
        var target=displayedPicking?.ObjectAt(x*camera.Width,y*camera.Height)??displayedPicking?.LockerAt(x*camera.Width,y*camera.Height)??displayedPicking?.DoorAt(x*camera.Width,y*camera.Height)??groundTile;
        if(map.ResourceAt(target.X,target.Y) is {} selectedResource && intent.KeepsResourceInteraction(state,selectedResource))
        {
            hud.InspectResource(map,selectedResource,state.ResourceAmount(selectedResource.Id));
            return;
        }
        stopIntent();
        intent.Approach=null;
        if(map.SpawnPoint is {} spawn && (spawn.X,spawn.Y)==target)
        {
            hud.StopControls();
            if(!state.RequestSpawnRegistration(spawn))hud.UpdateWorldMessage("Spawnpoint unavailable.");
            return;
        }
#if MACCATALYST
        if(map.SignAt(target.X,target.Y) is {} sign && state.SignVisible(sign.QuestId,sign.Condition))
        {
            hud.ShowMapSign(sign,state);return;
        }
        if(map.TileTypes.GetValueOrDefault((target.X,target.Y))==88)
        {
            hud.StopControls();
            if(!state.RequestJukebox(target.X,target.Y))hud.UpdateWorldMessage("Jukebox unavailable.");
            return;
        }
        if(map.TileTypes.GetValueOrDefault((target.X,target.Y))==82)
        {
            hud.StopControls();
            if(!state.RequestDungeonBoard(target.X,target.Y))hud.UpdateWorldMessage("Dungeon board unavailable.");
            return;
        }
        if(map.TileTypes.GetValueOrDefault((target.X,target.Y))==80)
        {
            hud.StopControls();
            if(!state.OpenBounties())hud.UpdateWorldMessage("The bounty board is unavailable.");
            return;
        }
#endif
        if(map.IsChair(target.X,target.Y))
        {
            hud.StopControls();
            if(state.Player is {Sitting:false} p && !state.IsOccupied(target.X,target.Y))
                intent.Approach=new(new(WorldObjectKind.Chair,0,target.X,target.Y,state.SceneRevision),p.X,p.Y,Environment.TickCount64);
            else {hud.UpdateWorldMessage("This seat is unavailable.");return;}
            hud.SetDestination(target,camera);return;
        }
        if(map.TileTypes.GetValueOrDefault((target.X,target.Y)) is >=70 and <=77)
        {
            hud.StopControls();
            if(state.Player is {} p)intent.Approach=new(new(WorldObjectKind.Board,0,target.X,target.Y,state.SceneRevision),p.X,p.Y,Environment.TickCount64);
            hud.SetDestination(target,camera);return;
        }
        if(map.TileTypes.GetValueOrDefault((target.X,target.Y))==64)
        {
            hud.StopControls();
#if MACCATALYST
            if(state.InventoryUnsupported)
            {hud.UpdateWorldMessage("Inventory unavailable. Reconnect before filling a container.");return;}
#else
            if(state.InventoryUnsupported || state.Inventory?.Entries.Any(e=>e.ItemId==46 && e.Amount>0 && e.Descriptor is not null)!=true)
            {hud.UpdateWorldMessage(state.InventoryUnsupported?"Inventory unavailable. Reconnect before filling a container.":"You need an empty bucket.");return;}
#endif
            if(state.Player is {} p)intent.Approach=new(new(WorldObjectKind.Water,0,target.X,target.Y,state.SceneRevision),p.X,p.Y,Environment.TickCount64);
            hud.SetDestination(target,camera);return;
        }
        if(map.TileTypes.GetValueOrDefault((target.X,target.Y)) is 60 or 61 or 62)
        {
            hud.StopControls();
#if MACCATALYST
            if(state.Player is {} player && map.CanClickDesktopQuestObject(target.X,target.Y,player.X,player.Y))
            {
                if(map.TileTypes.GetValueOrDefault(target)==62)state.RequestQuestExit(target.X,target.Y);
                else state.RequestQuestObject(target.X,target.Y);
            }
            else hud.UpdateWorldMessage(map.TileTypes.GetValueOrDefault(target)==60
                ?"Stand on the tile to use this object.":"Move next to the object to use it.");
            return;
#else
            if(state.Player is {} p)intent.Approach=new(new(WorldObjectKind.Quest,0,target.X,target.Y,state.SceneRevision),p.X,p.Y,Environment.TickCount64);
            hud.SetDestination(target,camera);return;
#endif
        }
        if(map.TileTypes.GetValueOrDefault((target.X,target.Y))==67 && map.ChestAt(target.X,target.Y) is not null)
        {
            hud.StopControls();
            if(!canOpenChest(target.X,target.Y)){hud.UpdateWorldMessage("This chest requires a key.");return;}
            if(state.Player is {} p)intent.Approach=new(new(WorldObjectKind.Chest,0,target.X,target.Y,state.SceneRevision),p.X,p.Y,Environment.TickCount64);
            hud.SetDestination(target,camera);return;
        }
        if(map.ResourceAt(target.X,target.Y) is {} resource)
        {
            hud.StopControls();
            hud.InspectResource(map,resource,state.ResourceAmount(resource.Id));
            if(state.ResourceDepleted(resource.Id))return;
            if(state.Player is not {} p)return;
            var tool=p.Equipment.Count>3?items.Find(p.Equipment[3]):null;
            if(resource.Type is >2 && !resource.MatchesTool(tool))
            {hud.InspectResource(map,resource,state.ResourceAmount(resource.Id),"Equip the right gathering tool first.");return;}
            intent.Approach=new(new(WorldObjectKind.Resource,resource.Id,target.X,target.Y,state.SceneRevision),p.X,p.Y,Environment.TickCount64);
            hud.SetDestination(target,camera);return;
        }
        if(map.IsLocker(target.X,target.Y))
        {
            hud.StopControls();
            if(!state.RequestLockerOpen(target.X,target.Y))hud.UpdateWorldMessage("Stand next to the locker to open it.");
            transfers.Update();return;
        }
        if(state.Player is {} picker && Math.Abs(picker.X-target.X)+Math.Abs(picker.Y-target.Y)<=1
            && state.GroundItems.Where(i=>i.X==target.X && i.Y==target.Y).OrderByDescending(i=>i.Id).FirstOrDefault() is {} item)
        {
            intent.RouteTarget=null;intent.Approach=null;hud.SetDestination(null,camera);state.RequestPickup(item.Id);return;
        }
        if(intent.StandForGroundTap(state.Player,()=>
        {
            hud.StopControls();
            hud.SetDestination(null,camera);
            state.RequestSit(false);
        }))return;
#if MACCATALYST
        if(!DesktopInputSettings.ClickWalk)return;
#endif
        blockedPortal(target.X,target.Y);
        intent.RouteTarget=(map.CanWalk(target.X,target.Y,state.Doors) || canOpenPortal(target.X,target.Y)) && !state.IsWalkOccupied(target.X,target.Y)?target:null;
        hud.SetDestination(intent.RouteTarget,camera);
        intent.LastRoutePosition=state.Player is {} origin ? (origin.X,origin.Y) : null;
        intent.RouteDeadline=Environment.TickCount64+3000;
    }
}
