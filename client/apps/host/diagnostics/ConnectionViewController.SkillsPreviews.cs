#if DEBUG
using Foundation;
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

public sealed partial class ConnectionViewController
{
    private static void ConfigureStaminaCostPreview(GameHudView hud,WorldActor original,Action<WorldActor> update)
    {
        var root=ClientBundle.WorldAssets;
        var catalog=ClientAssets.For(root).Store.Skills;
        var id=Enumerable.Range(1,catalog.Count).Single(id=>catalog.Find(id)?.Name=="Double Dash");
        var world=new RechargedWorldState(original.Id){SkillUseDefinition=id=>catalog.Find(id)?.Use};
        var row=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(original.Id,2).CopyTo(row,0);EoWire.Number(100,3).CopyTo(row,18);EoWire.Number(100,3).CopyTo(row,21);
        world.Apply([13,224,.."Preview"u8.ToArray(),255,..row,255]);
        void Vital(int mode,int value)=>world.Apply([2,59,..EoWire.Number(mode,1),..EoWire.Number(0,2),..EoWire.Number(value,3),..EoWire.Number(100,3)]);
        Vital(0,75);Vital(1,0);var roster=WorldSkills.Parse([241,103,..EoWire.Number(id,2),..EoWire.Number(0,2)]);var available=false;
        hud.SkillResourceRestriction=world.SkillResourceRestriction;
        void Present()
        {
            var actor=world.Player!;update(original with {Hp=100,MaxHp=100,Tp=actor.Tp,MaxTp=actor.MaxTp,Stamina=actor.Stamina,MaxStamina=actor.MaxStamina});
            hud.UpdateSkills(roster,false,null,skill=>world.SkillResourceRestriction(skill)is null);hud.ShowSkills();
        }
        hud.AttackRequested+=()=>{available=!available;Vital(1,available?10:0);Present();};Present();
    }
    private static void ConfigureSkillResourcePreview(GameHudView hud,WorldActor original,Action<WorldActor> update)
    {
        var world=new RechargedWorldState(original.Id);var row=Enumerable.Repeat((byte)1,52).ToArray();
        EoWire.Number(original.Id,2).CopyTo(row,0);EoWire.Number(100,3).CopyTo(row,18);EoWire.Number(100,3).CopyTo(row,21);
        EoWire.Number(75,3).CopyTo(row,24);EoWire.Number(100,3).CopyTo(row,27);
        byte[] appearance=[13,224,.."Preview"u8.ToArray(),255,..row,255];world.Apply(appearance);
        byte[] Resource(int mode,int amount)=>[2,59,..EoWire.Number(mode,1),..EoWire.Number(9,2),..EoWire.Number(amount,3),..EoWire.Number(100,3)];
        world.Apply(Resource(1,60));var step=0;
        hud.AttackRequested+=()=>
        {
            switch(step++%3)
            {
                case 0:world.Apply(Resource(0,20));break;
                case 1:world.Apply(Resource(1,10));world.Apply(appearance);world.Apply(Resource(0,20));break;
                case 2:world.Apply(Resource(1,100));break;
            }
            var state=world.Player!;update(original with {Hp=state.Hp,MaxHp=state.MaxHp,Tp=state.Tp,MaxTp=state.MaxTp,Stamina=state.Stamina,MaxStamina=state.MaxStamina});
        };
    }
    private void ConfigureSkillsPreview(GameHudView hud)
    {
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--persist-quick-cast-preview"))
            hud.RestoreQuickCast("offline-ui-test",NSProcessInfo.ProcessInfo.Arguments.Contains("--other-character-preview")?2:1);
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--discover-skill-preview")){ConfigureDiscoverSkillPreview(hud);return;}
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--npc-skill-preview")){ConfigureNpcSkillPreview(hud);return;}
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--tile-skill-preview")){ConfigureTileSkillPreview(hud);return;}
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--player-heal-skill-preview") || NSProcessInfo.ProcessInfo.Arguments.Contains("--npc-support-skill-preview")){ConfigurePlayerHealSkillPreview(hud);return;}
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--area-party-skill-preview")){ConfigureAreaPartySkillPreview(hud);return;}
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--prepared-self-skill-preview")){ConfigurePreparedSelfSkillPreview(hud);return;}
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--self-skill-preview")){ConfigureSelfSkillPreview(hud);return;}
        WorldSkills Snapshot()=>WorldSkills.Parse([241,103,..EoWire.Number(1,2),..EoWire.Number(0,2),..EoWire.Number(4,2),..EoWire.Number(180,2),..EoWire.Number(6,2),..EoWire.Number(0,2)]);
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--skills-cached-empty-preview"))
        {
            var empty=WorldSkills.Parse([241,103]);var requests=0;
            hud.UpdateSkills(empty,false,null);hud.SetSkillPreviewValue("skill refresh requests 0");
            hud.SkillsRequested+=()=>{requests++;hud.SetSkillPreviewValue($"skill refresh requests {requests}");hud.UpdateSkills(empty,false,null);};
            hud.ShowSkills();return;
        }
        var preview=Snapshot();
        hud.SkillsRequested+=async ()=>
        {
            hud.UpdateSkills(preview,true,"Loading skills…");await Task.Delay(600);
            preview=NSProcessInfo.ProcessInfo.Arguments.Contains("--skills-empty-preview")?WorldSkills.Parse([241,103]):Snapshot();
            hud.UpdateSkills(preview,false,null);
        };
        hud.ShowSkills();
    }
    private static void ConfigureDiscoverSkillPreview(GameHudView hud)
    {
        var value=new WorldSkills([new(9,0)],Environment.TickCount64);
        WorldNpcSkillTarget[] targets=[new(17,2,"Goat",4,5,0,1),new(18,2,"Goat",6,5,0,2)];
        hud.ChooseNpcSkillTargets=_=>targets;hud.CanUseNpcSkill=(_,target)=>targets.Contains(target);
        hud.NpcSkillRequested+=(_,target)=>hud.UpdateWorldMessage(target.NpcId==17?"Goat: no weakness found":"Goat: weakness discovered!");
        void Refresh(){hud.UpdateSkills(value,false,null,_=>true);hud.SetSkillPreviewValue("local inspections · server casts 0 · HP 100 · TP 75");}
        hud.SkillsRequested+=Refresh;Refresh();hud.ShowSkills();
    }
    private static void ConfigureNpcSkillPreview(GameHudView hud)
    {
        var value=new WorldSkills([new(228,0),new(715,0)],Environment.TickCount64);
        WorldNpcSkillTarget[] targets=[new(17,2,"Goat",4,5,0,1),new(18,2,"Goat",6,5,0,2)];
        var uses=0;var pending=false;string? message=null;
        bool Allowed(int id)=>!pending && value.Entries.FirstOrDefault(s=>s.Id==id) is {} row && value.Remaining(row,Environment.TickCount64)==0;
        void Refresh(){hud.UpdateSkills(value,pending,null,Allowed,message);hud.SetSkillPreviewValue($"actor casts {uses} · HP 100 · creature HP unchanged");}
        WorldPlayerSkillTarget[] players=[new(42,"Preview",0,1),new(43,"Friend",0,2)];
        hud.ChoosePlayerSkillTargets=id=>Allowed(id)?players:[];
        hud.CanUsePlayerSkill=(id,target)=>Allowed(id) && players.Contains(target);
        hud.ChooseNpcSkillTargets=id=>Allowed(id)?targets:[];
        hud.CanUseNpcSkill=(id,target)=>Allowed(id) && targets.Contains(target);
        async void Cast(int id)
        {
            if(!Allowed(id))return;
            uses++;pending=true;message="Skill sent to server. Refreshing cooldowns…";Refresh();await Task.Delay(400);
            value=new(value.Entries.Select(s=>s.Id==id?s with {CooldownSeconds=30}:s).ToArray(),Environment.TickCount64);pending=false;message="Skill sent to server.";Refresh();
        }
        hud.NpcSkillRequested+=(id,target)=>{if(hud.CanUseNpcSkill?.Invoke(id,target)==true)Cast(id);};
        hud.PlayerSkillRequested+=(id,target)=>{if(hud.CanUsePlayerSkill?.Invoke(id,target)==true)Cast(id);};
        hud.SkillsRequested+=Refresh;Refresh();hud.ShowSkills();
    }
    private void ConfigureTileSkillPreview(GameHudView hud)
    {
        var value=new WorldSkills([new(224,0),new(200,0)],Environment.TickCount64);
        var generation=0;var uses=0;var pending=false;int? preparing=null;string? message=null;
        bool Allowed(int id)=>preparing is null && !pending && value.Entries.FirstOrDefault(s=>s.Id==id) is {} row && value.Remaining(row,Environment.TickCount64)==0;
        void Refresh(){hud.UpdateSkills(value,pending,null,Allowed,message,preparing);hud.SetSkillPreviewValue($"tile casts {uses} · HP 100 · TP 75");}
        void Cancel(){generation++;preparing=null;message="Skill use canceled.";Refresh();}
        hud.ChooseSkillTile=(id,x,y)=>Allowed(id) && x is >=0 and <=249 && y is >=0 and <=249?new(x,y,0):null;
        hud.CanUseTileSkill=(id,tile)=>Allowed(id) && tile.SceneRevision==0;
        hud.SkillCanceled+=Cancel;stopWorldIntent=Cancel;hud.SkillsRequested+=Refresh;
        hud.TileSkillRequested+=async(id,target)=>
        {
            if(hud.CanUseTileSkill?.Invoke(id,target)!=true)return;
            var chosen=++generation;preparing=id;
            for(var remaining=hud.SkillPreparation(id)??0;remaining>0;remaining-=100)
            {message=$"Preparing skill… {(remaining+999)/1000}s";Refresh();await Task.Delay(Math.Min(100,remaining));if(chosen!=generation)return;}
            preparing=null;pending=true;uses++;message="Skill sent to server. Refreshing cooldowns…";Refresh();await Task.Delay(400);
            value=new(value.Entries.Select(s=>s.Id==id?s with {CooldownSeconds=30}:s).ToArray(),Environment.TickCount64);pending=false;message="Skill sent to server.";Refresh();
        };
        Refresh();hud.ShowSkills();
    }
    private static void ConfigurePlayerHealSkillPreview(GameHudView hud)
    {
        var includeCreature=NSProcessInfo.ProcessInfo.Arguments.Contains("--npc-support-skill-preview");
        WorldNpcSkillTarget[] creatures=includeCreature?[new(17,2,"Goat",4,5,0,1)]:[];
        var value=WorldSkills.Parse([241,103,..EoWire.Number(270,2),..EoWire.Number(0,2),..EoWire.Number(296,2),..EoWire.Number(0,2)]);
        WorldPlayerSkillTarget[] targets=[new(42,"Preview",0,1),new(43,"Friend",0,2)];
        var uses=0;var pending=false;string? message=null;
        bool Allowed(int id)=>!pending && value.Entries.FirstOrDefault(s=>s.Id==id) is {} row && value.Remaining(row,Environment.TickCount64)==0;
        void Refresh(){hud.UpdateSkills(value,pending,null,Allowed,message);hud.SetSkillPreviewValue($"skill uses {uses} · HP 100 · Friend HP 40"+(includeCreature?" · Creature HP 40":""));}
        hud.ChoosePlayerSkillTargets=id=>id is 270 or 296 && Allowed(id)?targets:[];
        hud.CanUsePlayerSkill=(id,target)=>id is 270 or 296 && Allowed(id) && targets.Contains(target);
        async void Send(int id)
        {
            uses++;pending=true;message="Skill sent to server. Refreshing cooldowns…";Refresh();await Task.Delay(400);
            value=new(value.Entries.Select(s=>s.Id==id?s with {CooldownSeconds=30}:s).ToArray(),Environment.TickCount64);pending=false;message="Skill sent to server.";Refresh();
        }
        hud.ChooseNpcSkillTargets=id=>id is 270 or 296 && Allowed(id)?creatures:[];
        hud.CanUseNpcSkill=(id,target)=>id is 270 or 296 && Allowed(id) && creatures.Contains(target);
        hud.PlayerSkillRequested+=(id,target)=>{if(hud.CanUsePlayerSkill?.Invoke(id,target)==true)Send(id);};
        hud.NpcSkillRequested+=(id,target)=>{if(hud.CanUseNpcSkill?.Invoke(id,target)==true)Send(id);};
        hud.SkillsRequested+=Refresh;Refresh();hud.ShowSkills();
    }
    private static void ConfigureAreaPartySkillPreview(GameHudView hud)
    {
        var special=NSProcessInfo.ProcessInfo.Arguments.Contains("--special-skill-preview");
        var value=WorldSkills.Parse([241,103,..(special?new[]{571,224}:new[]{133,287,224}).SelectMany(id=>EoWire.Number(id,2).Concat(EoWire.Number(0,2)))]);
        var party=false;var pending=false;var uses=0;string? message=null;
        bool Allowed(int id)=>!pending && hud.SkillDefinition(id) is {} definition
            && definition.Mode!=WorldSkillUseMode.Coordinate && (definition.Mode!=WorldSkillUseMode.Party || party)
            && value.Entries.FirstOrDefault(s=>s.Id==id) is {} row && value.Remaining(row,Environment.TickCount64)==0;
        void Refresh(){hud.UpdateSkills(value,pending,null,Allowed,message,partyAvailable:party);hud.World.AccessibilityValue=$"skill uses {uses} · party {party} · HP 100 · TP 75";}
        hud.SkillsRequested+=Refresh;hud.AttackRequested+=()=>{party=!party;Refresh();};
        hud.SkillRequested+=async id=>
        {
            if(!Allowed(id))return;uses++;pending=true;message="Skill sent to server. Refreshing cooldowns…";Refresh();await Task.Delay(400);
            value=new(value.Entries.Select(s=>s.Id==id?s with {CooldownSeconds=30}:s).ToArray(),Environment.TickCount64);
            pending=false;message="Skill sent to server.";Refresh();
        };
        Refresh();hud.ShowSkills();
    }
    private static void ConfigurePreparedSelfSkillPreview(GameHudView hud)
    {
        var value=WorldSkills.Parse([241,103,..EoWire.Number(14,2),..EoWire.Number(0,2),..EoWire.Number(18,2),..EoWire.Number(0,2),..EoWire.Number(1,2),..EoWire.Number(0,2)]);
        var uses=0;var generation=0;int? preparing=null;var pending=false;string? message=null;
        bool Allowed(int id)=>preparing is null && !pending && value.Entries.FirstOrDefault(s=>s.Id==id) is {} row && value.Remaining(row,Environment.TickCount64)==0;
        void Refresh(){hud.UpdateSkills(value,pending,null,Allowed,message,preparing);hud.World.AccessibilityValue=$"skill uses {uses} · HP 100 · TP 75";}
        hud.SkillsRequested+=Refresh;
        hud.SkillCanceled+=()=>{generation++;preparing=null;message="Skill use canceled.";Refresh();};
        hud.SkillRequested+=async id=>
        {
            if(!Allowed(id))return;var selected=++generation;var delay=hud.SkillPreparation(id)??0;preparing=id;
            for(var remaining=delay;remaining>0;remaining-=100)
            {message=$"Preparing skill… {(remaining+999)/1000}s";Refresh();await Task.Delay(Math.Min(100,remaining));if(selected!=generation)return;}
            preparing=null;pending=true;uses++;message="Skill sent to server. Refreshing cooldowns…";Refresh();await Task.Delay(400);
            value=new(value.Entries.Select(s=>s.Id==id?s with {CooldownSeconds=NSProcessInfo.ProcessInfo.Arguments.Contains("--quick-cast-preview")?5:30}:s).ToArray(),Environment.TickCount64);pending=false;message="Skill sent to server.";Refresh();
        };
        Refresh();hud.ShowSkills();
    }
    private static void ConfigureSelfSkillPreview(GameHudView hud)
    {
        var value=WorldSkills.Parse([241,103,..EoWire.Number(1,2),..EoWire.Number(0,2),..EoWire.Number(4,2),..EoWire.Number(20,2),..EoWire.Number(6,2),..EoWire.Number(0,2)]);
        var pending=false;var uses=0;string? message=null;
        bool Allowed(int id)=>!pending && hud.SupportsSkill(id) && value.Entries.FirstOrDefault(s=>s.Id==id) is {} entry && value.Remaining(entry,Environment.TickCount64)==0;
        void Refresh()
        {
            hud.UpdateSkills(value,pending,null,Allowed,message);
            hud.World.AccessibilityValue=$"skill uses {uses} · HP 100 · TP 75";
        }
        hud.SkillsRequested+=async()=>{pending=true;Refresh();await Task.Delay(400);pending=false;Refresh();};
        hud.SkillRequested+=async id=>
        {
            if(!Allowed(id))return;uses++;pending=true;message="Skill sent to server. Refreshing cooldowns…";Refresh();await Task.Delay(700);
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--self-skill-refusal-preview"))message="You are exhausted (no more tp)";
            else{value=new(value.Entries.Select(s=>s.Id==id?s with {CooldownSeconds=30}:s).ToArray(),Environment.TickCount64);message="Skill sent to server.";}
            pending=false;Refresh();
        };
        Refresh();hud.ShowSkills();
    }
}
#endif
