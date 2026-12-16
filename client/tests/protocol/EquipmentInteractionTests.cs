using Endless.Apple.Protocol;
using Endless.Apple.Playtest;
using Endless.Apple.World;
using System.Threading.Channels;

internal static class EquipmentInteractionTests
{
    public static async Task<int> RunAsync()
    {
        var checks=0;
        foreach(var slot in Enum.GetValues<EquipmentSlot>())checks+=await RoundTrip(slot);
        checks+=await RoundTrip(EquipmentSlot.Ring2,true);
        checks+=await RoundTrip(EquipmentSlot.Hat,cursed:true);
        checks+=await RoundTrip(EquipmentSlot.Weapon,cursed:true);
        checks+=await RoundTrip(EquipmentSlot.CosmeticArmor,style:true)+await RoundTrip(EquipmentSlot.CosmeticHat,style:true);
        checks+=await RoundTrip(EquipmentSlot.Shield,inlineAppearance:true);
        checks+=await RoundTrip(EquipmentSlot.Weapon,inlineAppearance:true);
        checks+=await RoundTrip(EquipmentSlot.Weapon,inlineAppearance:true,current:true);
        checks+=await RoundTrip(EquipmentSlot.Ring2,inlineAppearance:true,current:true);
        checks+=await ReplaceCurrentWeapon();
        checks+=await ReplaceCurrentWeapon(shield:true);
        checks+=await ReplaceCurrentWeapon(wrongReturned:true);
        checks+=await SequentialEquipment();
        checks+=await SequentialEquipment(corruptPrevious:true);
        checks+=await SequentialEquipment(includeUnequip:true);
        checks+=AppearancePosture();
        checks+=await Posture(false,chair:true);
        checks+=await Posture(false,chair:true,headless:true);
        checks+=await Posture(false)+await Posture(true)+await Posture(false,true)+await Posture(true,true);
        return checks;
    }
    private static async Task<int> RoundTrip(EquipmentSlot slot,bool malformed=false,bool cursed=false,bool style=false,bool inlineAppearance=false,bool current=false)
    {
        var checks=0;
        void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        byte[] N(int n,int size)=>EoWire.Number(n,size);
        byte[] Item(int id,int variant=0)=>[..N(id,2),..N(variant,1),1,1,1,1,1,1,1];
        var item=ItemDescriptor.Parse(Item(2));
        style=style || slot==EquipmentSlot.CosmeticBoots;
        var mode=style?5:0;
        var type=style?slot==EquipmentSlot.CosmeticBoots?14:slot==EquipmentSlot.CosmeticHat?13:12:(int)slot>=15?22+(int)slot-15:(int)slot<9?10+(int)slot:19+((int)slot-9)/2;
        var world=new RechargedWorldState(42,equipmentType:id=>id is 2 or 3?type:null,cursedEquipment:id=>cursed && id==2);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,current?RechargedWireVersion.Current0459:RechargedWireVersion.Current0458);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(3));using var stream=new PeerStream();
        void Send(byte[] body,int key=6)
        {
            var opcode=(body[0],body[1]) switch
            {
                (13,224)=>(12,49),(5,30)=>(5,7),(241,226)=>(61,51),(241,227)=>(61,52),
                (22,227)=>(19,52),(27,227)=>(24,52),(2,227)=>(2,52),_=>throw new Exception("Missing fixture opcode")
            };
            if(current)
            {
                var raw=RechargedIdentifiers0459.Outgoing(body[0],body[1]);
                body[0]=raw.Action;body[1]=raw.Family;
            }
            else {body[0]=(byte)opcode.Item1;body[1]=(byte)opcode.Item2;}
            stream.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
        }
        var slots=new int[23];
        if(EquipmentRules.SubLocation(slot)==1)slots[(int)slot-1]=3;
        byte[] Appearance()
        {
            var data=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(data,0);
            N(100,3).CopyTo(data,18);N(100,3).CopyTo(data,21);
            foreach(var pair in new[]{(EquipmentSlot.Boots,0),(EquipmentSlot.Armor,1),(EquipmentSlot.Hat,2),(EquipmentSlot.Weapon,3),(EquipmentSlot.Shield,4),(EquipmentSlot.CosmeticArmor,1),(EquipmentSlot.CosmeticHat,2),(EquipmentSlot.CosmeticWings,4),(EquipmentSlot.CosmeticShoulderPet,5),(EquipmentSlot.CosmeticPet,6),(EquipmentSlot.CosmeticMount,7),(EquipmentSlot.CosmeticBoots,0)})
                N(slots[(int)pair.Item1]>0?slots[(int)pair.Item1]:EoWire.Number(data.AsSpan(34+pair.Item2*2,2)),2).CopyTo(data,34+pair.Item2*2);
            return [13,224,.."Preview"u8.ToArray(),255,..data,255];
        }
        Send(Appearance());Send([241,226,..N(10,2),..N(70,2),..Item(2),..N(2,4),..Item(2,1),..N(5,4)]);
        Send([241,227,1,..slots.SelectMany(id=>Item(id))]);Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var stage=0;var writes=0;var done=false;
        stream.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            if(body[1]==(current?53:52) && (current?body[0] is 14 or 21:body[0] is 16 or 24))
            {
                writes++;var remove=body[0]==(current?21:24);
                Check(body.Length==15 && body.AsSpan(3,10).SequenceEqual(Item(2)) && body[13]==mode+1 && body[14]==EquipmentRules.SubLocation(slot)+1,"current request preserves descriptor, mode and paired slot");
                Check(world.Inventory!.Entries.Single(e=>e.Descriptor==item).Amount==(remove?1:2),"sending does not mutate inventory");
                Check(!world.RequestEquip(item) && !world.RequestUnequip(slot,item) && !world.RequestAttack(),"pending mutation rejects duplicate input");
                byte[] ack=remove?[27,227,..N(42,2),..Enumerable.Repeat((byte)1,21),..Item(2),body[13],body[14],..N(10,2)]
                    :[22,227,..N(42,2),..Enumerable.Repeat((byte)1,21),..Item(2),..N(1,3),body[13],body[14],..N(10,2)];
                if(inlineAppearance)
                {
                    slots[(int)slot]=remove?0:2;
                    var appearance=new byte[23];
                    Array.Fill(appearance,(byte)1);
                    N(42,2).CopyTo(appearance,0);
                    N(1,1).CopyTo(appearance,2);
                    if(slot is EquipmentSlot.Weapon or EquipmentSlot.Shield)
                        N(slots[(int)slot],2).CopyTo(appearance,5+(slot==EquipmentSlot.Weapon?3:4)*2);
                    appearance.CopyTo(ack,2);
                }
                if(remove && malformed)ack=ack[..^1];
                var duplicate=(byte[])ack.Clone();Send(ack,20);if(remove && !malformed)Send(duplicate,20); // Duplicate ACK must not add twice.
                slots[(int)slot]=remove?0:2;
            }
            if(current && (body[0],body[1]) is (1,53) or (1,44))
                throw new InvalidOperationException("Current verified equipment receipt does not require a profile or appearance query.");
            if(body[0]==1 && body[1]==52)
            {
                Check(world.EquipmentPending,"confirmation still waits for authoritative profile and appearance");
                var profile=Enumerable.Repeat((byte)1,301).ToArray();N(42,2).CopyTo(profile,0);
                for(var i=0;i<23;i++)Item(slots[i]).CopyTo(profile,70+i*10);
                Send([2,227,.."Preview"u8.ToArray(),255,255,255,255,255,255,255,255,..profile],20);if(!inlineAppearance)Send(Appearance(),20);
            }
        };
        try
        {
            await world.RunAsync(stream,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},w=>
            {
                if(!w.Entered)return;
                if(stage==0)
                {
                    stage=1;Check(style?w.CanRequestStyleEquip(item):w.AvailableEquipmentSlot(item)==slot,"empty compatible slot chosen, including second paired slot");
                    Check(style?w.RequestStyleEquip(item):w.RequestEquip(item),"equip accepted");
                }
                else if(stage==1 && !w.EquipmentPending)
                {
                    Check(w.Equipment!.ItemId(slot)==2 && w.Inventory!.Entries.Single(e=>e.Descriptor==item).Amount==1,"equip reconciled");
                    Check(style?!w.CanRequestStyleEquip(item):w.AvailableEquipmentSlot(item)!=slot,"double tap does not replace the occupied slot");
                    Check(!w.RequestUnequip(slot,ItemDescriptor.Parse(Item(2,1))),"wrong variant cannot remove equipped item");
                    if(cursed)
                    {
                        Check(!w.CanRequestUnequip(slot,item) && !w.RequestUnequip(slot,item),"cursed removal rejected before dispatch");
                        Check(slot!=EquipmentSlot.Weapon || !w.CanRequestEquipWeapon(ItemDescriptor.Parse(Item(2,1))) && !w.RequestEquipWeapon(ItemDescriptor.Parse(Item(2,1))),"explicit weapon API cannot bypass cursed replacement policy");
                        Check(!w.EquipmentPending && !w.InventoryUnsupported && w.EquipmentStatus!.Contains("Cursed"),"cursed feedback preserves known inventory and releases controls");
                        done=true;stop.Cancel();return;
                    }
                    stage=2;Check(w.RequestUnequip(slot,item),"unequip accepted");
                }
                else if(stage==2 && !w.EquipmentPending)
                {
                    Check(w.Inventory!.Entries.Single(e=>e.Descriptor==ItemDescriptor.Parse(Item(2,1))).Amount==5,"independent item variant preserved");
                    Check(malformed?w.InventoryUnsupported && w.Equipment!.ItemId(slot)==2 && w.Inventory.Entries.Single(e=>e.Descriptor==item).Amount==1
                        :!w.InventoryUnsupported && w.Equipment!.ItemId(slot)==0 && w.Inventory.Entries.Single(e=>e.Descriptor==item).Amount==2,"unequip applies once or retains state on malformed reply");
                    done=true;stop.Cancel();
                }
            },stop.Token);
        }
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        Check(done && writes==(cursed?1:2),"bounded equipment round trip finishes without retries");return checks;
    }
    private static async Task<int> ReplaceCurrentWeapon(bool shield=false,bool wrongReturned=false)
    {
        byte[] N(int value,int width)=>EoWire.Number(value,width);
        byte[] Item(int id)=>[..N(id,2),1,1,1,1,1,1,1,1];
        var old=ItemDescriptor.Parse(Item(2));
        var replacement=ItemDescriptor.Parse(Item(3));
        var slot=shield?EquipmentSlot.Shield:EquipmentSlot.Weapon;
        var world=new RechargedWorldState(42,equipmentType:id=>id is 2 or 3?(shield?11:10):null);
        using var peer=new SyntheticPeerStream();
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        void Send(byte[] packet)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(packet,world.Entered?20:6,true)));
        void Seed(byte action,byte family,byte[] data)
        {
            var raw=RechargedIdentifiers0459.Outgoing(action,family);
            Send([raw.Action,raw.Family,..data]);
        }
        var actor=Enumerable.Repeat((byte)1,52).ToArray();
        N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);N(2,2).CopyTo(actor,shield?42:40);
        Seed(13,224,[.."Preview"u8.ToArray(),255,..actor,255]);
        Seed(241,226,[..N(0,2),..N(70,2),..Item(3),..N(1,4)]);
        Seed(241,227,[1,..Enumerable.Range(0,23).SelectMany(i=>Item(i==(int)slot?2:0))]);
        Seed(5,30,[3,4,1,254,254,1,254,254,1,255]);
        var stage=0;
        var writes=0;
        var checks=0;
        void Check(bool condition,string message)
        {
            if(!condition)throw new InvalidOperationException(message);
            checks++;
        }
        byte[] Gear(int weapon)
        {
            var appearance=Enumerable.Repeat((byte)1,23).ToArray();
            N(42,2).CopyTo(appearance,0);appearance[2]=2;N(weapon,2).CopyTo(appearance,shield?13:11);
            return appearance;
        }
        peer.Written=frame=>
        {
            var packet=RechargedSession.Transform(frame.AsSpan(2),9,false);
            Check((packet[0],packet[1]) is not ((1,53) or (1,44)),"verified swap sends no auxiliary refresh requests");
            if(packet[1]!=53 || packet[0] is not (14 or 21))return;
            writes++;
            Check(writes==1 && packet[0]==14 && packet.AsSpan(3,10).SequenceEqual(Item(3)) &&
                world.Equipment?.Descriptor(slot)==old && world.Inventory!.Entries.Single().Descriptor==replacement,
                "replacement sends one equip without predicting old item removal");
            Send([12,53,..Gear(3),..Item(3),..N(0,3),1,1,..N(0,2),..Item(wrongReturned?4:2),1,1,1]);
        };
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},w=>
            {
                if(!w.Entered)return;
                if(stage==0){stage=1;Check(w.RequestEquipOrdinary(replacement,slot),"confirmed weapon replacement queues");}
                else if(stage==1 && !w.EquipmentPending)
                {
                    if(wrongReturned)
                        Check(w.InventoryUnsupported && w.Equipment?.Descriptor(slot)==old &&
                            w.Inventory!.Entries.Single().Descriptor==replacement,
                            "mismatched displaced item preserves confirmed state and blocks further mutation");
                    else
                        Check(w.Equipment?.Descriptor(slot)==replacement && w.Player?.Equipment[shield?4:3]==3 &&
                            w.Inventory!.Entries.Count==1 && w.Inventory.Entries[0].Descriptor==old && !w.InventoryUnsupported,
                            "one swap receipt reconciles slot, appearance and returned old item");
                    stage=2;stop.Cancel();
                }
            },stop.Token);
        }
        catch(OperationCanceledException)when(stage==2){}
        Check(writes==1 && stage==2,"bounded swap completes without replay");
        return checks;
    }
    private static async Task<int> SequentialEquipment(bool corruptPrevious=false,bool includeUnequip=false)
    {
        byte[] N(int value,int width)=>EoWire.Number(value,width);
        byte[] Item(int id)=>[..N(id,2),1,1,1,1,1,1,1,1];
        var first=ItemDescriptor.Parse(Item(2));var second=ItemDescriptor.Parse(Item(3));
        var world=new RechargedWorldState(42,equipmentType:id=>id==2?10:id==3?11:null);
        using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        void Send(byte[] packet)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(packet,world.Entered?20:6,true)));
        void Seed(byte action,byte family,byte[] data)
        {var raw=RechargedIdentifiers0459.Outgoing(action,family);Send([raw.Action,raw.Family,..data]);}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Seed(13,224,[.."Preview"u8.ToArray(),255,..actor,255]);
        Seed(241,226,[..N(0,2),..N(70,2),..Item(2),..N(1,4),..Item(3),..N(1,4)]);
        Seed(241,227,[1,..Enumerable.Range(0,23).SelectMany(_=>Item(0))]);
        Seed(5,30,[3,4,1,254,254,1,254,254,1,255]);
        byte[] Ack(int id)
        {
            var gear=Enumerable.Repeat((byte)1,23).ToArray();N(42,2).CopyTo(gear,0);gear[2]=2;
            N(2,2).CopyTo(gear,11);if(id==3)N(3,2).CopyTo(gear,13);
            return [17,53,..gear,..Item(id),..N(0,3),1,1,..N(0,2)];
        }
        var writes=0;var stage=0;var checks=0;
        long lastWrite=0;
        void Check(bool value,string message){if(!value)throw new Exception(message);checks++;}
        peer.Written=frame=>
        {
            var packet=RechargedSession.Transform(frame.AsSpan(2),9,false);
            if(packet[1]!=53 || packet[0] is not (14 or 21))return;
            if(writes>0)Check(world.NowMilliseconds-lastWrite>=500,"equipment writes are paced even with immediate receipts");
            lastWrite=world.NowMilliseconds;
            writes++;
            if(writes==1)Send(Ack(2));
            else if(writes==2)
            {
                var previous=Ack(2);if(corruptPrevious)previous[^1]=2;
                Send(previous); // Only an exact prior receipt may be ignored.
                Send(Ack(3));
            }
            else
            {
                Check(includeUnequip && ((writes==3 && packet[0]==21) || (writes==4 && packet[0]==14)),
                    "rapid removal then re-equip sends each mutation once");
                if(writes==3)
                {
                    var gear=Ack(3).AsSpan(2,23).ToArray();N(0,2).CopyTo(gear,13);
                    Send([21,53,..gear,..Item(3),1,1,..N(0,2)]);
                }
                else
                {
                    Send(Ack(2)); // Two confirmations have arrived since this original equip.
                    Send(Ack(3));
                }
            }
        };
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},w=>
            {
                if(!w.Entered)return;
                if(corruptPrevious && w.InventoryUnsupported)
                {
                    Check(stage==2 && w.Equipment?.ItemId(EquipmentSlot.Shield)==0
                        && w.Inventory!.Entries.Any(e=>e.Descriptor==second),"unknown mismatched receipt keeps second item unconfirmed");
                    stage=5;stop.Cancel();return;
                }
                Check(!w.InventoryUnsupported,"delayed first receipt must not invalidate second equip");
                if(stage==0){stage=1;Check(w.RequestEquip(first),"first equip queues");}
                else if(stage==1&&!w.EquipmentPending){stage=2;Check(w.RequestEquip(second),"second equip queues");}
                else if(stage==2&&!w.EquipmentPending)
                {
                    Check(!corruptPrevious,"unknown prior receipt must not be silently ignored");
                    Check(w.Equipment?.ItemId(EquipmentSlot.Weapon)==2&&w.Equipment.ItemId(EquipmentSlot.Shield)==3,"both slots confirmed");
                    Check(w.Inventory!.Entries.Count==0,"both items consumed exactly once");
                    if(!includeUnequip){stage=5;stop.Cancel();return;}
                    stage=3;Check(w.RequestUnequip(EquipmentSlot.Shield,second),"rapid unequip queues after equip");
                }
                else if(stage==3&&!w.EquipmentPending)
                {
                    Check(w.Inventory!.Entries.Single().Descriptor==second && w.Equipment!.ItemId(EquipmentSlot.Shield)==0,
                        "removal returns exactly one shield");
                    stage=4;Check(w.RequestEquip(second),"rapid re-equip queues after unequip");
                }
                else if(stage==4&&!w.EquipmentPending)
                {
                    Check(w.Inventory!.Entries.Count==0 && w.Equipment!.Descriptor(EquipmentSlot.Shield)==second,
                        "older duplicate does not interrupt re-equip or change the bag");
                    stage=5;stop.Cancel();
                }
            },stop.Token);
        }
        catch(OperationCanceledException)when(stage==5){}
        Check(stage==5 && writes==(includeUnequip?4:2),"equipment sequence finishes without retries");return checks;
    }
    private static int AppearancePosture()
    {
        var checks=0;
        foreach(var direction in Enumerable.Range(0,4))
        foreach(var flags in new[]{0,8,16,32,64,8|16|32|64})
        {
            var data=Enumerable.Repeat((byte)1,52).ToArray();
            EoWire.Number(flags|direction,1).CopyTo(data,10);
            var actor=WorldActor.ParseAppearance([13,224,65,255,..data,255]).Single();
            if(actor.Sitting!=((flags&24)!=0) || actor.ChairSitting!=((flags&16)!=0) || actor.Direction!=direction)
                throw new Exception("Login posture must decode floor8/chair16 independently of direction and unrelated flags.");
            checks++;
        }
        return checks;
    }
    private static async Task<int> Posture(bool silent,bool reconcile=false,bool chair=false,bool headless=false)
    {
        var checks=0;
        void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        var world=new RechargedWorldState(42);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Legacy0457);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(7));using var stream=new PeerStream();
        void Send(byte[] body,int key=6)=>stream.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
        var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);EoWire.Number(100,3).CopyTo(actor,18);
        if(headless)EoWire.Number(100,3).CopyTo(actor,21);
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        if(chair)world.CanSitOnChair=(fx,fy,x,y)=>(fx,fy,x,y)==(0,0,0,1);
        var replies=new List<string>();
        var controller=new PlaytestController(new ItemCatalog(),new NpcCatalog(),replies.Add,()=>{},manualControl:true);
        var map=new WorldMap("Chair fixture",4,4,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        var stage=0;var writes=0;var done=false;
        stream.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            if(body[1]!=(chair?211:210))return;
            writes++;Check(world.PosturePending && !world.CanChangePosture && !world.RequestSit(true),"posture pending disables duplicate taps");
            if(!silent)Send(body[3]==2?[2,(byte)(chair?211:210),43,254,1,(byte)(chair?2:1),1,255]:[37,(byte)(chair?211:210),43,254,1,(byte)(chair?2:1),255],20);
        };
        try
        {
            await world.RunAsync(stream,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},w=>
            {
                if(!w.Entered)return;
                if(headless && stage>0)controller.Tick(w,map);
                if(stage==0)
                {
                    stage=1;
                    if(headless)
                    {
                        Check(controller.Enqueue(new(1,"sit",X:0,MapId:55)),"chair command queued");controller.Tick(w,map);
                        Check(!w.PosturePending && replies[^1].Contains("rejected"),"partial chair coordinates do not fall back to floor sitting: "+string.Join(" | ",replies));
                        Check(controller.Enqueue(new(2,"sit",X:0,Y:1,MapId:55)),"complete chair command queued");controller.Tick(w,map);
                        Check(w.PosturePending,"headless chair uses shared pending posture");
                    }
                    else Check(reconcile?w.RequestSit(false,reconcile:true):chair?w.RequestChairSit(0,1):w.RequestSit(true),"posture request accepted");
                }
                else if(stage==1 && !w.PosturePending)
                {
                    if(reconcile && !silent){Check(w.Player is {Sitting:false} && w.PostureStatus is null,"explicit stand reconciles stale standing state");done=true;stop.Cancel();}
                    else if(silent){Check(w.Player is {Sitting:false} && w.PostureStatus is not null && w.CanChangePosture,"silent posture expires without predicting success");done=true;stop.Cancel();}
                    else{Check(w.Player is {Sitting:true} && w.Player.ChairSitting==chair,"correct confirmed sitting mode");
                        if(headless)Check(replies.Any(line=>line.Contains("confirmed") && line.Contains("Sitting.")),"headless chair waits for authoritative seat confirmation");
                        stage=2;Check(w.RequestSit(false),"stand accepted");}
                }
                else if(stage==2 && !w.PosturePending){Check(w.Player is {Sitting:false} && w.PostureStatus is null,"stand confirmed");done=true;stop.Cancel();}
            },stop.Token);
        }
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        Check(done && writes==(silent||reconcile?1:2),"posture flow bounded, no automatic retry");return checks;
    }
    private sealed class PeerStream:Stream
    {
        private readonly Channel<byte> input=Channel.CreateUnbounded<byte>();
        public Action<byte[]>? Written;
        public void Receive(byte[] bytes){foreach(var b in bytes)input.Writer.TryWrite(b);}
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken cancellationToken=default)
        {
            if(buffer.Length==0)return 0;
            var value=await input.Reader.ReadAsync(cancellationToken);buffer.Span[0]=value;return 1;
        }
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer,CancellationToken cancellationToken=default)
        {cancellationToken.ThrowIfCancellationRequested();Written?.Invoke(buffer.ToArray());return ValueTask.CompletedTask;}
        public override bool CanRead=>true;public override bool CanWrite=>true;public override bool CanSeek=>false;
        public override long Length=>throw new NotSupportedException();
        public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override void Flush(){}
        public override int Read(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
        public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
        public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();
        public override void SetLength(long value)=>throw new NotSupportedException();
    }
}
