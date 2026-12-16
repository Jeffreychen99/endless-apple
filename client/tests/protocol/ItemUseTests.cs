using Endless.Apple.Protocol;

internal static class ItemUseTests
{
    public static async Task<int> RunAsync()=>await RunAuraPotionAsync()+await RunSoundBoxAsync()+await RunFairysodaAsync()+await RunExperienceAsync()+await RunHairAsync()+await RunCureAsync()+await RunKnowledgeAsync()+await RunResetAsync()+await RunOrdinaryAsync();
    public static async Task<int> RunOrdinaryAsync()
    {
        var checks=0;
        foreach(var mode in new[]{"success","last","malformed","wrong-count","wrong-identity","refused","bad-refusal","silent"})
            checks+=await Run(mode);
        foreach(var type in new[]{5,30,36,37,38,41,47})
        foreach(var mode in new[]{"success","last","malformed","wrong-count","wrong-identity","wrong-type","refused"})checks+=await Run(mode,type);
        foreach(var mode in new[]{"success","transition-first","ack-last","late-position","malformed","wrong-type","refused"})checks+=await Run(mode,4);
        foreach(var type in new[]{3,4,5,30})
        {
            byte[] common=[2,100,..EoWire.Number(type,1),..EoWire.Number(2,2),1,1,1,1,1,1,1,1,..EoWire.Number(2,4),..EoWire.Number(9,2)];
            byte[] packet=type switch {3=>[..common,..Enumerable.Repeat((byte)1,14)],4=>common,_=>[..common,..EoWire.Number(16,1)]};
            for(var i=0;i<packet.Length;i++)
            {
                try {WorldItemUse.Parse(packet.AsSpan(0,i));throw new Exception("Truncated special use accepted.");}
                catch(InvalidDataException){checks++;}
            }
            if(type==5){if(WorldItemUse.Parse(packet).Skin!=15)throw new Exception("Melt must use official skin clamp.");checks++;}
            var malformed=packet.ToArray();malformed[^1]=255;
            try {WorldItemUse.Parse(malformed);throw new Exception("Invalid special-use number accepted.");}
            catch(InvalidDataException){checks++;}
        }
        return checks;
    }
    public static async Task<int> RunSoundBoxAsync()
    {
        var checks=0;
        foreach(var mode in new[]{"success","last","snapshot-first","wrong-count","wrong-identity","wrong-type","malformed","refused","sound-target-changed"})checks+=await Run(mode,35);
        byte[] reply=[2,100,..EoWire.Number(35,1),..EoWire.Number(2,2),1,1,1,1,1,1,1,1,..EoWire.Number(2,4),..EoWire.Number(9,2)];
        for(var i=0;i<reply.Length;i++)
        {try{WorldItemUse.Parse(reply.AsSpan(0,i));throw new Exception("Truncated sound-box reply accepted.");}catch(InvalidDataException){checks++;}}
        if(!WorldItemUse.SupportsItem(35,3) || WorldItemUse.SupportsItem(35,null) || WorldItemUse.SupportsItem(35,0) || WorldItemUse.SupportsItem(35,1000))throw new Exception("Unverified sound metadata accepted");checks++;
        try{WorldItemUse.Parse([..reply,1]);throw new Exception("Unverified sound-box suffix accepted.");}catch(InvalidDataException){checks++;}
        return checks;
    }
    public static async Task<int> RunAuraPotionAsync()
    {
        var checks=0;
        foreach(var mode in new[]{"success","last","snapshot-first","wrong-count","wrong-identity","wrong-type","malformed","refused","aura-active","aura-queued","aura-other-active","aura-after-send","aura-unknown","aura-zero"})checks+=await Run(mode,45);
        byte[] reply=[2,100,..EoWire.Number(45,1),..EoWire.Number(2,2),1,1,1,1,1,1,1,1,..EoWire.Number(2,4),..EoWire.Number(9,2),..EoWire.Number(3,2)];
        for(var length=0;length<reply.Length;length++)
        {try{WorldItemUse.Parse(reply.AsSpan(0,length));throw new Exception("Truncated visual potion reply accepted.");}catch(InvalidDataException){checks++;}}
        foreach(var bad in new byte[][]{[..reply,1],[..reply[..^2],255,1]})
        {try{WorldItemUse.Parse(bad);throw new Exception("Malformed visual potion reply accepted.");}catch(InvalidDataException){checks++;}}
        if(WorldItemUse.Parse(reply) is not {Type:45,PlayerEffectId:3,Hp:null,Tp:null,Stamina:null,Attributes:null})throw new Exception("Potion effect did not remain separate from vitals.");checks++;
        return checks;
    }
    public static async Task<int> RunFairysodaAsync()
    {
        var checks=0;
        foreach(var mode in new[]{"success","last","effect-first","effect-last","snapshot-first","wrong-count","wrong-identity","wrong-type","malformed","refused"})checks+=await Run(mode,44);
        byte[] reply=[2,100,..EoWire.Number(44,1),..EoWire.Number(2,2),1,1,1,1,1,1,1,1,..EoWire.Number(2,4),..EoWire.Number(9,2)];
        for(var i=0;i<reply.Length;i++)
        {try{WorldItemUse.Parse(reply.AsSpan(0,i));throw new Exception("Truncated Fairysoda reply accepted.");}catch(InvalidDataException){checks++;}}
        var result=WorldItemUse.Parse(reply);
        if(!WorldItemUse.SupportsItem(44,2) || result.Hp is not null || result.Tp is not null || result.Stamina is not null || result.Attributes is not null)throw new Exception("Fairysoda invented an effect.");checks++;
        try{WorldItemUse.Parse([..reply,1]);throw new Exception("Unverified Fairysoda suffix accepted.");}catch(InvalidDataException){checks++;}
        return checks;
    }
    public static async Task<int> RunExperienceAsync()
    {
        var checks=0;
        foreach(var mode in new[]{"success","last","effect-first","effect-last","snapshot-first","wrong-count","wrong-identity","wrong-type","malformed","refused"})checks+=await Run(mode,6);
        byte[] reply=[2,100,..EoWire.Number(6,1),..EoWire.Number(2,2),1,1,1,1,1,1,1,1,..EoWire.Number(2,4),..EoWire.Number(9,2)];
        for(var i=0;i<reply.Length;i++)
        {try{WorldItemUse.Parse(reply.AsSpan(0,i));throw new Exception("Truncated EXP-item reply accepted.");}catch(InvalidDataException){checks++;}}
        var result=WorldItemUse.Parse(reply);
        if(result.Hp is not null || result.Tp is not null || result.Stamina is not null || result.Skin is not null || result.HairColor is not null)throw new Exception("EXP item invented an effect.");checks++;
        return checks;
    }
    public static async Task<int> RunResetAsync()
    {
        var checks=0;
        foreach(var mode in new[]{"success","snapshot-first","reset-first","wrong-count","wrong-type","refused","reset-missing-points","reset-missing-attributes","reset-low-level","reset-class","reset-unknown-target","reset-equipped-refusal"})checks+=await Run(mode,8);
        if(!WorldItemUse.SupportsItem(8,0) || !WorldItemUse.SupportsItem(8,1) || WorldItemUse.SupportsItem(8,null) || WorldItemUse.SupportsItem(8,2))throw new Exception("Unknown reset service enabled");checks++;
        return checks;
    }
    public static async Task<int> RunKnowledgeAsync()
    {
        var checks=0;
        foreach(var mode in new[]{"success","last","snapshot-first","wrong-count","wrong-identity","wrong-type","malformed","refused"})checks+=await Run(mode,42);
        byte[] packet=[2,100,..EoWire.Number(42,1),..EoWire.Number(2,2),1,1,1,1,1,1,1,1,..EoWire.Number(2,4),..EoWire.Number(9,2)];
        for(var i=0;i<packet.Length;i++)
        {try{WorldItemUse.Parse(packet.AsSpan(0,i));throw new Exception("Truncated knowledge reply accepted.");}catch(InvalidDataException){checks++;}}
        var result=WorldItemUse.Parse(packet);
        if(result.Attributes is not null || result.MaxHp is not null)throw new Exception("Book invented stats.");checks++;
        return checks;
    }
    public static async Task<int> RunHairAsync()
    {
        var checks=0;
        foreach(var mode in new[]{"success","last","snapshot-first","wrong-count","wrong-identity","wrong-type","malformed","refused","appearance-timeout"})checks+=await Run(mode,31);
        return checks;
    }
    public static async Task<int> RunCureAsync()
    {
        var checks=0;
        foreach(var mode in new[]{"success","last","snapshot-first","profile-first","wrong-count","wrong-identity","wrong-type","malformed","refused","missing-profile","missing-appearance","equipment-changed"})checks+=await Run(mode,32);
        byte[] packet=[2,100,..EoWire.Number(32,1),..EoWire.Number(2,2),1,1,1,1,1,1,1,1,..EoWire.Number(2,4),..EoWire.Number(9,2),..Enumerable.Repeat((byte)1,34)];
        for(var i=0;i<packet.Length;i++)
        {try{WorldItemUse.Parse(packet.AsSpan(0,i));throw new Exception("Truncated cure reply accepted.");}catch(InvalidDataException){checks++;}}
        for(var i=19;i<packet.Length;i++)
        {var bad=packet.ToArray();bad[i]=255;try{WorldItemUse.Parse(bad);throw new Exception("Invalid cure effect accepted.");}catch(InvalidDataException){checks++;}}
        return checks;
    }
    public static Task<int> RunTicketChargeAsync()=>Run("ticket-charge",3);
    private static async Task<int> Run(string mode,int type=3)
    {
        using var scenario=ScenarioTiming.Measure("ItemUseTests/"+type+"/"+mode,"virtual");
        var clock=new ManualTimeProvider();
        var checks=0;
        void Check(bool ok,string why){if(!ok)throw new Exception(mode+": "+why);checks++;}
        byte[] N(int value,int width)=>EoWire.Number(value,width);
        byte[] Item(int variant=0)=>[..N(2,2),..N(variant,1),1,1,1,1,1,1,1];
        byte[] Ticket()=>[..N(748,2),1,1,1,1,1,1,1,1];
        var ticketObserved=false;
        var item=ItemDescriptor.Parse(Item());var other=ItemDescriptor.Parse(Item(1));
        var count=mode=="last"?1:3;int? soundTarget=3;
        var world=new RechargedWorldState(42,timeProvider:clock,equipmentType:id=>id==2?type:id==748?43:0,itemEffectTarget:id=>id==2 && type==47?9804:id==2 && type==35?soundTarget:id==2 && type==8?mode=="reset-class"?1:mode=="reset-unknown-target"?null:0:null);
        world.QuestItemEligible=id=>id==9804;
        if(type==45){world.WorldEffectDuration=id=>id is 3 or 21?5000:null;world.CutsceneEffectSound=id=>id==3?2:id==21?16:null;}
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(12));using var stream=new SyntheticPeerStream();
        var pump=new VirtualSessionPump(clock,stream.WaitForInputIdleAsync);
        void Send(byte[] body,int key=6)
        {
            var opcode=(body[0],body[1]) switch
            {
                (243,232)=>(63,55),(2,103)=>(2,16),(100,232)=>(53,55),(242,227)=>(62,52),(13,224)=>(12,49),(5,30)=>(5,7),(241,226)=>(61,51),(2,100)=>(2,13),(31,100)=>(26,13),
                (3,214)=>(3,37),(241,227)=>(61,52),(2,227)=>(2,52),(3,216)=>(3,40),(22,216)=>(19,40),(2,232)=>(2,55),(21,80)=>(18,12),
                _=>throw new Exception("Missing fixture opcode")
            };
            body[0]=(byte)opcode.Item1;body[1]=(byte)opcode.Item2;
            stream.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
        }
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);
        N(25,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);
        Send([241,226,..N(10,2),..N(70,2),..Item(),..N(count,4),..Item(1),..N(5,4),..(mode=="ticket-charge"?Ticket().Concat(N(4,4)).ToArray():[])]);
        Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        if(type==32)Send([241,227,..N(2,1),..N(3,2),1,1,1,1,1,1,1,1,..Enumerable.Repeat((byte)1,220)],20);
        var stage=0;var writes=0;var appearanceWrites=0;var profileWrites=0;var done=false;
        byte[] Reply(int variant=0)
        {
            byte[] common=[2,100,..N(mode=="wrong-type"?(type==4?30:4):type,1),..Item(variant),..N(mode=="wrong-count"?count:count-1,4),..N(9,2)];
            var replyType=EoWire.Number(common.AsSpan(2,1));
            return replyType switch {3=>[..common,..N(25,2),..N(4,2),..N(6,2),..N(50,3),..N(4,3),..N(6,2)],
                32=>[..common,..N(140,3),..N(120,3),..new[]{11,22,33,44,55,66}.SelectMany(v=>N(v,2)),..new[]{7,9,80,60,5}.SelectMany(v=>N(v,3)),..N(0,1)],
                4 or 6 or 8 or 31 or 35 or 36 or 37 or 38 or 41 or 47 or 42 or 44=>common,45=>[..common,..N(mode=="aura-unknown"?64008:mode=="aura-zero"?0:3,2)],_=>[..common,..N(7,1)]};
        }
        void IndependentEffect(){if(type==44)Send([243,232,..N(70,2)],20);else Send([2,232,..N(5000,4),254],20);}
        void ResetState()
        {
            if(mode!="reset-missing-points")Send([100,232,..N(9,2),..N(14,2),..N(100,3),..N(100,3),..N(100,2)],20);
            if(mode!="reset-missing-attributes")Send([242,227,..Enumerable.Repeat((byte)1,12),..N(25,3),..N(100,3),..N(0,3),..N(100,3),..Enumerable.Repeat((byte)1,16)],20);
        }
        void Transition()=>Send([3,216,..N(0,1)],20);
        void Completion()=>Send([22,216,..N(0,1)],20);
        void Position()
        {
            var arrived=actor.ToArray();arrived[2]=N(5,1)[0];arrived[3]=N(6,1)[0];
            Send([13,224,.."Preview"u8.ToArray(),255,..arrived,255],20);
        }
        void CureAppearance()
        {var fresh=actor.ToArray();N(140,3).CopyTo(fresh,21);N(120,3).CopyTo(fresh,27);Send([13,224,.."Preview"u8.ToArray(),255,..fresh,255],20);}
        stream.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            if(type==32 && body[0]==1 && body[1]==42)
            {
                appearanceWrites++;
                Check(world.ItemUsePending && world.Attributes is {Strength:11,Charisma:66,Armor:5} && world.Player is {Hp:25,MaxHp:140,MaxTp:120},"cure consumes and updates stats before refreshing appearance");
                if(mode is not ("profile-first" or "missing-appearance"))CureAppearance();
                return;
            }
            if(type==32 && body[0]==1 && body[1]==52)
            {
                profileWrites++;Check(world.ItemUsePending,"cure must wait for both refreshes");
                var profile=Enumerable.Repeat((byte)1,301).ToArray();N(42,2).CopyTo(profile,0);
                if(mode!="missing-profile")Send([2,227,.."Preview"u8.ToArray(),..Enumerable.Repeat((byte)255,8),..profile],20);
                if(mode=="profile-first")CureAppearance();
                return;
            }
            if(type==31 && body[0]==1 && body[1]==42)
            {
                appearanceWrites++;Check(world.ItemUsePending && (world.Inventory!.Entries.SingleOrDefault(e=>e.Descriptor==item)?.Amount??0)==count-1,"consumption waits for own appearance");
                if(mode!="appearance-timeout")
                {var fresh=actor.ToArray();fresh[16]=N(8,1)[0];Send([13,224,.."Preview"u8.ToArray(),255,..fresh,255],20);}
                return;
            }
            if(body[0]!=30 || body[1]!=13)return;
            writes++;
            Check(body.Length==13 && body.AsSpan(3).SequenceEqual(Item()),"request carries exact ten-byte identity");
            Check(world.Inventory!.Entries.Single(e=>e.Descriptor==item).Amount==count && world.Player!.Hp==25,"no optimistic consumption or recovery");
            if(type==35)Check(world.TakeItemSounds().Length==0,"no audio before a confirmed result");
            if(type==45)Check(world.PlayerEffects.All(e=>e.PlayerId!=42) && world.TakeWorldEffectSounds().SequenceEqual(mode=="aura-other-active"?new[]{2}:Array.Empty<int>()),"no potion visual or audio before confirmation");
            Check(!world.RequestUse(item) && !world.RequestPickup(1) && !world.RequestAttack() && !world.RequestSit(true),"pending use blocks conflicting actions");
            if(mode=="silent")return;
            if(mode=="bad-refusal"){Send([31,100,255],20);return;}
            if(type==8)Check(!world.Apply([2,103,255,254]) && world.ItemUsePending,"malformed reset refusal preserves pending state");
            if(mode=="reset-equipped-refusal"){Send([2,103,..N(1,2)],20);return;}
            if(mode=="refused"){Send([31,100,..N(0,1)],20);return;}
            if(mode=="wrong-identity")Send(Reply(1),20);
            var ack=Reply();if(mode=="malformed")ack=ack[..^1];
            if(type==4 && mode is "success" or "transition-first" or "ack-last" or "late-position")
            {
                if(mode is "transition-first" or "ack-last")Transition();
                if(mode=="ack-last"){Position();Completion();Send(ack,20);}
                else
                {
                    Send(ack,20);
                    if(mode is "success" or "late-position")Transition();
                    if(mode=="late-position")Completion();
                    Position();
                    if(mode!="late-position")Completion();
                }
                return;
            }
            if(type==31)Send([13,224,.."Preview"u8.ToArray(),255,..actor,255],20);
            if(mode=="snapshot-first")Send([241,226,..N(9,2),..N(70,2),..Item(),..N(count-1,4),..Item(1),..N(5,4)],20);
            if(mode=="ticket-charge")Send([3,214,..Ticket(),..N(3,4),..N(9,2),..N(0,1)],20);
            if(mode=="effect-first")IndependentEffect();
            if(type==8 && mode=="reset-first")ResetState();
            if(mode=="aura-after-send")Send([21,80,..N(42,2),..N(21,2)],20);
            Send(ack,20);
            if(type==8 && mode is "success" or "snapshot-first" or "reset-missing-points" or "reset-missing-attributes")ResetState();
            if(mode=="effect-last")IndependentEffect();
            if(mode is "success" or "last")Send(Reply(),20);
        };
        try
        {
            var running=world.RunAsync(stream,session,new RechargedWelcome(1,55,1,2,100){SessionId=42,Points=type==8?new(3,14):null,Attributes=type==8?new(2,2,2,2,2,2,1,2,3,4,5):null,Experience=type==8?new(0,mode=="reset-low-level"?0:700000,0):null},w=>
            {
                if(!w.Entered)return;
                if(stage==0 && mode is "aura-active" or "aura-other-active")
                {
                    var target=mode=="aura-active"?42:43;
                    if(target==43){var friend=actor.ToArray();N(43,2).CopyTo(friend,0);w.Apply([13,224,.."Friend"u8.ToArray(),255,..friend,255]);}
                    w.Apply([21,80,..N(target,2),..N(3,2)]);
                    if(mode=="aura-active"){Check(!w.CanRequestUse(item) && !w.RequestUse(item),"an existing own-player effect blocks visual potion consumption");done=true;stop.Cancel();return;}
                }
                if(type==32 && w.Equipment is null){Check(!w.CanRequestUse(item),"entered cure request requires equipment baseline");return;}
                if(stage==0 && type==8 && mode is "reset-low-level" or "reset-class" or "reset-unknown-target")
                {Check(!w.CanRequestUse(item) && !w.RequestUse(item),"unsupported or low-level reset");done=true;stop.Cancel();return;}
                if(stage==0){stage=1;if(type==41){Check(!w.CanRequestUse(item),"Stimpack requires confirmed downed state");w.Apply([21,150,..N(1,1),..N(42,2)]);Check(w.Player!.Downed && !w.RequestManualMove(1),"downed state blocks movement");}Check(!w.CanRequestUse(ItemDescriptor.Parse([..N(3,2),1,1,1,1,1,1,1,1])),"non-healing item unavailable");Check(w.RequestUse(item),"use accepted");
                    if(mode=="sound-target-changed")soundTarget=2;
                    if(mode=="equipment-changed")w.Apply([241,227,..N(5,1),..N(3,2),1,1,1,1,1,1,1,1,..Enumerable.Repeat((byte)1,220)]);
                    if(mode=="aura-queued")w.Apply([21,80,..N(42,2),..N(3,2)]);
                }
                else if(stage==1 && mode=="ticket-charge" && w.ItemUsePending && w.Inventory!.Entries.Single(e=>e.ItemId==748).Amount==3)
                {ticketObserved=true;Check(w.Inventory.Entries.Single(e=>e.Descriptor==item).Amount==count && w.Player!.Hp==25,"unrelated ticket balance cannot acknowledge a pending heal or invent its effects");}
                else if(stage==1 && type==4 && w.ItemUsePending)
                {
                    Check(!w.RequestAttack() && !w.RequestMove(0) && !w.RequestFace(0),"scroll holds gameplay until consumption and arrival are confirmed");
                    if(mode=="late-position" && w.SceneRevision>0 && w.PendingTransition is null)Check(w.Player is null,"map completion alone cannot invent scroll arrival");
                }
                else if(stage==1 && !w.ItemUsePending && (mode!="effect-last" || (type==44?w.Player?.Stamina==70:w.Experience?.Total==5000)))
                {
                    var success=mode is "ticket-charge" or "success" or "last" or "wrong-identity" or "transition-first" or "ack-last" or "late-position" or "effect-first" or "effect-last" or "snapshot-first" or "profile-first" or "reset-first" or "aura-other-active" or "aura-after-send" or "aura-unknown" or "aura-zero";
                    Check((w.Inventory!.Entries.SingleOrDefault(e=>e.Descriptor==item)?.Amount??0)==(success || mode is "appearance-timeout" or "missing-profile" or "missing-appearance" or "reset-missing-points" or "reset-missing-attributes"?count-1:count),"exact remaining count");
                    Check(w.Inventory.Entries.Single(e=>e.Descriptor==other).Amount==5,"other variant untouched");
                    var effects=type switch {3=>w.Player is {Hp:50,Tp:4,Stamina:6},5=>w.Player is {Hp:25,Skin:7,HairColor:0,HairStyle:0},
                        8=>w.Points is {StatPoints:9,SkillPoints:14} && w.Attributes is {Strength:0,Charisma:0} && w.Player is {Hp:25},
                        32=>w.Player is {Hp:25,Tp:0,MaxHp:140,MaxTp:120} && w.Attributes is {Strength:11,Intelligence:22,Wisdom:33,Agility:44,Constitution:55,Charisma:66,MinDamage:7,MaxDamage:9,Accuracy:80,Evade:60,Armor:5} && w.Equipment is {Mode:2} && w.Equipment.Slots[0]==0,
                        31=>w.Player is {Hp:25,Skin:0,HairColor:0,HairStyle:8},
                        30=>w.Player is {Hp:25,Skin:0,HairColor:7,HairStyle:0},6 or 35 or 36 or 37 or 38 or 41 or 47 or 42 or 44 or 45=>w.Player is {Hp:25,Skin:0,HairColor:0,HairStyle:0},_=>w.Player is {Hp:25,X:5,Y:6} && !w.TransitionPending};
                    Check(success?effects && w.Inventory.Weight==9:w.Player!.Hp==25 && w.Inventory.Weight==(mode is "appearance-timeout" or "missing-profile" or "missing-appearance" or "reset-missing-points" or "reset-missing-attributes"?9:10),"atomic confirmed effects");
                    Check(w.InventoryUnsupported==(mode is "malformed" or "wrong-count" or "wrong-type" or "bad-refusal" or "silent" or "appearance-timeout" or "missing-profile" or "missing-appearance" or "reset-missing-points" or "reset-missing-attributes"),"ambiguous mutation locks inventory; refusal does not");
                    if(w.InventoryUnsupported)
                    {
                        var known=w.Inventory!;
                        w.Apply([241,226,..N(known.Weight,2),..N(70,2),..known.Entries.SelectMany(entry=>entry.Descriptor!.ToArray().Concat(N(entry.Amount,4)))]);
                        Check(w.InventoryUnsupported && !w.CanRequestUse(item),"a fresh bag cannot settle an ambiguous item effect or allow another use");
                        var locked=w.Inventory;w.Apply([2,100,..N(43,1),..Ticket(),..N(2,4),..N(9,2)]);
                        Check(w.InventoryUnsupported && ReferenceEquals(locked,w.Inventory) && !w.CanRequestUse(item),"a ticket balance cannot unlock a separately unconfirmed item effect");
                    }
                    if(mode=="ticket-charge")Check(ticketObserved && w.Inventory!.Entries.Single(e=>e.ItemId==748).Amount==3,"ticket balance and separately confirmed healing both survive ordered delivery");
                    if(type==32)
                    {
                        Check(appearanceWrites==(success || mode is "missing-profile" or "missing-appearance"?1:0) && profileWrites==appearanceWrites,"one appearance/profile refresh after confirmed cure only");
                        if(!success && mode is not ("missing-profile" or "missing-appearance"))Check(w.Attributes is null && w.Equipment!.Slots[0]==3,"invalid/refused cure preserves attributes and equipment");
                    }
                    if(type==35)Check(w.TakeItemSounds().SequenceEqual(success?new[]{3}:Array.Empty<int>()) && w.TakeItemSounds().Length==0,"one sound only after matching confirmed consumption");
                    if(type==45)
                    {
                        var expected=mode=="aura-after-send"?2:mode=="aura-queued" || success && mode is not ("aura-unknown" or "aura-zero")?1:0;
                        Check(w.PlayerEffects.Count(e=>e.PlayerId==42)==expected,"only confirmed potion or independent notices attach original effects");
                        var sounds=w.TakeWorldEffectSounds();Check(sounds.SequenceEqual(mode=="aura-after-send"?new[]{16,2}:expected>0?new[]{2}:Array.Empty<int>()),"original effect bank follows each accepted authoritative effect exactly once");
                        Check(expected==0 || !w.CanRequestUse(item),"own visual effect blocks another potion until metadata expiry");
                    }
                    if(type==44)Check(w.Player!.Stamina==(mode is "effect-first" or "effect-last"?70:null) && w.Points is null && w.Attributes is null,"Fairysoda consumption cannot invent stamina, stats or point rewards");
                    if(type==42)Check(w.Points is null && w.Attributes is null && w.Skills is null,"knowledge does not invent skills or point rewards");
                    if(type==6)Check(w.Experience?.Total==(mode is "effect-first" or "effect-last"?5000:null),"EXP must come from its independent absolute update");
                    if(success)
                    {
                        var confirmed=w.Inventory;var confirmedPlayer=w.Player;
                        w.Apply(Reply());
                        Check(w.Inventory==confirmed && w.Player==confirmedPlayer,"duplicate reply after completion does not mutate again");
                        if(type==35)Check(w.TakeItemSounds().Length==0,"duplicate consumption never replays sound");
                        if(type==45)Check(w.TakeWorldEffectSounds().Length==0,"duplicate potion acknowledgement never replays its effect sound");
                    }
                    if(type==31)Check(appearanceWrites==(success || mode is "appearance-timeout" or "missing-profile" or "missing-appearance"?1:0),"one appearance refresh after valid consumption only");
                    done=true;stop.Cancel();
                }
            },stop.Token,tick:_=>pump.Tick());
            await pump.RunAsync(running,stop.Token);
        }
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        Check(done && writes==(mode is "sound-target-changed" or "equipment-changed" or "reset-low-level" or "reset-class" or "reset-unknown-target" or "aura-active" or "aura-queued"?0:1),"bounded completion without retry");return checks;
    }
}
