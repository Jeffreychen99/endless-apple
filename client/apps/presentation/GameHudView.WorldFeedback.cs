using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private readonly DestinationMarker destinationMarker=new(){AccessibilityIdentifier="world-destination",IsAccessibilityElement=true};
    private readonly DestinationMarker spellTargetMarker=new(){AccessibilityIdentifier="world-spell-target",IsAccessibilityElement=true};
    private readonly UILabel spellTargetCaption=Text("",13.75f);
    private readonly UILabel recoveryNotice=Text("",13.75f);
    private readonly UILabel harvestNotice=Text("",13.75f);
    private readonly UIActivityIndicatorView harvestSpinner=new(UIActivityIndicatorViewStyle.Medium)
    {Color=UIColor.FromRGB(234,197,112),HidesWhenStopped=true,UserInteractionEnabled=false};
    private readonly UILabel entityVisibilityNotice=Text("",13.75f);
    private readonly UILabel distanceNotice=Text("Faraway NPCs may not be shown",12);
    private bool distantEntitiesMayBeHidden;
    private WorldCamera? markerCamera;
    private double displayedScale=1;
    private (int X,int Y)? destination;
    public WorldSpellHighlight? SpellHighlight {get;private set;}
    public double? SpellTargetViewportY=>SpellHighlight is null?null:
        Math.Clamp((double)(playerSkillTargets.PresentationArea.Y-World.Frame.Y)*.8/Math.Max(1,(double)World.Bounds.Height),.1,.5);
    private ScenePosition? spellTargetPosition;
    private WorldMap? inspectedResourceMap;
    private MapResource? inspectedResource;
    private string? resourceHint;
    private void SetupWorldFeedback()
    {
        distanceNotice.AccessibilityIdentifier="world-distance-notice";
        distanceNotice.UserInteractionEnabled=false;distanceNotice.TextAlignment=UITextAlignment.Center;
        distanceNotice.BackgroundColor=UIColor.FromRGBA(20,24,28,200);distanceNotice.Hidden=true;
        World.AddSubview(distanceNotice);
        World.InsertSubview(destinationMarker,0);World.InsertSubview(spellTargetMarker,0);
        ConfigureWorldNotice(spellTargetCaption,"skill-target-caption");
        ConfigureWorldNotice(recoveryNotice,"hud-recovery");
        ConfigureWorldNotice(harvestNotice,"hud-harvest-progress");
        harvestNotice.AddSubview(harvestSpinner);
        ConfigureWorldNotice(entityVisibilityNotice,"hud-entity-visibility");
        AddSubviews(spellTargetCaption,recoveryNotice,entityVisibilityNotice,harvestNotice);
        harvestNotice.Hidden=true;
        spellTargetCaption.Hidden=recoveryNotice.Hidden=entityVisibilityNotice.Hidden=true;
    }
    private static void ConfigureWorldNotice(UILabel label,string identifier)
    {
        label.AccessibilityIdentifier=identifier;label.TextAlignment=UITextAlignment.Center;
        label.BackgroundColor=UIColor.FromRGBA(35,25,15,240);label.UserInteractionEnabled=false;
        label.Layer.BorderWidth=1;label.Layer.BorderColor=UIColor.FromRGB(173,132,63).CGColor;
    }

    public void SetDestination((int X,int Y)? tile,WorldCamera? camera)
    {destination=sceneLocked?null:tile;markerCamera=camera;LayoutWorldMarkers();}
    public void PresentWorldFeedback(WorldFrameOutput frame,WorldFrameInput input,(int X,int Y)? goal)
    {
        var player=input.Actors.FirstOrDefault(a=>a.Id==input.PlayerId);
        destination=sceneLocked?null:WorldDestinationFeedback.Resolve(destination,goal,player is null?null:(player.X,player.Y),frame.PlayerPosition);
        markerCamera=frame.Camera;
        distantEntitiesMayBeHidden=frame.DistantEntitiesMayBeHidden;
        // A completed old render cannot restore a canceled/replaced selection.
        spellTargetPosition=input.SpellHighlight==SpellHighlight?frame.SpellTargetPosition:null;
        LayoutWorldMarkers();
    }
    private void SetSpellHighlight(int id,WorldSpellHighlight? target)
    {
        if(hudDisposed){SpellHighlight=null;return;}
        if(SpellHighlight==target)return;
        SpellHighlight=target;spellTargetPosition=null;
        spellTargetCaption.Text=target is null?null:$"{skills.Catalog.Find(id)?.Name??"Spell"} → {target.Name}";
        spellTargetCaption.Hidden=target is null || sceneLocked;
        LayoutWorldMarkers();SetNeedsLayout();ViewportChanged?.Invoke();
    }
    private void LayoutWorldMarkers()
    {
        var tile=reviewedTileSkill is {} spell?new ScenePosition(spell.Target.X,spell.Target.Y):destination is {} goal?new ScenePosition(goal.X,goal.Y):(ScenePosition?)null;
        PlaceWorldMarker(destinationMarker,tile);
        PlaceWorldMarker(spellTargetMarker,spellTargetPosition);
        var noticeHidden=!distantEntitiesMayBeHidden || !mapOverview.Hidden || sceneLocked;
        if(distanceNotice.Hidden!=noticeHidden)distanceNotice.Hidden=noticeHidden;
        if(!noticeHidden)
        {
            var box=new CGRect(8,Math.Max(0,(double)World.Bounds.Height-30),Math.Max(0,(double)World.Bounds.Width-16),24);
            if(distanceNotice.Frame!=box)distanceNotice.Frame=box;
        }
    }
    private void PlaceWorldMarker(DestinationMarker marker,ScenePosition? position)
    {
        var hidden=position is null || markerCamera is null || !mapOverview.Hidden || sceneLocked;
        if(marker.Hidden!=hidden)marker.Hidden=hidden;
        if(marker.AccessibilityElementsHidden!=hidden)marker.AccessibilityElementsHidden=hidden;
        if(marker.IsAccessibilityElement==hidden)marker.IsAccessibilityElement=!hidden;
        if(marker.Hidden){marker.SetAccessiblePosition(null);if(marker.Superview is not null)marker.RemoveFromSuperview();return;}
        if(marker.Superview is null)World.InsertSubview(marker,0);
        if(position is not {} tile || markerCamera is not {} camera)return;
        var point=new WorldView(camera,displayedScale).Project(tile.X,tile.Y);
        var sx=(double)World.Bounds.Width/camera.Width;var sy=(double)World.Bounds.Height/camera.Height;
        var frame=new CGRect((point.X-32*displayedScale)*sx,(point.Y-16*displayedScale)*sy,64*displayedScale*sx,32*displayedScale*sy);
        if(marker.Frame!=frame)marker.Frame=frame;
        marker.SetAccessiblePosition(tile);
    }
    public void InspectResource(WorldMap map,MapResource resource,int? amount,string? hint=null)
    {
        inspectedResourceMap=map;inspectedResource=resource;resourceHint=hint;
        SetWorldNotice(WorldResourceInspection.Describe(resource,itemCatalog,amount).Description+(hint is null?"":$"\n{hint}"),NoticeSource.Resource,repeat:true);
    }
    private void RefreshResourceInspection(WorldMap? map,IReadOnlyDictionary<int,int>? amounts)
    {
        if(map is null || !ReferenceEquals(map.Resources,inspectedResourceMap?.Resources))
        {inspectedResourceMap=null;inspectedResource=null;resourceHint=null;SetWorldNotice(null,NoticeSource.Resource);return;}
        if(inspectedResource is not {} node || noticeSource!=NoticeSource.Resource || worldMessage.Hidden)return;
        var amount=amounts is not null && amounts.TryGetValue(node.Id,out var value)?(int?)value:null;
        SetWorldNotice(WorldResourceInspection.Describe(node,itemCatalog,amount).Description+(resourceHint is null?"":$"\n{resourceHint}"),NoticeSource.Resource);
    }
    public void UpdateRecovery(bool checkingPosition,WorldRecoveryRequirement requirement)
    {
        var message=checkingPosition?"Checking position…":requirement.HasFlag(WorldRecoveryRequirement.PositionRefresh)?"Position unconfirmed · reconnect to continue"
            :requirement.HasFlag(WorldRecoveryRequirement.InventoryRefresh)?"Item actions unavailable · reconnect to continue":null;
        if(recoveryNotice.Text==message)return;
        recoveryNotice.Text=message;recoveryNotice.Hidden=message is null;SetNeedsLayout();
    }
    private void UpdateHarvestProgress(WorldHarvest harvest)
    {
        var message=sceneLocked?null:harvest.Phase switch
        {
            HarvestPhase.WaitingForChallenge=>"Waiting to harvest…",
            HarvestPhase.Harvesting=>"Harvesting…",
            HarvestPhase.AwaitingReward=>"Confirming harvest…",
            _=>null
        };
        if(harvestNotice.Text==message)return;
        harvestNotice.Text=message;harvestNotice.Hidden=message is null;
        if(message is null)harvestSpinner.StopAnimating();else harvestSpinner.StartAnimating();
        SetNeedsLayout();
    }
    private Foundation.NSTimer? entityNoticeTimer;
    private string? desiredEntityNotice;
    private int entityNoticeGeneration;
    private bool urgentEntityNotice;
    private long entityNoticeShownAt;
    private const int AttackerNoticeMinimumMilliseconds=500;
    public void UpdateEntityVisibility(string? message,bool urgent=false)
    {
        if(!urgent)message=null; // Routine appearance recovery is silent.
        if(desiredEntityNotice==message && urgentEntityNotice==urgent)return;
        var generation=++entityNoticeGeneration;
        desiredEntityNotice=message;urgentEntityNotice=urgent;
        entityNoticeTimer?.Invalidate();entityNoticeTimer?.Dispose();entityNoticeTimer=null;
        var delay=message is not null?0:
            Math.Max(0,AttackerNoticeMinimumMilliseconds-(Environment.TickCount64-entityNoticeShownAt));
        if(delay==0){PresentEntityNotice(message);return;}
        entityNoticeTimer=Foundation.NSTimer.CreateTimer(TimeSpan.FromMilliseconds(delay),_=>
        {if(generation!=entityNoticeGeneration)return;entityNoticeTimer?.Invalidate();entityNoticeTimer?.Dispose();entityNoticeTimer=null;if(!hudDisposed)PresentEntityNotice(desiredEntityNotice);});
        Foundation.NSRunLoop.Main.AddTimer(entityNoticeTimer,Foundation.NSRunLoopMode.Common);
    }
    private void PresentEntityNotice(string? message)
    {
        if(entityVisibilityNotice.Text==message || message is null && entityVisibilityNotice.Hidden)return;
        if(message is not null)entityNoticeShownAt=Environment.TickCount64;
        entityVisibilityNotice.Text=message;entityVisibilityNotice.Hidden=message is null;SetNeedsLayout();
    }
#if DEBUG
    internal async Task VerifyEntityNoticeGraceAsync()
    {
        LayoutIfNeeded();var layouts=HudLayoutPasses;
        UpdateEntityVisibility("Updating nearby entities…");await Task.Delay(100);
        if(!entityVisibilityNotice.Hidden)throw new InvalidOperationException("Transient entity update flashed before grace.");
        UpdateEntityVisibility(null);await Task.Delay(350);LayoutIfNeeded();
        if(!entityVisibilityNotice.Hidden || HudLayoutPasses!=layouts)throw new InvalidOperationException("Transient entity update caused a notice or root layout.");
    }
#endif
    private void DisposeWorldFeedback()
    {entityNoticeGeneration++;entityNoticeTimer?.Invalidate();entityNoticeTimer?.Dispose();entityNoticeTimer=null;harvestSpinner.StopAnimating();harvestSpinner.Dispose();harvestNotice.Dispose();distanceNotice.Dispose();destinationMarker.Dispose();spellTargetMarker.Dispose();spellTargetCaption.Dispose();recoveryNotice.Dispose();entityVisibilityNotice.Dispose();}
    private void LayoutWorldFeedback(double width,double controlY)
    {
        var y=World.Frame.Y+6;
        recoveryNotice.Frame=new CGRect(18,y,width-36,44);
        if(!recoveryNotice.Hidden)y+=48;
        harvestNotice.Frame=new CGRect(18,y,width-36,36);
        harvestSpinner.Frame=new CGRect(8,8,20,20);
        if(!harvestNotice.Hidden)y+=40;
        entityVisibilityNotice.Frame=new CGRect(18,y,width-36,36);
        if(!entityVisibilityNotice.Hidden)y+=40;
        spellTargetCaption.Frame=new CGRect(18,y,width-36,36);
        var area=new CGRect(0,Math.Max((double)World.Frame.Y,controlY-300),width,Math.Min(300,controlY-World.Frame.Y));
        playerSkillTargets.PresentationArea=npcSkillTargets.PresentationArea=area;
        LayoutWorldMarkers();
    }
}
