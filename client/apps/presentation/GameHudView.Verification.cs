using CoreGraphics;
using Foundation;
using UIKit;
using Endless.Apple.World;
using Endless.Apple.Protocol;

namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
#if DEBUG
    internal void PreviewMovementHold(int? direction)=>joystick.PreviewHold(direction);
    internal void PreviewMovementZoom(double value){zoom=WorldZoom.Clamp(value);ViewportChanged?.Invoke();}

#if MACCATALYST
    internal void PreviewDesktopAudio(string root,bool expectedFootsteps)
    {
        ShowAudio(root);
        if(SceneSoundPlayer.BankEnabled(WorldSoundBank.Walk)!=expectedFootsteps ||
            !SceneSoundPlayer.BankEnabled(WorldSoundBank.Attack) || SceneSoundPlayer.BankEnabled(WorldSoundBank.Died)!=expectedFootsteps ||
            audioOptions is null)
            throw new InvalidOperationException("Incorrect desktop audio preference.");
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--desktop-audio-proof"))
        {
            audioOptions.VerifyDesktopBankToggles();
            NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>
            {
                CaptureDesktopPreview("eo-desktop-audio-offline");
                Console.WriteLine("PASS: desktop instrument, personal and guild audio toggles.");
            });
        }
    }
    internal void PreviewMapDisplay(bool alternate)
    {
        Select("Map");mapOverview.SetMapDisplay(alternate,!alternate);
    }
#endif
    internal void VerifyMapMarkerRefresh()=>BeginInvokeOnMainThread(()=>
    {
        LayoutIfNeeded();
        SetVitalsPreviewDiagnostics(mapOverview.VerifyRefreshAllocations());
    });
    internal void VerifyFeatureBindings(WorldMap map,ClassCatalog classes,NpcCatalog npcs)
    {
        InstallationIdentity.VerifyPersistence();
        // Deliberately not entered: real controller bindings must refuse unavailable actions.
        // Accepted packet flows are covered by the engine's session/transaction suites.
        var state=new RechargedWorldState(42);var destinations=0;var interactions=0;var stopped=0;
        var inventoryController=new WorldInventoryController(state,this,itemCatalog,classes,()=>destinations++);
        var skillController=new WorldSkillController(state,this,npcs,itemCatalog,classes,()=>map,()=>27,()=>interactions++);
        WorldDialogueBindings.Bind(state,this);WorldSocialBindings.Bind(state,this,()=>stopped++,inventoryController.Update);
        var transferController=new WorldTransferController(state,this,npcs,skillController.Requirement);
        var id=Enumerable.Range(1,itemCatalog.Count).First(id=>itemCatalog.Find(id)?.Type==10);
        var item=ItemDescriptor.Parse([..EoWire.Number(id,2),1,1,1,1,1,1,1,1]);
        if(CanEquipItem?.Invoke(item)!=false || CanDropItem?.Invoke(item,1)!=false)throw new InvalidOperationException("Unavailable session exposed ready inventory actions.");
        UseRequested?.Invoke(item);EquipRequested?.Invoke(item);SitRequested?.Invoke(false);
        SkillRequested?.Invoke(6);SkillCanceled?.Invoke();SkillsRequested?.Invoke();
        QuestHistoryRequested?.Invoke();QuestJournalRequested?.Invoke();QuestReplyRequested?.Invoke(1);QuestSelectionRequested?.Invoke(1);DialogueDismissed?.Invoke();
        ShopTradeRequested?.Invoke(true,item,1);ShopCraftRequested?.Invoke(0);ShopDismissed?.Invoke();
        EmoteRequested?.Invoke(0);ChatEditingStarted?.Invoke();
        inventoryController.Update();transferController.Update();
        if(destinations!=3 || interactions!=1 || stopped!=2 || state.Entered)throw new InvalidOperationException("Feature bindings lost their input-cancellation responsibilities.");
    }
    internal void VerifyStableActionRefresh()
    {
        characterDetails.VerifyAppearanceRefresh();
        var weapon=Enumerable.Range(1,itemCatalog.Count).First(id=>itemCatalog.Find(id)?.Type==10);
        selected="Bag";selectedDescriptor=ItemDescriptor.Parse([..EoWire.Number(weapon,2),1,1,1,1,1,1,1,1]);
        var ready=true;CanEquipItem=_=>ready;
        UpdateActionState(true,false,null,false,null);UpdateItemUseState(false,null);LayoutIfNeeded();
        var updates=itemActionPresentations;var layouts=HudLayoutPasses;
        for(var i=0;i<100;i++){UpdateActionState(true,false,null,false,null);UpdateItemUseState(false,null);LayoutIfNeeded();}
        if(updates!=itemActionPresentations || layouts!=HudLayoutPasses)throw new InvalidOperationException("Unchanged actions republished native controls or requested root layout.");
        ready=false;UpdateActionState(true,false,null,false,null);
        if(equipWeapon.Enabled || itemActionPresentations!=updates+1)throw new InvalidOperationException("Live eligibility was suppressed by stable item identity.");
        ready=true;UpdateActionState(true,false,null,false,null);
        if(!equipWeapon.Enabled)throw new InvalidOperationException("Ready action did not recover.");
        selectedDescriptor=null;selected="Paperdoll";RefreshEquipmentAction();
        SetVitalsPreviewDiagnostics("Action refresh: 100 unchanged updates · 0 presentations · 0 root layouts · live readiness passed");
    }
    internal void VerifyTeardownWithActiveSkill()
    {
        UpdateSkills(new([new(270,0)],Environment.TickCount64),false,null,_=>true);
        ChoosePlayerSkillTargets=_=>[new(43,"Fixture friend",1,1)];CanUsePlayerSkill=(_,_)=>true;
        UseSkill(270);Dispose();Dispose();
    }
    public async Task VerifyStatFlashAsync()
    {
        await Task.Delay(500);
        var wasExpanded=expanded;var wasSelected=selected;
        selected="Stats";expanded=true;RefreshPanel();LayoutIfNeeded();
        var balances=new WorldPointBalances(3,14);
        var started=Environment.TickCount64;var transitions=0;var prior=statPointBright;
        var blockedSamples=0;
        try
        {
            // Reproduce rapid ready/pending updates during held movement without
            // a server, packet mutation or spending any synthetic points.
            while(Environment.TickCount64-started<3200)
            {
                var pendingStep=(Environment.TickCount64-started)%250<150;
                UpdateTraining(14,balances,_=>!pendingStep,available:_=>true);
                Update(currentPlayer,!pendingStep);
                stats.VerifyStatFlash(statPointBright,!pendingStep);
                if(Math.Abs(statPointBorder.Alpha-(statPointBright?1:.15f))>.001)
                    throw new InvalidOperationException("Stats border lost the triangle pulse.");
                if(pendingStep)blockedSamples++;
                if(prior!=statPointBright){transitions++;prior=statPointBright;}
                await Task.Delay(35);
            }
            if(transitions<4 || blockedSamples<10)throw new InvalidOperationException("Stat pulse regression did not exercise walking and both frames.");
            World.AccessibilityValue+=" · Stat pulse checks passed";
            Console.WriteLine("PASS: stat pulse, movement readiness and pending stat controls.");
        }
        catch(Exception error){World.AccessibilityValue+=" · Stat pulse checks failed: "+error.Message;}
        finally
        {
            UpdateTraining(14,balances,_=>true);Update(currentPlayer,true);
            selected=wasSelected;expanded=wasExpanded;RefreshPanel();LayoutIfNeeded();
        }
    }
    public void VerifyPlayerInspection(WorldActor visitor)
    {
#if MACCATALYST
        var priorPaperdollOpen=desktopPaperdollOpen;
#endif
        var priorProfile=currentPaperdoll;
        var priorActors=nearbyActors;
        var priorSelected=selected;var priorExpanded=expanded;
        var viewport=World.Frame;
        InspectPlayer(visitor);
        var equipment=new WorldEquipment(0,new int[15],new int[8]);
        var wrong=new WorldPaperdoll(visitor.Id+1,1,0,1,"Wrong","","","","","","",equipment);
        currentPaperdoll=null;UpdatePaperdoll(wrong);
        if(currentPaperdoll is not null)throw new InvalidOperationException("Stale paperdoll reply replaced selected target.");
        var right=wrong with {PlayerId=visitor.Id,Name=visitor.Name};UpdatePaperdoll(right);
        if(currentPaperdoll!=right || PaperdollActor?.Id!=visitor.Id)throw new InvalidOperationException("Remote profile did not match selection.");
        RefreshPanel();LayoutIfNeeded();
        if(World.Frame!=viewport)throw new InvalidOperationException("Remote inspection moved the camera.");
        ShowPlayerOptions(visitor,.99,.99);
        UpdatePlayers(currentPlayer is {} own?[own]:[]);
        if(!playerOptions.Hidden)throw new InvalidOperationException("Options survived target disappearance.");
#if MACCATALYST
        desktopPaperdollOpen=priorPaperdollOpen;
#endif
        inspectedActor=null;currentPaperdoll=priorProfile;selected=priorSelected;expanded=priorExpanded;inspectionDeadline=default;UpdatePlayers(priorActors);RefreshPanel();
        Console.WriteLine("Player inspection: identity correlation, remote profile, stable viewport, disappeared-target cancellation passed.");
    }
    public async Task VerifyInteractionsAsync()
    {
        var originalFrame=Frame;
        var originalExpanded=expanded;
        var originalSelected=selected;
        try
        {
            foreach(var size in new[]{new CGSize(320,568),new CGSize(393,852),originalFrame.Size})
            {
                Frame=new CGRect(originalFrame.Location,size);
                expanded=false;SetNeedsLayout();LayoutIfNeeded();
                var viewport=World.Frame;var rendering=RenderSize;
                var controlFrame=controls.Frame;
                foreach(var panel in new[]{"Bag","Chat","Skills","Stats","Players","Paperdoll","Quests","Map"})
                {
                    selected=panel;
                    foreach(var open in new[]{true,false})
                    {
                        expanded=open;RefreshPanel();LayoutIfNeeded();
                        if(World.Frame!=viewport || RenderSize!=rendering || controls.Frame!=controlFrame)
                            throw new InvalidOperationException("Menu changed the world projection or controls.");
                    }
                }
            }
        }
        finally
        {
            Frame=originalFrame;expanded=originalExpanded;selected=originalSelected;
            RefreshPanel();LayoutIfNeeded();
        }
        var button=(UIButton)controls.ViewWithTag(10)!;
        var enabled=button.Enabled;
        Update(currentPlayer,false,true);
        if(!button.Enabled || button.Highlighted)throw new InvalidOperationException("Movement pending changed Attack visual state.");
        UpdateActionState(false,false,null,false,null);
        if(!sit.Enabled || sit.Selected || sit.Highlighted)throw new InvalidOperationException("Movement pending changed Sit/Stand visual state.");
        var postureRequests=0;
        void Posture(bool value)=>postureRequests++;
        SitRequested+=Posture;
        try {sit.SendActionForControlEvents(UIControlEvent.TouchUpInside);}
        finally {SitRequested-=Posture;}
        if(postureRequests!=0)throw new InvalidOperationException("Movement-pending posture dispatched.");
        Update(currentPlayer,true,true);
        UpdateActionState(true,false,null,false,null);
        var count=0;
        void Count()=>count++;
        AttackRequested+=Count;
        try
        {
            button.Enabled=true;
            button.SendActionForControlEvents(UIControlEvent.TouchDown);
            // Exercise update-sampled held input at the existing permitted cadence.
            await Task.Delay(1600);
            if(count<2 || count>4)throw new InvalidOperationException($"Held attack did not repeat: requests={count}, attached={Window is not null}, enabled={button.Enabled}, inputClockActive={inputDisplayLink is not null}, mainThread={NSThread.IsMain}.");
            button.SendActionForControlEvents(UIControlEvent.TouchUpInside);
            var released=count;
            await Task.Delay(750);
            if(count!=released)throw new InvalidOperationException("Attack continued after release.");
            button.SendActionForControlEvents(UIControlEvent.TouchDown);
            button.SendActionForControlEvents(UIControlEvent.TouchCancel);
            var cancelled=count;
            await Task.Delay(750);
            if(count!=cancelled)throw new InvalidOperationException("Attack continued after cancellation.");
            button.SendActionForControlEvents(UIControlEvent.TouchDown);
            StopControls();
            var stopped=count;
            await Task.Delay(750);
            if(count!=stopped)throw new InvalidOperationException("Attack continued after lifecycle stop.");
        }
        finally {StopControls();button.Enabled=enabled;AttackRequested-=Count;}
        await joystick.VerifyHoldAsync();
        Console.WriteLine("HUD checks passed: stable projection/controls at three sizes across all drawers; attack hold/release/cancel/lifecycle stop.");
    }
#endif
}
