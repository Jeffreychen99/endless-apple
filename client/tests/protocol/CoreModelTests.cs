using Endless.Apple.Protocol;
using Endless.Apple.World;
using System.Buffers.Binary;
internal static class CoreModelTests
{
    public static async Task<int> RunAsync()
    {
        var passed=0;

        void Check(bool value, string name) { if (!value) throw new Exception(name); passed++; }
        void Reject(Action action, string name)
        {
            try { action(); } catch (Exception e) when (e is ArgumentException or InvalidDataException) { passed++; return; }
            throw new Exception(name);
        }
        Check(EoWire.Number(0, 2).SequenceEqual(new byte[] {1, 254}), "zero golden vector");
        Check(EoWire.Number(253, 2).SequenceEqual(new byte[] {1, 2}), "base-253 golden vector");
        Check(EoWire.Number(64008, 2).SequenceEqual(new byte[] {253, 253}), "maximum short");
        foreach (var n in new[] {0, 1, 252, 253, 254, 64008, 64009, 16194276, int.MaxValue})
            Check(EoWire.Number(EoWire.Number(n, 4)) == n, $"round trip {n}");
        Reject(() => EoWire.Number(-1, 2), "negative");
        Reject(() => EoWire.Number(253, 1), "overflow");
        Reject(() => EoWire.Number(new byte[] {0, 1}), "zero byte");
        Reject(() => EoWire.Number(new byte[] {254, 1}), "interior padding");
        Reject(() => EoWire.Number(new byte[] {255}), "delimiter");
        var currencyArt=new ItemAppearance(0,2,0){InventoryGraphic=1};
        foreach(var (amount,graphic) in new[]{(1,3),(2,5),(99,5),(100,7),(9999,7),(10000,9),(99999,9),(100000,11),(int.MaxValue,11)})
            Check(currencyArt.GroundGraphic(amount)==graphic,$"current currency pile boundary {amount}");
        Check(new ItemAppearance(0,0,0){InventoryGraphic=7}.GroundGraphic(100000)==13,"ordinary gold item retains its catalog graphic regardless of amount");
        Check(currencyArt.GroundGraphic(0)==0,"no currency artwork for an empty stack");
        var profile = ServerProfile.Official;
        const int challenge = 12345;
        Check(Handshake.ChallengeHash(0) == 114000, "known challenge zero");
        Check(Handshake.ChallengeHash(12345) == 266403, "known challenge vector");
        Check(Handshake.ChallengeHash(11092110) == 11016, "maximum safe challenge");
        Reject(() => Handshake.ChallengeHash(11092111), "oversized challenge");
        var request = Handshake.Request(profile, challenge, "123456789", 2345);
        Check(EoWire.Number(request.AsSpan(0, 2)) == request.Length - 2, "request frame");
        Check(request[10] == 114, "Recharged marker 113");
        Check(EoWire.Number(request.AsSpan(4, 3)) == 10000, "0.4.57 randomized prefix");
        Check(EoWire.Number(request.AsSpan(11, 3)) == challenge, "0.4.57 actual challenge follows marker");
        Check(request[14] == 10 && System.Text.Encoding.ASCII.GetString(request[15..]) == "123456789", "0.4.57 installation length and value");
        var wrappedRequest = Handshake.Request(profile, 10, "123", 20);
        Check(EoWire.Number(wrappedRequest.AsSpan(4, 3)) == (int)(4294967286u % 16194277u), "unsigned prefix wrap matches official encoder");
        var classicRequest = Handshake.Request(profile with { Dialect = ProtocolDialect.Classic }, challenge, "123456789", 2345);
        Check(classicRequest.Length == 21 && EoWire.Number(classicRequest.AsSpan(4, 3)) == challenge && classicRequest[10] == 113, "classic layout unchanged");
        Reject(() => Handshake.Request(profile, 1_000_000, "123"), "Recharged challenge bound");
        Reject(() => Handshake.Request(profile, challenge, "123", -1), "negative initialization noise");

        byte[] Reply(ProtocolDialect dialect, int hash) => [255, 255, 2, 8, 9,
            .. EoWire.Number(6, dialect == ProtocolDialect.Recharged ? 2 : 1),
            .. EoWire.Number(7, dialect == ProtocolDialect.Recharged ? 2 : 1),
            .. EoWire.Number(42, 2), .. EoWire.Number(hash, 3),
            .. (dialect == ProtocolDialect.Recharged ? new byte[] {4} : Array.Empty<byte>())];
        foreach (var dialect in Enum.GetValues<ProtocolDialect>())
        {
            var reply = Reply(dialect, Handshake.ChallengeHash(challenge));
            Check(Handshake.Parse(reply, challenge, dialect).Status == (dialect == ProtocolDialect.Classic ? "init-accepted" : "init-received"), $"{dialect} init");
            Check(Handshake.Parse(Reply(dialect, 1), challenge, dialect).Status == (dialect == ProtocolDialect.Classic ? "challenge-mismatch" : "init-received"), "classic hash versus Recharged session field");
            Check(Handshake.Parse(reply[..^1], challenge, dialect).Status == "layout-mismatch", "truncation");
        }
        var session = new RechargedSession(Reply(ProtocolDialect.Recharged, 1), challenge, RechargedWireVersion.Legacy0457);
        var currentSession = new RechargedSession(Reply(ProtocolDialect.Recharged,1),challenge,RechargedWireVersion.Current0458);
        var currentKey=7+challenge%11;
        // Hot commands should allocate only the returned frame, independent of sequence rollover.
        for(var i=0;i<100;i++){currentSession.Walk(i%4,4,5);currentSession.Attack(i%4);}
        var hotStart=GC.GetAllocatedBytesForCurrentThread();
        for(var i=0;i<1000;i++){currentSession.Walk(i%4,4,5);currentSession.Attack(i%4);}
        Check(GC.GetAllocatedBytesForCurrentThread()-hotStart<=65000,"walking and attacks allocate only output frames");
        currentSession=new RechargedSession(Reply(ProtocolDialect.Recharged,1),challenge,RechargedWireVersion.Current0458);

        Check(RechargedSession.Transform(currentSession.Synchronize().AsSpan(2),currentKey,false).SequenceEqual(new byte[]{64,3,8,(byte)'k'}),"0.4.58 synchronization wire ID");
        var currentWalk=RechargedSession.Transform(currentSession.Walk(3,4,5).AsSpan(2),currentKey,false);
        Check(currentWalk[0]==18 && currentWalk[1]==31,"0.4.58 walk identifiers");
        var normalized=currentSession.Decode(RechargedSession.Transform([30,45,1,2,3],6,true));
        Check(normalized.SequenceEqual(new byte[]{35,220,1,2,3}),"0.4.58 incoming NPC combat normalization preserves payload");
        var unknown=currentSession.Decode(RechargedSession.Transform([4,45,1,2,3],6,true));
        Check(unknown[0]==255 && unknown[1]==255,"new unmapped action cannot reach an old handler");
        Check(session.Accept().SequenceEqual(new byte[] {10,254,17,16,24,28,16,26,18,64,20}), "0.4.57 Connection/Accept golden bytes");
        Check(RechargedSession.IsSynchronizationRequest([244,3,1]), "recognize current pre-login synchronization");
        Check(!RechargedSession.IsSynchronizationRequest([244,3]) && !RechargedSession.IsSynchronizationRequest([244,1,1]), "reject unrelated or truncated synchronization");
        Check(session.Synchronize().SequenceEqual(new byte[] {5,254,2,18,25,124}), "synchronization reply and sequence progression golden bytes");
        byte[] ping = [21,1, .. EoWire.Number(5,1), .. EoWire.Number(112,4), .. EoWire.Number(3,1)];
        Check(session.AnswerKeepalive(ping).SequenceEqual(new byte[] {5,254,255,16,35,124}), "keepalive updates sequence without resetting counter");
        Reject(() => session.AnswerKeepalive([21,1,1,1,254,254,254,1]), "zero keepalive divisor");
        Reject(() => session.AnswerKeepalive([21,1]), "truncated keepalive");
        var selecting = new RechargedSession(Reply(ProtocolDialect.Recharged, 1), challenge, RechargedWireVersion.Legacy0457);
        var oldKey = 7 + challenge % 11;
        var selection = selecting.SelectCharacter(123456, 199);
        var selectionBody = RechargedSession.Transform(selection.AsSpan(2), oldKey, false);
        Check(selectionBody.SequenceEqual((byte[])[35, 30, 8, .. EoWire.Number(123456, 4), 200]), "selection uses original key and current opcode");
        var nextBody = RechargedSession.Transform(selecting.Synchronize().AsSpan(2), oldKey + 199, false);
        Check(nextBody.SequenceEqual(new byte[] {244, 3, 9, 107}), "selection key transition preserves packet sequence");
        Reject(() => selecting.SelectCharacter(0, 2), "reject missing character ID");
        Reject(() => selecting.SelectCharacter(1, 200), "reject invalid selection modifier");
        var entering = new RechargedSession(Reply(ProtocolDialect.Recharged,1),challenge, RechargedWireVersion.Legacy0457);
        var enterRequest = entering.EnterWorld(new RechargedWelcome(123,155,1,2,557) {SessionId=42});
        Check(RechargedSession.Transform(enterRequest.AsSpan(2),oldKey,false).SequenceEqual((byte[])[12,30,8,..EoWire.Number(42,3),..EoWire.Number(123,4)]), "world entry golden layout");
        entering.CompleteWorldEntry([5,30,3,4,1,254,254,1,254,254,1,255]);
        Check(entering.Decode(RechargedSession.Transform([20,1,4],6+5+oldKey%13,true)).SequenceEqual(new byte[]{20,1,4}), "world entry incoming key transition");
        byte[] appearanceData = [..EoWire.Number(42,2),5,6,..Enumerable.Repeat((byte)1,48)];
        byte[] appearance = [13,224,..System.Text.Encoding.ASCII.GetBytes("Example"),255,..appearanceData,255];
        var worldState = new RechargedWorldState(42);
        Check(worldState.Apply(appearance) && worldState.Player is {X:4,Y:5,Name:"Example"}, "world appearance identifies own player and coordinates");
        var manaData=(byte[])appearanceData.Clone();
        EoWire.Number(25,3).CopyTo(manaData,24);EoWire.Number(100,3).CopyTo(manaData,27);
        var manaActor=WorldActor.ParseAppearance([13,224,..System.Text.Encoding.ASCII.GetBytes("Example"),255,..manaData,255]).Single();
        Check(manaActor.Tp==25 && manaActor.MaxTp==100,"appearance decodes current and maximum TP independently");
        Reject(() => WorldActor.ParseAppearance(appearance[..^2]), "truncated appearance rejected");
        Reject(() => WorldActor.ParseAppearance([13,224,255]), "empty actor name rejected");
        Check(worldState.Apply([2,206,6,6,4,255,255]) && worldState.Player is {X:5,Y:5,Direction:3}, "own-player movement reply uses authoritative coordinates");
        Reject(() => worldState.Apply([2,206,1,1]), "truncated own movement rejected");
        Reject(() => worldState.Apply([2,206,1,1,5]), "invalid own movement visibility mask rejected");
        Check(!worldState.Apply([20,1,4]) && worldState.Actors.Count==1, "unknown world packets preserve actors");
        Check(worldState.Apply([21,102,..EoWire.Number(42,2),2,1]) && worldState.Player is {Direction:1,AttackStartedMilliseconds:not null}, "server basic attack broadcast updates facing and animation");
        var beforeAttack=worldState.Player;
        Reject(()=>worldState.Apply([21,102,..EoWire.Number(42,2),3,1,2]),"truncated attack batch rejected");
        Check(worldState.Player==beforeAttack,"malformed attack batch leaves actor unchanged");
        Check(!worldState.Apply([21,102,..EoWire.Number(42,2),3,2]),"unmapped skill attack does not use melee pose");
        for(var direction=0;direction<4;direction++)
        {
            var previous=worldState.Player!;
            Check(worldState.Apply([21,204,..EoWire.Number(42,2),..EoWire.Number(direction,1)]),"turn update handled");
            Check(worldState.Player is {} turned && turned.Direction==direction && turned.X==previous.X && turned.Y==previous.Y && turned.AttackStartedMilliseconds==null,"turn preserves tile and clears old swing");
        }
        var beforeFace=worldState.Player;
        Reject(()=>worldState.Apply([21,204,1]),"truncated turn rejected");
        Reject(()=>worldState.Apply([21,204,..EoWire.Number(42,2),5]),"invalid turn rejected");
        Check(worldState.Player==beforeFace,"malformed turn preserves actor");
        Check(!worldState.Apply([21,204,..EoWire.Number(43,2),1]) && worldState.Actors.Count==1,"turn never fabricates unknown actors");
        var walker = new RechargedSession(Reply(ProtocolDialect.Recharged,1),challenge, RechargedWireVersion.Legacy0457);
        Check(RechargedSession.Transform(walker.Walk(2,4,5).AsSpan(2),oldKey,false).SequenceEqual(new byte[]{21,206,8,3,5,6}), "ordinary walking opcode and destination golden bytes");
        Check(RechargedSession.Transform(walker.Attack(3).AsSpan(2),oldKey,false).SequenceEqual(new byte[]{35,102,9,4}), "basic attack opcode, sequence and facing golden bytes");
        for(int direction=0;direction<4;direction++)
        {
            var facingSession=new RechargedSession(Reply(ProtocolDialect.Recharged,1),challenge, RechargedWireVersion.Legacy0457);
            Check(RechargedSession.Transform(facingSession.Face(direction).AsSpan(2),oldKey,false)
                .SequenceEqual(new byte[]{21,204,8,(byte)(direction+1)}),"independent turn packet for each isometric direction");
        }
        Reject(()=>walker.Face(-1),"reject negative facing direction");
        Reject(()=>walker.Face(4),"reject invalid facing direction");
        Reject(() => walker.Attack(4), "reject invalid attack direction");
        Check(!worldState.RequestAttack(), "attack unavailable before world entry");
        Reject(() => walker.Walk(4,1,1), "reject invalid walking direction");
        Reject(() => walker.Walk(0,-1,1), "reject negative walking coordinate");
        Check(worldState.Apply([35,206,..EoWire.Number(42,2),3,5,5]) && worldState.Player is {X:4,Y:4,Direction:2}, "server walking response changes position");
        Check(worldState.Apply(appearance) && worldState.Player is {X:4,Y:5}, "server appearance corrects position");
        Check(worldState.Apply([21,206,..EoWire.Number(42,2),3,5,6]) && worldState.Player is {X:4,Y:5}, "ordinary actor walking updates coordinates");
        Check(worldState.Apply([21,206,..EoWire.Number(42,2),3,7,200,8]) && worldState.Player is {X:6,Y:7}, "walking skips conditional padding for X divisible by three");
        Check(worldState.Apply([21,206,..EoWire.Number(42,2),3,5,6,255]) && worldState.Player is {X:4,Y:5}, "walking permits trailing extension data");
        Reject(() => worldState.Apply([21,206,..EoWire.Number(42,2),3,7,8]), "walking requires conditional padding");
        Reject(() => worldState.Apply([35,206,1,254]), "truncated walking response rejected");
        Check(WorldPathfinder.NextDirection(5,5,1,1,3,1,(x,y)=>true)==3,"path heads toward open target");
        Check(WorldPathfinder.NextDirection(5,5,1,1,3,1,(x,y)=>x!=2 || y!=1)==0,"path detours around an occupied tile");
        Check(WorldPathfinder.NextDirection(5,5,1,1,3,1,(x,y)=>x!=2)==null,"path rejects unreachable target");
        Check(WorldPathfinder.NextDirection(5,5,1,1,1,1,(x,y)=>true)==null,"path stops at target");
        Check(WorldPathfinder.NextDirection(5,5,1,1,5,1,(x,y)=>true)==null,"path rejects outside map");
        var tapCamera=new WorldCamera(13.25,27.75,320,640);
        var tapPoint=tapCamera.Project(14,29);
        Check(tapCamera.TileAt(tapPoint.X,tapPoint.Y)==(14,29),"map tap uses moving camera inverse projection");
        Check(worldState.IsOccupied(4,5)==false,"own player is not a collision obstacle");
        var collisionWorld=new RechargedWorldState(99);collisionWorld.Apply(appearance);
        Check(collisionWorld.IsOccupied(4,5),"other player occupies destination");
        collisionWorld.Apply([13,220,..EoWire.Number(5,2),..EoWire.Number(2,2),11,12,3,255]);
        Check(collisionWorld.IsOccupied(10,11),"NPC occupies destination");
        var sample = Enumerable.Range(0, 256).Select(x => (byte)x).ToArray();
        Check(RechargedSession.Transform(RechargedSession.Transform(sample, 64018, true), 64018, false).SequenceEqual(sample), "packet transform all byte values and wrapping");
        Reject(() => new RechargedSession([255,255,3,2], challenge, RechargedWireVersion.Legacy0457), "reject acknowledgement before successful init");
        Check(Handshake.Parse([255,255,1,1,5,58], challenge, ProtocolDialect.Recharged).RequiredVersion == "0.4.57", "version reply");
        Reject(() => Handshake.Parse([255,255,1], challenge, ProtocolDialect.Recharged), "truncated version");
        var updateUrl = System.Text.Encoding.ASCII.GetBytes("http://www.endless-online.com/client/download.html");
        byte[] extendedVersion = [255,255,1,1,5,59,1,..EoWire.Number(updateUrl.Length,2),..updateUrl];
        Check(Handshake.Parse(extendedVersion,challenge,ProtocolDialect.Recharged).RequiredVersion=="0.4.58","current version reply with download suffix");
        Reject(()=>Handshake.Parse(extendedVersion[..^1],challenge,ProtocolDialect.Recharged),"truncated update URL rejected");
        Check(ServerProfile.Official.Version=="0.4.61","current supported official version");
        Reject(() => Handshake.Parse([1,2,3], challenge, ProtocolDialect.Recharged), "wrong packet");
        var rejection = Handshake.Parse([255,255,3,2, .. System.Text.Encoding.ASCII.GetBytes("Client update required."), 0, 27], challenge, ProtocolDialect.Recharged);
        Check(rejection.Status == "rejected", "rejection stays a failure");
        Check(rejection.ServerMessage == "Client update required.", "readable rejection without control bytes");
        Check(Handshake.Parse([255,255,3,2], challenge, ProtocolDialect.Recharged).ServerMessage == null, "binary rejection is not a message");
        var body1 = new byte[] {255,255,3,2};
        var body2 = new byte[] {255,255,1,1,5,58};
        using var stream = new FragmentedStream([.. EoWire.Frame(body1), .. EoWire.Frame(body2)]);
        Check((await EoWire.ReadFrameAsync(stream, default)).SequenceEqual(body1), "fragmented frame");
        Check((await EoWire.ReadFrameAsync(stream, default)).SequenceEqual(body2), "coalesced next frame");
        try { await EoWire.ReadFrameAsync(new MemoryStream([5,254,255]), default); throw new Exception("missing EOF"); }
        catch (EndOfStreamException) { passed++; }
        using var cts = new CancellationTokenSource(); cts.Cancel();
        try { await EoWire.ReadFrameAsync(new MemoryStream(EoWire.Frame(body1)), cts.Token); throw new Exception("missing cancellation"); }
        catch (OperationCanceledException) { passed++; }
        Reject(() => EoWire.Number(new byte[] {253,253,253,253}), "oversized server integer becomes protocol error");
        Check(System.Text.Encoding.ASCII.GetString(RechargedCredentials.Encode("ABC", 0)) == "CRCGAFH", "credential base24 vector including every third byte");
        Reject(() => RechargedCredentials.Encode("é", 123), "reject unsupported credential encoding");
        Reject(() => RechargedCredentials.Encode(new string('a', 17), 123), "credential bound");

        Check(WorldMap.Expand(new byte[] {7,8,255,2,5}).SequenceEqual(new byte[] {7,8,7,8,7,8,7}), "overlapping map back-reference");
        Reject(() => WorldMap.Expand(new byte[] {255,1,2}), "back-reference before map start");
        Reject(() => WorldMap.Expand(new byte[] {1,255,1}), "truncated map back-reference");
        Check(WorldMap.ExpandDictionary([0,65,0,66,1,0,1,2]).SequenceEqual("ABABABA"u8.ToArray()), "dictionary map handles self-referential code");
        Reject(() => WorldMap.ExpandDictionary([0,65,1]), "truncated map dictionary code");
        Reject(() => WorldMap.ExpandDictionary([1,0]), "invalid first map dictionary code");
        Reject(() => WorldMap.ExpandDictionary([0,65,1,1]), "unknown map dictionary code");
        Reject(() => WorldMap.Load(new byte[135]), "bad map header");
        var emptyMap = Enumerable.Repeat((byte)1,164).ToArray();
        "EMF"u8.CopyTo(emptyMap); emptyMap[8]=5;
        emptyMap[14]=255;
        var parsedMap = WorldMap.Load(emptyMap);
        Check(parsedMap.Width == 1 && parsedMap.Height == 1 && parsedMap.Layers.All(l => l.Count == 0), "empty current map fixture");
        var map58=emptyMap[..146].Concat(new byte[]{2}).Concat(Enumerable.Repeat((byte)1,12)).Concat(emptyMap[146..]).ToArray();
        map58[9]=59;
        Check(WorldMap.Load(map58).Layers.All(l=>l.Count==0),"0.4.58 map metadata preserves graphics alignment");
        Reject(()=>WorldMap.Load(map58[..155]),"truncated 0.4.58 map metadata rejected");
        var invalidResource=Enumerable.Repeat((byte)1,17).ToArray();invalidResource[0]=2;
        var validResource=Enumerable.Repeat((byte)1,17).ToArray();validResource[2]=6;validResource[16]=3;
        var resourceMap=emptyMap[..141].Concat(new byte[]{3}).Concat(invalidResource).Concat(validResource).Concat(emptyMap[142..]).ToArray();
        byte[] erf=[.. "ERF"u8,1,1,1,1,2,254,1,5,61,1,5,16,3,4,2,244,2];
        var definitions=new ResourceCatalog(erf);
        Reject(()=>new ResourceCatalog(erf[..^1]),"reject truncated ERF table");
        byte[] references=[..emptyMap[..141],4,2,1,1,2,254,1,1,1,3,254,1,1,1,2,254,..emptyMap[142..]];
        var referenced=WorldMap.Load(references,true,definitions);
        Check(referenced.Resources is [{Id:2,PublicationId:1,Type:5,ItemId:496,Capacity:3}],"ERF skips unknown and off-map entries without renumbering wood");
        var resourceParsed=WorldMap.Load(resourceMap);
        Check(resourceParsed.Resources.SequenceEqual(new[]{new MapResource(1,0,0,5){Capacity=2}}),"off-map resources are skipped without renumbering valid server identities");
        Check(resourceParsed.Layers.All(l=>l.Count==0) && resourceParsed.CanWalk(0,0),"skipped resource preserves graphics alignment and map collision");
        Reject(()=>WorldMap.Load(resourceMap[..155]),"truncated off-map resource remains invalid");
        Reject(() => WorldMap.Load(emptyMap[..^1]), "truncated graphic layers");
        var entranceTileMap=emptyMap[..134].Concat(new byte[]{2,1,2,1,15}).Concat(emptyMap[135..]).ToArray();
        Check(WorldMap.Load(entranceTileMap).CanWalk(0,0),"current type-14 tile in front of building doors is walkable by players");
        entranceTileMap[138]=16;
        Check(WorldMap.Load(entranceTileMap).CanWalk(0,0),"current type-15 cave approach is walkable by players");
        foreach(var effectType in new[]{89,90,91,92,93})
        {
            entranceTileMap[138]=(byte)(effectType+1);
            Check(WorldMap.Load(entranceTileMap).CanWalk(0,0),$"floor effect {effectType} does not block an entrance");
        }
        entranceTileMap[138]=2;
        Check(!WorldMap.Load(entranceTileMap).CanWalk(0,0),"ordinary wall remains blocked when allowing entrance tiles");
        // Independently enumerated official 0.4.58 movement decisions, not the implementation predicate.
        var blockedTileTypes=new HashSet<int>{1,4,7,8,9,10,40,41,42,43,44,45,46,47,56,57,60,61,62,64,67,69,70,71,72,73,74,75,76,77,80,82,88};
        var noDoors=new WorldDoors();
        for(var type=0;type<=252;type++)
        {
            entranceTileMap[138]=(byte)(type+1);
            var typedMap=WorldMap.Load(entranceTileMap);
            Check(typedMap.CanWalk(0,0)==!blockedTileTypes.Contains(type),$"all-type map decoding: {type}");
            Check(typedMap.TileTypes[(0,0)]==type,$"retain special tile identity {type}");
            for(var direction=0;direction<4;direction++)
            {
                var blockedEntry=blockedTileTypes.Contains(type) || new[]{2,5}.Contains(type)&&direction==2 || new[]{3,6}.Contains(type)&&direction==1;
                var blockedExit=new[]{2,5}.Contains(type)&&direction==0 || new[]{3,6}.Contains(type)&&direction==3;
                Check(WorldTileRules.CanCross(0,type,direction)==!blockedEntry,$"type {type} entry edge {direction}");
                Check(WorldTileRules.CanCross(type,0,direction)==!blockedExit,$"type {type} exit edge {direction}");
            }
        }
        Check(!WorldTileRules.CanOccupy(-1) && !WorldTileRules.CanOccupy(253),"invalid tile IDs are not ordinary ground");
        var edgeMap=new WorldMap("Edges",5,5,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray())
            {TileTypes=new Dictionary<(int,int),int>{[(2,2)]=2}};
        Check(!edgeMap.CanStep(2,3,2,2,noDoors) && edgeMap.CanStep(1,2,2,2,noDoors),"directional edge differs from whole-tile occupancy");
        Check(!edgeMap.CanStep(2,2,2,3,noDoors) && edgeMap.CanStep(2,2,3,2,noDoors),"leaving directional wall checks source edge");
        Check(WorldPathfinder.NextDirection(5,5,2,3,2,2,(a,b,x,y)=>edgeMap.CanStep(a,b,x,y,noDoors))==1,"pathfinder routes around blocked edge into accessible square");
        Check(!edgeMap.CanStep(0,0,2,0,noDoors) && !edgeMap.CanStep(-1,0,0,0,noDoors),"edge checks reject jumps and out-of-map origins");
        var overlaidPortal=edgeMap with {RestrictedTiles=new HashSet<(int,int)>{(2,2)},Portals=[new(2,2,3)]};
        Check(!overlaidPortal.CanStep(2,3,2,2,noDoors),"closed portal overlays terrain without opening itself");
        Check(overlaidPortal.CanStep(2,3,2,2,noDoors,planDoorOpening:true),"route may plan opening an ordinary door");
        noDoors.Apply([21,213,3,3,2]);
        Check(overlaidPortal.CanStep(2,3,2,2,noDoors) && overlaidPortal.CanStep(2,2,2,3,noDoors),"server-open portal clears underlying directional collision both ways");
        var outsideMap = emptyMap.Concat(new byte[] {1,1,1,1,1}).ToArray();
        outsideMap[150]=2; outsideMap[151]=2; outsideMap[152]=1;
        Reject(() => WorldMap.Load(outsideMap), "out-of-bounds map row");
        var raisedMap = emptyMap[..153].Concat(new byte[] {2,1,2,1,2,254,9}).Concat(emptyMap[154..]).ToArray();
        Check(WorldMap.Load(raisedMap).Layers[3].Single() is {Graphic:1,Height:8}, "raised tile consumes extra elevation byte");
        // Plain portals remain walkable; gated doors and independent special-tile restrictions do not.
        var portalMap = emptyMap[..137].Concat(new byte[]{2,1,2,1,1}).Concat(Enumerable.Repeat((byte)1,16)).Concat(emptyMap[138..]).ToArray();
        Check(WorldMap.Load(portalMap).Portals.Single() == new MapPortal(0,0,0) && WorldMap.Load(portalMap).CanWalk(0,0), "plain portal preserved and enterable");
        byte[] currentDoor=[..portalMap[..134],1,..portalMap[134..^1],1,1];
        currentDoor[9]=62;
        for(int raw=3;raw<=10;raw++)
        {
            currentDoor[142]=(byte)(raw+1);
            var decoded=WorldMap.Load(currentDoor);
            var door=decoded.Portals.Single();
            Check(door.SharedKeyDoor==(raw==4) && door.Type==(raw>3?raw-1:3) &&
                WorldPortalRules.CanInteract(door)==(raw==8) && decoded.CanWalk(0,0)==(raw==10),
                $"0.4.61 key, quest, wave and interaction door {raw}");
        }
        for(var portalType=0;portalType<=252;portalType++)
        {
            portalMap[141]=(byte)(portalType+1);
            var portalFixture=WorldMap.Load(portalMap);var portalDoors=new WorldDoors();
            Check(portalFixture.CanWalk(0,0)==(portalType<3 || portalType>8),$"portal type {portalType} initial state");
            portalDoors.Apply([21,213,1,1,1]);
            Check(!portalFixture.CanWalk(0,0,portalDoors),$"portal type {portalType} explicit closure");
            portalDoors.Apply([21,213,1,1,2]);
            Check(portalFixture.CanWalk(0,0,portalDoors),$"portal type {portalType} confirmed opening");
            Check(portalFixture.CanLeave(0,0),$"portal type {portalType} permits leaving an arrival tile");
        }
        portalMap[141] = 4;
        Check(!WorldMap.Load(portalMap).CanWalk(0,0), "gated door remains restricted");
        // Synthetic north-cave layout: a type-15 approach spans the corridor before a plain portal.
        var caveHeader=emptyMap[..134].ToArray();caveHeader[11]=5;caveHeader[12]=5;
        var caveFixture=caveHeader.Concat(new byte[]{2,3,6,1,2,2,16,3,16,4,16,5,2,1,1})
            .Concat(new byte[]{2,1,2,3,1}).Concat(Enumerable.Repeat((byte)1,16)).Concat(emptyMap[138..]).ToArray();
        var caveMap=WorldMap.Load(caveFixture);
        Check(WorldPathfinder.NextDirection(5,5,2,4,2,0,caveMap.CanWalk)==2,"tap route crosses special cave approach toward portal");
        Check(caveMap.CanWalk(2,2) && !caveMap.CanWalk(0,2) && !caveMap.CanWalk(4,2),"cave approach permits D-pad steps while adjacent walls remain blocked");
        caveFixture[153]=4;
        Check(!WorldMap.Load(caveFixture).CanWalk(2,0),"allowing cave approach does not unlock a gated portal");
        Check(WorldMapCache.Validate(emptyMap,0,0,emptyMap.Length).Width == 1, "verified cached map loads");
        Reject(()=>WorldMapCache.Validate(emptyMap,1,0,emptyMap.Length), "map revision mismatch rejected");
        Reject(()=>WorldMapCache.Validate(emptyMap,0,0,emptyMap.Length+1), "map size mismatch rejected");
        byte[] transitionPacket = [3,216,3,..EoWire.Number(24,2),..EoWire.Number(1,2),..EoWire.Number(2,2),..EoWire.Number(164,3),..EoWire.Number(123,2)];
        var transition = RechargedMapTransition.Parse(transitionPacket);
        Check(transition is {Kind:2,MapId:24,RevisionLow:1,RevisionHigh:2,FileSize:164,SessionId:123}, "transition cache metadata decoded");
        Check(!System.Text.Json.JsonSerializer.Serialize(transition).Contains("SessionId"), "transition session omitted from diagnostics");
        Reject(()=>RechargedMapTransition.Parse(transitionPacket[..^1]), "truncated transition rejected");
        Reject(()=>RechargedMapTransition.Parse([3,216,2]), "unverified transition type rejected");
        var transitioning = new RechargedWorldState(42);
        transitioning.Apply(appearance);
        Check(transitioning.Apply(transitionPacket) && transitioning.TransitionPending && transitioning.Player == null && transitioning.SceneRevision == 1, "transition clears old scene and disables commands");
        Check(transitioning.DisplayPlayer?.Hp == WorldActor.ParseAppearance(appearance).Single().Hp, "loading preserves confirmed health without retaining origin actor");
        Check(!transitioning.RequestMove(0) && !transitioning.RequestAttack(), "transition never queues gameplay input");
        Reject(()=>transitioning.Apply(transitionPacket), "overlapping transition rejected");
        Reject(()=>transitioning.Apply([22,216,3,..EoWire.Number(25,2),..Enumerable.Repeat((byte)1,14)]), "wrong destination completion rejected");
        Check(transitioning.CurrentMapId == 0 && transitioning.PendingTransition != null, "invalid completion preserves pending destination");
        Check(transitioning.Apply([22,216,3,..EoWire.Number(24,2),..Enumerable.Repeat((byte)1,14)]) && transitioning.CurrentMapId == 24 && transitioning.TransitionPending, "map confirmation waits for authoritative player appearance");
        Check(transitioning.TakeAppearanceRequest(entering) is not null && transitioning.TakeAppearanceRequest(entering) is null, "missing destination player triggers one explicit appearance request");
        Check(transitioning.Apply(appearance) && !transitioning.TransitionPending, "new player snapshot finishes transition");
        Check(transitioning.Apply([3,216,1]) && transitioning.TransitionPending, "same-map transition starts a fresh scene");
        Check(transitioning.Apply([22,216,1]) && transitioning.CurrentMapId == 24 && transitioning.Player == null, "same-map completion retains map and awaits fresh position");
        Check(transitioning.Apply(appearance) && !transitioning.TransitionPending, "same-map appearance unlocks movement");
        transitioning.Apply(transitionPacket);
        transitioning.Apply(appearance);
        Check(transitioning.TransitionPending, "destination appearance alone cannot complete a transition");
        transitioning.Apply([22,216,3,..EoWire.Number(24,2),..Enumerable.Repeat((byte)1,14)]);
        Check(!transitioning.TransitionPending && transitioning.Player != null, "destination appearance before completion survives confirmation");
        var dib = new byte[56];
        BinaryPrimitives.WriteInt32LittleEndian(dib,40);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(4),2);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(8),1);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(12),1);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(14),16);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(16),3);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(40),0x7c00);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(44),0x03e0);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(48),0x001f);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(52),0x7c00);
        var raster = Raster.FromDib(dib);
        Check(raster.Rgba.SequenceEqual(new byte[] {255,0,0,255,0,0,0,0}), "RGB555 red and transparent black");
        Reject(() => Raster.FromDib(dib.AsSpan(0,55)), "truncated bitmap pixels");
        Check(Endless.Apple.Playtest.PlaytestRoute.NextDirection(5,3,0,1,4,1,(_,_,_,_)=>true,(x,y)=>x==1&&y==1?100:0) is 0 or 2,"playtest detours around exposure while advancing");
        Check(Endless.Apple.Playtest.PlaytestRoute.NextDirection(5,1,0,0,4,0,(_,_,_,_)=>true,(x,y)=>x==2?100:0)==3,"playtest uses the only valid route rather than freezing at exposure");
        Check(WorldLevelProgress.Threshold(0)==0 && WorldLevelProgress.Threshold(1)==133,"EXP initial thresholds");
        Check(WorldLevelProgress.Threshold(10)==133100,"EXP cubic threshold");
        var levelEdge=WorldLevelProgress.Threshold(18);
        Check(WorldLevelProgress.FromTotal(levelEdge-1) is {Level:17,Remaining:1},"TNL before level boundary");
        Check(WorldLevelProgress.FromTotal(levelEdge) is {Level:18,Fraction:0},"TNL advances at boundary");
        Check(WorldLevelProgress.Threshold(81)>WorldLevelProgress.Threshold(80),"high-level EXP ramp");
        for(var level=1;level<=900;level++)
        {
            var threshold=WorldLevelProgress.Threshold(level);
            Check(WorldLevelProgress.FromTotal(threshold-1) is {Remaining:1} before && before.Level==level-1,"EXP just below each boundary");
            Check(WorldLevelProgress.FromTotal(threshold) is {Fraction:0} exact && exact.Level==level,"EXP at each boundary");
        }
        Check(WorldLevelProgress.FromTotal(long.MaxValue) is {Level:900,Remaining:0,Fraction:1},"EXP caps level above the final threshold");
        var initialExperience=WorldExperience.ParseInitial([2,232,2,254,254,254,254]);
        Check(initialExperience is {Total:1,Award:0,Reason:0},"initial EXP does not announce an award");
        Reject(()=>WorldExperience.ParseInitial([2,232,2,254,1,254,254]),"invalid EXP padding");
        var seatedSnapshot=(byte[])appearanceData.Clone();seatedSnapshot[10]=11;
        Check(WorldActor.ParseAppearance([13,224,65,255,..seatedSnapshot,255])[0] is {Sitting:true,Direction:2},"appearance preserves seated state independently of facing");
        var resting=new RechargedWorldState(42);resting.Apply(appearance);
        resting.Apply([2,210,..EoWire.Number(42,2),5,6,1,255]);
        Check(resting.Player is {Sitting:true,X:4,Y:5},"confirmed sit updates posture and position");
        resting.Apply([21,232,..EoWire.Number(90,3),..EoWire.Number(80,3),..EoWire.Number(100,2)]);
        Check(resting.Player is {Hp:90,Tp:80,Stamina:100},"recovery uses absolute server health and TP");
        Reject(()=>resting.Apply([21,232,1]),"truncated recovery rejected atomically");
        Check(resting.Player?.Hp==90,"bad recovery preserves health");
        resting.Apply([37,210,..EoWire.Number(42,2),5,6,255]);
        Check(resting.Player is {Sitting:false},"confirmed stand clears seated state");
        var dressed = new WorldActor(1,"Fixture",1,1,0,1,0,2,3,1,1,[2,2,0,0,0,0,0,0,0]);
        var clothes = CharacterAppearance.Standing(dressed);
        Check(clothes.Select(l=>l.Archive).SequenceEqual(new[]{12,11,14,16,12}), "current standing clothing layer order");
        Check(clothes[0].Graphic == 61 && clothes[4].Graphic == 62 && clothes[2].Graphic == 41 && clothes[3].Graphic == 51, "current hair stride and equipment resources");
        var backClothes = CharacterAppearance.Standing(dressed with { Direction=2,Gender=0 });
        Check(backClothes[0].Archive==13 && backClothes[0].Graphic==63 && backClothes[2].Graphic==42 && backClothes.All(l=>l.Flip), "back-facing female archive and mirrored layers");
        Check(CharacterAppearance.Standing(dressed with { HairStyle=0,Equipment=[] }).Count==1, "unequipped character preserves body only");
        Check(CharacterAppearance.Standing(dressed with { Skin=16 }).Count==0, "unsupported body avoids invalid source reads");
        var itemHeader = new byte[13];
        "EIF"u8.CopyTo(itemHeader); itemHeader[10]=5; itemHeader[11]=58;
        var itemData = Enumerable.Repeat((byte)1,78).ToArray();
        itemData[3]=11; EoWire.Number(17,3).CopyTo(itemData,47);
        var catalog = new ItemCatalog();
        catalog.Append([..itemHeader,2,(byte)'r',1,1,254,1,2,(byte)'A',..itemData]);
        Check(catalog.Count==2 && catalog.Find(1)?.Graphic==0 && catalog.Find(2)?.Graphic==17, "reserved item records preserve sequential item IDs");
        Check(catalog.Find(0)==null && catalog.Find(3)==null, "unknown equipment IDs have no artwork");
        var statsRecord=(byte[])itemData.Clone();
        foreach(var (offset,value) in new[]{(18,5),(22,8),(24,0),(26,1),(28,12),(32,4)})EoWire.Number(value,2).CopyTo(statsRecord,offset);
        for(var index=0;index<6;index++)EoWire.Number(index+3,1).CopyTo(statsRecord,35+index);
        EoWire.Number(23,1).CopyTo(statsRecord,13);
        statsRecord[4]=4; // subtype 3 uses the local beam visual.
        EoWire.Number(2,1).CopyTo(statsRecord,68);
        EoWire.Number(7,1).CopyTo(statsRecord,69);
        var statsCatalog=new ItemCatalog();statsCatalog.Append([..itemHeader,2,(byte)'S',..statsRecord]);
        Check(statsCatalog.Find(1)?.BaseStatsText=="Damage 0–1 · HP +5 · Stamina +8 · Accuracy +12 · Armor +4 · Power +3 · Defense +4 · Accuracy +5 · Dexterity +6 · Vitality +7 · Aura +8","current item base statistics preserve zero damage minimum and named bonuses");
        Check(statsCatalog.Find(1) is {Element:3,Weight:2,ProjectileRange:7},"item weight and beam range use independent publication bytes");
        var beamCaster=new WorldActor(1,"Fixture",5,5,3,0,0,1,0,100,100,[0,0,0,1]){BeamStyle=2};
        Check(RangedTracePresentation.Attack(beamCaster,statsCatalog,1000) is {Range:7,Style:2},"local beam uses published range and actor style, independent of item weight");
        Check(catalog.Find(1)?.BaseStatsText=="" && catalog.Find(2)?.BaseStatsText=="","reserved and ordinary items do not fabricate statistics");
        Reject(() => catalog.Append([..itemHeader,2,(byte)'A',..itemData[..77]]), "truncated item table rejected");
        Check(catalog.Count==2, "failed item append preserves catalog");
        var npcHeader = (byte[])itemHeader.Clone(); "ENF"u8.CopyTo(npcHeader);
        var npcRecord = Enumerable.Repeat((byte)1,85).ToArray();
        EoWire.Number(7,2).CopyTo(npcRecord,1);
        var npcCatalog = new NpcCatalog();
        npcCatalog.Append([..npcHeader,2,(byte)'r',1,1,254,2,(byte)'A',..npcRecord]);
        Check(npcCatalog.Count==2 && npcCatalog.Graphic(1)==0 && npcCatalog.Graphic(2)==7, "current NPC table records and reserved IDs");
        var updatedNpcs=new NpcCatalog();
        var updatedNpcRecord=Enumerable.Repeat((byte)1,89).ToArray();
        EoWire.Number(7,2).CopyTo(updatedNpcRecord,1);updatedNpcRecord[13]=16;
        updatedNpcs.Append([..npcHeader,2,(byte)'A',..updatedNpcRecord]);
        Check(updatedNpcs.Count==1 && updatedNpcs.Graphic(1)==7 && updatedNpcs.CanTalk(1),"0.4.58 NPC record size and type offset");
        var currentNpcs=new NpcCatalog();
        EoWire.Number(420,4).CopyTo(updatedNpcRecord,52);
        currentNpcs.Append([..npcHeader,2,(byte)'B',..updatedNpcRecord[..34],3,..updatedNpcRecord[34..]]);
        Check(currentNpcs.CanTalk(1) && currentNpcs.ReferenceStats(1)?.Hp==420,"0.4.61 NPC fields across inserted byte");
        Reject(()=>updatedNpcs.Append([..npcHeader,2,(byte)'A',..updatedNpcRecord[..88]]),"truncated 0.4.58 NPC record");
        Check(updatedNpcs.Count==1,"NPC parse failure remains atomic");
        Reject(() => npcCatalog.Append([..npcHeader,2,(byte)'A',..npcRecord[..84]]), "truncated NPC table rejected");
        Check(npcCatalog.Count==2, "NPC catalog append is transactional");
        npcRecord[11]=16;
        npcCatalog.Append([..npcHeader,2,(byte)'Q',..npcRecord]);
        npcRecord[11]=2;
        npcCatalog.Append([..npcHeader,2,(byte)'S',..npcRecord]);
        Check(npcCatalog.CanTalk(3) && !npcCatalog.CanTalk(4) && npcCatalog.IsCreature(4),"quest NPCs talk; creatures never do");
        Check(!npcCatalog.CanTalk(1) && !npcCatalog.CanTalk(999),"reserved and unknown NPCs cannot talk");


        byte[] GroundRecord(int uid,int item,int amount,int x,int y) => [..EoWire.Number(uid,2),..EoWire.Number(item,2),..EoWire.Number(0,4),..EoWire.Number(0,4),..EoWire.Number(amount,3),..EoWire.Number(x,1),..EoWire.Number(y,1)];
        byte[] transportListing=[36,214,..EoWire.Number(35,2),..EoWire.Number(123,3),1,.."Travel"u8.ToArray(),255,2,5,.."Boat"u8.ToArray(),..EoWire.Number(104,2),..EoWire.Number(747,2),2,1,..EoWire.Number(0,2),1,1,..EoWire.Number(0,2)];
        var transport=WorldTransport.Parse(transportListing);
        Check(transport.ServiceId==35 && transport.Title=="Travel" && transport.SessionId==123 && transport.Options.Single().Name=="Boat" && transport.Options[0].Fields[1]==747,"transport listing decodes bounded header and option fields");
        var ticketedAir=new WorldTransport(21,2,"Aeven Airliner 121",[new("Snowlandia Airdock",[8,121,19,15,250,42,24,1])]){Payment=new(748,"Air Ticket")};
        var ticketedBoat=new WorldTransport(6,1,"Aeven SeaLiner 106",[new("Wacku Wilds Port",[11,106,18,15,316,46,42,1])]){Payment=new(747,"Boat Ticket")};
        var ticketedJosand=new WorldTransport(1,1,"Aeven SeaLiner 101",[new("Josand Port",[10,101,22,15,287,28,41,1])]){Payment=new(747,"Boat Ticket")};
        Check(ticketedAir.CanSelect(0,new WorldInventory(1,100,[new(748,1)])) && !ticketedAir.CanSelect(0,new WorldInventory(0,100,[]))
            && !ticketedAir.CanSelect(0,new WorldInventory(1,100,[new(747,1)])) && !ticketedAir.CanSelect(1,new WorldInventory(1,100,[new(748,1)])),
            "ticketed airliner requires a confirmed Air Ticket and exact offered destination");
        Check(ticketedBoat.CanSelect(0,new WorldInventory(1,100,[new(747,1)])) && !ticketedBoat.CanSelect(0,new WorldInventory(1,100,[new(748,1)]))
            && !ticketedBoat.CanSelect(1,new WorldInventory(1,100,[new(747,1)]))
            && ticketedJosand.CanSelect(0,new WorldInventory(1,100,[new(747,1)])),
            "ticketed sealiner requires a confirmed Boat Ticket and exact offered destination");
        Check(!new WorldTransport(21,0,"Unknown paid service",[new("Somewhere",[0,0,0,0,0,0,0,1])]).CanSelect(0,new WorldInventory(1,100,[new(748,1)])),
            "unidentified paid transport remains unavailable");
        Check(!new WorldTransport(21,2,"Unverified Airliner",[new("Somewhere",[8,121,19,15,250,42,24,1])]).CanSelect(0,new WorldInventory(1,100,[new(748,1)])),
            "paid travel needs publication metadata");
        Reject(()=>WorldTransport.Parse(transportListing[..^1]),"truncated transport option rejected");
        var transportSession=new RechargedSession(Reply(ProtocolDialect.Recharged,1),challenge,RechargedWireVersion.Current0458);
        Check(RechargedSession.Transform(transportSession.RequestTransport(35).AsSpan(2),oldKey,false).SequenceEqual((byte[])[31,37,8,..EoWire.Number(35,2),1]),"transport request current wire and NPC identity");
        Check(RechargedSession.Transform(transportSession.SelectTransport(transport,0).AsSpan(2),oldKey,false).SequenceEqual((byte[])[29,37,9,..EoWire.Number(35,2),1,..EoWire.Number(123,4)]),"transport selection uses zero-based choice and four-byte session");
        Reject(()=>transportSession.SelectTransport(transport,1),"transport selection outside offered choices rejected");

        Check(!System.Text.Json.JsonSerializer.Serialize(transport).Contains("SessionId"),"transport observation omits session secret");
        var groundWorld = new RechargedWorldState(99);
        var groundRecord = GroundRecord(7,12,30,10,11);
        Check(groundWorld.Apply([13,100,..groundRecord,255]),"ground item appearance changes world");
        Check(groundWorld.GroundItems.Single()==new WorldGroundItem(7,12,30,10,11),"ground appearance preserves UID, item, quantity and coordinates");
        Reject(()=>WorldGroundItem.ParseAppearance([13,100,..GroundRecord(8,12,1,10,11),255,1]),"malformed later ground record rejected atomically");
        Check(groundWorld.Apply([13,100,..GroundRecord(8,12,1,10,11),255,1]) && groundWorld.GroundItemIssue is not null,"unsupported ground appearance retains session and marks pickup unavailable");
        Check(groundWorld.GroundItems.Count==1,"invalid batch does not leave partial ground items");
        byte[] dropRecord=[..groundRecord[2..12],..EoWire.Number(8,2),..groundRecord[12..]];
        Check(groundWorld.Apply([17,100,..dropRecord]),"server drop creates ground item");
        Check(groundWorld.GroundItems.Single(i=>i.Id==8).Amount==30,"drop uses descriptor-first layout");
        Reject(()=>WorldGroundItem.ParseDrop([17,100,..dropRecord[..^1]]),"truncated drop rejected");
        Check(groundWorld.Apply([17,100,..dropRecord[..^1]]) && !groundWorld.RequestPickup(8),"truncated drop does not disconnect or allow pickup");
        Check(groundWorld.Apply([27,100,..EoWire.Number(8,2)]) && groundWorld.GroundItems.Count==1,"server removal removes only named ground UID");
        Check(!groundWorld.IsOccupied(10,11),"ground items do not block walking");

        var combatWorld = new RechargedWorldState(99);
        byte[] combatAppearance=[13,220,..EoWire.Number(5,2),..EoWire.Number(2,2),11,12,3,255];
        combatWorld.Apply(combatAppearance);
        byte[] Outcome(int hp,int damage,bool killed) => [46,220,..EoWire.Number(99,2),..EoWire.Number(5,2),..EoWire.Number(hp,1),..EoWire.Number(damage,4),..EoWire.Number(0,1),..EoWire.Number(killed?1:0,1)];
        Check(combatWorld.Apply(Outcome(60,123,false)),"server NPC damage updates known target");
        Check(combatWorld.Npcs.Single().HealthPercent==60 && combatWorld.Npcs.Single().Hits.Single().Damage==123,"health percentage and four-byte damage are distinct");
        var beforeCombat=combatWorld.Npcs.Single();
        Reject(()=>combatWorld.Apply(Outcome(50,10,false)[..^1]),"truncated NPC combat rejected");
        var malformedLaterOutcome=Outcome(50,10,false)[4..];malformedLaterOutcome[2]=255;
        Reject(()=>combatWorld.Apply([..Outcome(50,10,false),..malformedLaterOutcome]),"invalid later EO numeric record rejected atomically");
        Check(combatWorld.Npcs.Single()==beforeCombat,"malformed batch preserves health and feedback");
        for(int i=0;i<12;i++)combatWorld.Apply(Outcome(50,1,false));
        Check(combatWorld.Npcs.Single().Hits.Count==8,"rapid damage feedback is bounded");
        Check(combatWorld.Apply(Outcome(0,30,true)) && !combatWorld.IsOccupied(10,11),"confirmed death clears collision immediately");
        Check(combatWorld.Npcs.Single().DiedMilliseconds!=null,"confirmed death retains a fading visual");
        combatWorld.Apply([27,220,..EoWire.Number(5,2)]);
        Check(combatWorld.Npcs.Count==1,"immediate removal acknowledgement preserves death fade");
        var deathTime=combatWorld.Npcs.Single().DiedMilliseconds!.Value;
        Check(!combatWorld.PurgeDeadNpcs(deathTime+699) && combatWorld.Npcs.Count==1,"death state survives for the full existing fade interval");
        Check(combatWorld.PurgeDeadNpcs(deathTime+700) && combatWorld.Npcs.Count==0,"death state expires without another NPC packet");
        combatWorld.Apply(combatAppearance);
        Check(!combatWorld.PurgeDeadNpcs(deathTime+5000) && combatWorld.Npcs.Count==1,"old death deadline cannot remove a respawned NPC");
        Check(combatWorld.IsOccupied(10,11) && combatWorld.Npcs.Single().HealthPercent==null && combatWorld.Npcs.Single().Hits.Count==0,"respawn identity resets combat and death state");
        byte[] NpcStrike(int source,int target,int kind=1,int hp=50,int damage=10,int direction=3,int animate=1) =>
            [35,220,..EoWire.Number(source,2),..EoWire.Number(direction,1),..EoWire.Number(kind,1),
                ..EoWire.Number(target,2),..EoWire.Number(hp,1),..EoWire.Number(animate,1),..EoWire.Number(damage,4),1];
        var attackedWorld=new RechargedWorldState(42);
        var attackedData=(byte[])appearanceData.Clone();
        EoWire.Number(100,3).CopyTo(attackedData,18);EoWire.Number(200,3).CopyTo(attackedData,21);
        attackedWorld.Apply([13,224,..System.Text.Encoding.ASCII.GetBytes("Example"),255,..attackedData,255]);
        attackedWorld.Apply(combatAppearance);
        Check(attackedWorld.Apply(NpcStrike(5,42)),"NPC attack updates player and attacker");
        Check(attackedWorld.Player is {Hp:90,HealthPercent:50} && attackedWorld.Player.Hits.Single().Damage==10,"incoming damage subtracts once from local HP independently of percentage");
        Check(attackedWorld.Npcs.Single() is {Direction:3,AttackStartedMilliseconds:not null},"NPC attack starts original directional pose");
        var beforeStrike=attackedWorld.Player;
        var invalidDirection=NpcStrike(5,42);invalidDirection[4]=255;
        Check(attackedWorld.Apply([..NpcStrike(5,42),..invalidDirection[2..]]) && attackedWorld.NpcCombatIssue is not null,"malformed numeric direction retains diagnostics without ending the session");
        Check(attackedWorld.Player==beforeStrike,"malformed attack batch cannot subtract partial HP");
        var combatRecoverySession=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Legacy0457);
        Check(attackedWorld.TakeAppearanceRequest(combatRecoverySession) is not null,"unsupported combat requests authoritative player recovery");
        attackedWorld.Apply(invalidDirection);
        Check(attackedWorld.TakeAppearanceRequest(combatRecoverySession) is null,"repeated unsupported combat cannot flood appearance recovery");
        Reject(()=>NpcAttack.Parse(NpcStrike(5,42)[..^1]),"truncated attack record rejected");
        Check(NpcAttack.Parse(NpcStrike(5,42,kind:3)).Single().TargetKind==3,"opaque target kind retains original skip-effects behavior");
        Check(NpcAttack.Parse(NpcStrike(5,42,direction:4)).Single().Damage==10,"unmapped visual direction does not discard confirmed damage");
        Check(attackedWorld.Apply(NpcStrike(999,42,damage:0,animate:0)) && attackedWorld.Player!.Hp==90,"unknown attacker miss still produces feedback without reducing HP");
        for(var i=0;i<12;i++)attackedWorld.Apply(NpcStrike(5,42,damage:0));
        Check(attackedWorld.Player!.Hits.Count==8,"incoming player hit feedback bounded");
        Check(attackedWorld.Apply(NpcStrike(5,42,hp:0,damage:10000)) && attackedWorld.Player!.Hp==0,"lethal incoming damage clamps HP at zero");
        Check(attackedWorld.Apply(NpcStrike(999,5,kind:2,hp:0)) && attackedWorld.Npcs.Single().DiedMilliseconds!=null,"NPC versus NPC lethal outcome starts death fade");
        var combatRaster=new Raster(100,100,new byte[100*100*4]);
        CombatOverlay.Draw(combatRaster,new WorldNpc(1,1,0,0,0){HealthPercent=50,Hits=[new CombatHit(123,1000,false)]},50,50,1000);
        Check(combatRaster.Rgba.Any(v=>v!=0),"combat overlay draws health and original bitmap digits");
        var expiredRaster=new Raster(100,100,new byte[100*100*4]);
        CombatOverlay.Draw(expiredRaster,new WorldNpc(1,1,0,0,0){DiedMilliseconds=1000,HealthPercent=0},50,50,1700);
        Check(expiredRaster.Rgba.All(v=>v==0),"completed death fade has no persistent health bar");
        var visibilityClock=new ManualTimeProvider();visibilityClock.AdvanceTo(1000);
        var npcState = new RechargedWorldState(99,timeProvider:visibilityClock);
        byte[] npcAppearance = [13,220,..EoWire.Number(5,2),..EoWire.Number(2,2),11,12,3,255];
        Check(npcState.Apply(npcAppearance) && npcState.Npcs.Single() with {AnimationStartedMilliseconds=0} == new WorldNpc(5,2,10,11,2), "NPC appearance fields");
        Check(npcState.Npcs.Single().AnimationStartedMilliseconds>0,"NPC appearance has a monotonic animation phase");
        Check(npcState.Apply([21,220,..EoWire.Number(5,2),12,12,14]) && npcState.Npcs.Single().X==11 && npcState.Npcs.Single().Direction==3, "NPC movement strips packed action flags");
        Reject(() => npcState.Apply([21,220,..EoWire.Number(5,2),13,12,2,..EoWire.Number(5,2),14,12,5]), "invalid second NPC movement rejected");
        Check(npcState.Npcs.Single().X==11, "malformed NPC batch does not partially apply");
        Reject(() => WorldNpc.ParseAppearance(npcAppearance[..^1]), "NPC appearance requires delimiter");
        Check(npcState.Apply([2,206,1,1,1,255,255]) && npcState.Npcs.Count==1, "zero visibility mask preserves known NPCs");
        Reject(() => npcState.Apply([2,206,1,1,3,255,2,255]), "odd NPC visibility list rejected");
        Check(npcState.Npcs.Count==1, "invalid visibility leaves scene intact");
        Check(npcState.Apply([2,206,1,1,3,255,255]) && npcState.Npcs.Count==0, "authoritative empty NPC list removes departed entities");
        var visibilitySession = new RechargedSession(Reply(ProtocolDialect.Recharged,1),challenge, RechargedWireVersion.Legacy0457);
        npcState.Apply(npcAppearance);
        npcState.Apply([2,206,1,1,4,..EoWire.Number(99,2),..EoWire.Number(7,2),255,
            ..EoWire.Number(5,2),..EoWire.Number(6,2),..EoWire.Number(6,2),255]);
        var visibilityRequest = npcState.TakeAppearanceRequest(visibilitySession)!;
        Check(RechargedSession.Transform(visibilityRequest.AsSpan(2),oldKey,false).SequenceEqual(
            (byte[])[1,218,8,2,..EoWire.Number(7,2),255]),
            "visibility requests unknown players immediately, excluding self and known entities");
        Check(npcState.TakeAppearanceRequest(visibilitySession)==null,"expected NPC appearance receives its existing grace interval");
        visibilityClock.AdvanceTo(1200);
        visibilityRequest=npcState.TakeAppearanceRequest(visibilitySession)!;
        Check(RechargedSession.Transform(visibilityRequest.AsSpan(2),oldKey,false).SequenceEqual(
            (byte[])[1,218,9,2,255,..EoWire.Number(6,2)]),
            "unresolved expected NPC appearance is requested once after grace");
        Check(npcState.TakeAppearanceRequest(visibilitySession)==null,"appearance request consumed once");
        npcState.Apply([13,220,..EoWire.Number(6,2),..EoWire.Number(2,2),11,12,3,255]);
        npcState.Apply([2,206,1,1,3,255,..EoWire.Number(5,2),..EoWire.Number(6,2),255]);
        Check(npcState.Npcs.Count==2 && npcState.TakeAppearanceRequest(visibilitySession)==null,
            "new NPC appears and is not requested again after response");
        Reject(()=>visibilitySession.RequestAppearances([],[]),"empty visibility request rejected");
        Reject(()=>visibilitySession.RequestAppearances([], [64009]),"oversized entity ID rejected");
        npcState.Apply(npcAppearance);
        Reject(()=>npcState.Apply([27,220,..EoWire.Number(5,2),1]),"NPC removal batch rejects partial ID");
        Check(npcState.Npcs.Any(n=>n.Id==5),"bad disappearance batch leaves NPC collision intact");
        Check(npcState.Apply([27,220,..EoWire.Number(5,2)]) && !npcState.Npcs.Any(n=>n.Id==5),"NPC disappearance removes entity");
        Check(!npcState.Apply([27,220,..EoWire.Number(5,2)]),"duplicate NPC removal is harmless");
        var fullEquipment = CharacterAppearance.Standing(dressed with { Equipment=[1,1,1,1,1] });
        Check(fullEquipment.Any(l=>l.Archive==18) && fullEquipment[0].Archive==20 && fullEquipment[^1].Archive==22, "standing hat weapon and shield composition");
        Check(fullEquipment.Single(l=>l.Archive==18).Height==null, "hat includes full artwork height");
        var motion = new WorldMotion();
        motion.Update([(false,1,5,5),(true,1,7,7)],0);
        motion.Update([(false,1,6,5),(true,1,7,7)],1);
        Check(motion.Position(false,1,1)==new ScenePosition(5,5), "confirmed movement starts at prior visual position");
        Check(motion.Position(false,1,1.125)==new ScenePosition(5.5,5), "confirmed movement interpolates halfway");
        Check(motion.Position(false,1,2)==new ScenePosition(6,5), "movement clamps at server destination");
        Check(motion.Position(true,1,1.125)==new ScenePosition(7,7), "NPC and player IDs are separate");
        motion.Update([(false,1,20,20)],3);
        Check(motion.Position(false,1,3)==new ScenePosition(20,20), "teleports snap instead of crossing scenery");
        var walkingLayers = CharacterAppearance.Walking(dressed,2);
        Check(walkingLayers.Single(l=>l.Archive==11) is {Graphic:2,SourceX:260,Width:26,Height:61}, "walking body selects gender and step frame");
        Check(walkingLayers.Single(l=>l.Archive==14).Graphic==45, "walking boots use four-frame sequence");
        Check(CharacterAppearance.Walking(dressed with {Direction=2},2).Single(l=>l.Archive==14).Graphic==49, "walking boots select rear sequence");
        Check(motion.WalkingFrame(false,1,3)==null, "teleports do not animate a walk");
        var flowing=new WorldMotion();
        flowing.Update([(false,1,0,0)],0);
        flowing.Update([(false,1,1,0)],1);
        var joint=flowing.Position(false,1,1.3);
        flowing.Update([(false,1,2,0)],1.3);
        Check(flowing.Position(false,1,1.3)==joint,"successive confirmed steps preserve position continuity");
        Check(flowing.WalkingFrame(false,1,1.3)==2,"successive steps preserve walking cycle instead of restarting");
        Check(flowing.Position(false,1,1.45).X>1 && flowing.Position(false,1,1.45).X<2,"movement adapts to confirmed cadence without prediction");
        Check(flowing.WalkingFrame(false,1,1.65)!=null,"short confirmation jitter retains the final stride pose");
        Check(flowing.Position(false,1,1.65)==new ScenePosition(2,0),"stride grace never predicts beyond confirmed destination");
        Check(flowing.WalkingFrame(false,1,1.7)==null,"stopped walking returns to idle after bounded grace");
        double LocalPhase(double seconds)=>1+(seconds-1)*WorldMovementTiming.WalkSeconds/WorldMotion.StepSeconds;
        var turningMotion=new WorldMotion();turningMotion.SetLocalIntent(1,true,0);
        turningMotion.Update([(false,1,0,0)],0);turningMotion.Update([(false,1,1,0)],LocalPhase(1));
        Check(turningMotion.MovingDirection(false,1,LocalPhase(1.1))==3,"visual facing follows unfinished confirmed east step");
        turningMotion.Update([(false,1,1,1)],LocalPhase(1.2));
        Check(turningMotion.Position(false,1,LocalPhase(1.21)).Y==0 && turningMotion.MovingDirection(false,1,LocalPhase(1.21))==3,"turn completes old axis before new axis");
        Check(turningMotion.Position(false,1,LocalPhase(1.3)).X==1 && turningMotion.MovingDirection(false,1,LocalPhase(1.3))==0,"corner uses new facing only on new segment");
        turningMotion.SetLocalIntent(1,false,LocalPhase(1.31));
        Check(turningMotion.Position(false,1,LocalPhase(1.501))==new ScenePosition(1,1) && turningMotion.WalkingFrame(false,1,LocalPhase(1.501))==null,"release finishes accepted step at its existing pace without gait grace");
        turningMotion.Update([(false,1,1,2)],LocalPhase(1.5));
        Check(turningMotion.Position(false,1,LocalPhase(1.751))==new ScenePosition(1,2),"late accepted step settles at normal walking pace after release");
        var localCadence=new WorldMotion();localCadence.SetLocalIntent(1,true,0);
        localCadence.Update([(false,1,0,0)],0);
        for(var step=1;step<=12;step++)
        {
            var start=step*WorldMovementTiming.WalkSeconds;
            localCadence.Update([(false,1,step,0)],start);
            Check(localCadence.Position(false,1,start+.371).X==step,"held local walking retains a bounded cadence without accumulating remote interpolation delay");
        }
        // Reproduce a phone RTT that outlasts both the press and visual step.
        var inFlight=new WorldMotion();inFlight.SetLocalIntent(1,true,0);
        inFlight.Update([(false,1,0,0)],0);
        inFlight.Update([(false,1,0,0)],LocalPhase(1),(1,0));
        Check(inFlight.Position(false,1,LocalPhase(1.1)).X>0,"local step starts before server acknowledgement");
        inFlight.SetLocalIntent(1,false,LocalPhase(1.15));
        inFlight.Update([(false,1,0,0)],LocalPhase(1.2),(1,0));
        Check(inFlight.Position(false,1,LocalPhase(1.251))==new ScenePosition(1,0),"release settles the single in-flight tile");
        inFlight.Update([(false,1,1,0)],LocalPhase(1.65));
        Check(inFlight.Position(false,1,LocalPhase(1.65))==new ScenePosition(1,0) && inFlight.WalkingFrame(false,1,LocalPhase(1.65))==null,"late confirmation never replays movement after release");
        inFlight.SetLocalIntent(1,true,LocalPhase(2));
        inFlight.Update([(false,1,1,0)],LocalPhase(2),(2,0));
        inFlight.Update([(false,1,1,0)],LocalPhase(2.5));
        Check(inFlight.Position(false,1,LocalPhase(2.76))==new ScenePosition(1,0),"rejected step reconciles to authoritative origin");
        inFlight.Update([(false,1,1,0)],LocalPhase(3),(5,0));
        Check(inFlight.Position(false,1,LocalPhase(3.3))==new ScenePosition(1,0),"presentation cannot predict several tiles");
        var jitterMotion=new WorldMotion();jitterMotion.Update([(false,1,0,0)],0);
        double confirmedAt=1;double lastVisual=0;var stalls=0;
        for(var step=1;step<=30;step++)
        {
            jitterMotion.Update([(false,1,step,0)],confirmedAt);
            var interval=step%2==0?.28:.25;
            for(var t=confirmedAt+.01;t<confirmedAt+interval;t+=.01)
            {
                var position=jitterMotion.Position(false,1,t).X;
                Check(position>=lastVisual && position<=step,"jitter interpolation remains monotonic and within confirmed destination");
                if(step>5 && position==lastVisual)stalls++;
                lastVisual=position;
            }
            confirmedAt+=interval;
        }
        Check(stalls==0,"steady alternating confirmation jitter has no stopped render samples after warmup");
        Check(jitterMotion.Position(false,1,confirmedAt+1).X==30 && jitterMotion.WalkingFrame(false,1,confirmedAt+1)==null,"release settles on confirmed tile and ends gait");
        for(int facing=0;facing<4;facing++)
        {
            var equipment=new int[9];equipment[3]=1;
            var slash=WeaponSlash.Layer(dressed with {Direction=facing,Equipment=equipment},null);
            Check(slash is {Archive:3,Graphic:8,Width:58,Height:58,Opacity:96} && slash.SourceX==facing*58 && slash.SourceY==174,"original directional axe slash frame");
        }
        Check(WeaponSlash.Layer(dressed with {Equipment=new int[9]},null)==null,"unarmed attacks have no weapon slash");
        var camera = new WorldCamera(100,200);
        Check(camera.Project(100,200) == (320,240), "camera centers player on large maps");
        Check(camera.Project(101,200) == (352,256) && camera.Project(100,201) == (288,256), "camera preserves isometric movement directions");
        Check(new WorldCamera(101,200).Project(101,200) == (320,240), "camera follows player without changing viewport");
        var png = WorldRenderer.Png(raster);
        Check(png.Take(8).SequenceEqual(new byte[] {137,80,78,71,13,10,26,10}), "PNG signature");
        using (var compressedPixels = new MemoryStream(png,41,BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33)),false))
        using (var z = new System.IO.Compression.ZLibStream(compressedPixels,System.IO.Compression.CompressionMode.Decompress))
        using (var decoded = new MemoryStream())
        {
            z.CopyTo(decoded);
            Check(decoded.ToArray().SequenceEqual(new byte[] {0}.Concat(raster.Rgba)), "PNG pixel round trip");
        }

        foreach(var gender in new[]{0,1})foreach(var direction in new[]{0,1,2,3})foreach(var frame in new[]{0,1})
        {
            var actor=new WorldActor(1,"Example",1,1,direction,gender,15,0,0,10,10,new int[9]);
            var body=CharacterAppearance.Attacking(actor,frame).Single(l=>l.Archive==11);
            Check(body.Graphic==3 && body.SourceX+body.Width<=192 && body.SourceY+body.Height<=928,
                "attack body crop stays inside original sheet for every gender/facing/frame");
        }

        // Regression: body/equipment must share the official composite-canvas anchors.
        foreach(var gender in new[]{0,1})foreach(var direction in new[]{0,1,2,3})
        {
            var actor=new WorldActor(1,"Equipped",1,1,direction,gender,0,1,0,10,10,new[]{1,1,1,1,1,0,0,0,0});
            var windup=CharacterAppearance.Attacking(actor,0);
            var strike=CharacterAppearance.Attacking(actor,1);
            var standing=CharacterAppearance.Standing(actor);
            Check(windup.Single(l=>l.Archive==11).Left==-13-gender && strike.Single(l=>l.Archive==11).Left==-11+gender,"official body anchors differ for wind-up and strike");
            var boots=14+(gender==1?0:1);
            Check(windup.Single(l=>l.Archive==boots).Graphic==standing.Single(l=>l.Archive==boots).Graphic && strike.Single(l=>l.Archive==boots).Graphic==standing.Single(l=>l.Archive==boots).Graphic+10,"boots change pose only on strike");
            var hair=12+(gender==1?0:1);var back=direction is 1 or 2;
            Check(strike.First(l=>l.Archive==hair).Left==-17+(back?2*gender:0),"head follows official strike anchor in every facing");
            var weaponArchive=20+(gender==1?0:1);
            Check(strike.Count(l=>l.Archive==weaponArchive)==(back?1:2),"front melee strike includes separate foreground weapon part");
            if(!back)Check(strike.Last().Archive==weaponArchive && strike.Last().Graphic==17,"foreground strike renders above armor and shield");

        }

        // Missing/blank weapon frames must not erase the equipped weapon; valid split
        // poses must remain untouched, even if one of their two parts is blank.
        foreach(var direction in new[]{0,1,2,3})
        {
            var actor=new WorldActor(1,"Axe",0,0,direction,1,0,0,0,10,10,new[]{0,0,0,11,0});
            var back=direction is 1 or 2;
            var windupGraphic=1013+(back?2:0);
            var fallback=CharacterAppearance.Attacking(actor,1,null,l=>l.Graphic==windupGraphic);
            Check(fallback.Single(l=>l.Archive==20).Graphic==windupGraphic,"blank strike retains available axe wind-up in every direction");
            var standingFallback=CharacterAppearance.Attacking(actor,1,null,l=>l.Graphic==1001+(back?1:0));
            Check(standingFallback.Single(l=>l.Archive==20).Graphic==1001+(back?1:0),"missing whole attack uses held weapon pose");
            var original=CharacterAppearance.Attacking(actor,1);
            var valid=CharacterAppearance.Attacking(actor,1,null,l=>l.Graphic==(back?1016:1017));
            Check(original.SequenceEqual(valid),"valid strike preserves split layer order even with blank rear part");
        }

        // Current-format synthetic bow + quiver records exercise asset selection without local assets.
        var bowRecord=Enumerable.Repeat((byte)1,78).ToArray();bowRecord[3]=11;bowRecord[4]=2;EoWire.Number(120,3).CopyTo(bowRecord,47);
        var quiverRecord=(byte[])bowRecord.Clone();quiverRecord[3]=12;quiverRecord[4]=6;EoWire.Number(14,3).CopyTo(quiverRecord,47);
        var rangedCatalog=new ItemCatalog();rangedCatalog.Append([..itemHeader,2,(byte)'B',..bowRecord,2,(byte)'Q',..quiverRecord]);
        foreach(var gender in new[]{0,1})foreach(var direction in new[]{0,1,2,3})
        {
            var actor=new WorldActor(1,"Archer",1,1,direction,gender,0,0,0,10,10,new[]{0,0,0,1,2});
            var shooting=CharacterAppearance.Attacking(actor,0,rangedCatalog);
            var body=shooting.Single(l=>l.Archive==11);
            Check(body.Graphic==7 && body.SourceX+body.Width<=100 && body.SourceY+body.Height<=928,"ranged body uses valid shooting sheet crop");
            Check(shooting.Single(l=>l.Archive is 20 or 21).Graphic==11918+(direction is 1 or 2?1:0),"bows use existing shooting resources rather than melee resources");
            Check(shooting.Single(l=>l.Archive is 22 or 23).Graphic==653+(direction is 1 or 2?1:0),"quiver uses attack pose");
            Check(CharacterAppearance.Attacking(actor,1,rangedCatalog).SequenceEqual(CharacterAppearance.Standing(actor,rangedCatalog)),"ranged recovery restores coordinated standing layers");
            Check(WeaponSlash.Layer(actor,rangedCatalog)==null,"ranged attacks do not display melee slash");
        }

        byte[] inventoryPacket=[241,226,..EoWire.Number(12,2),..EoWire.Number(70,2),..EoWire.Number(5,2),1,1,1,1,1,1,1,1,..EoWire.Number(9,4)];
        var bag=WorldInventory.Parse(inventoryPacket);
        Check(bag.Weight==12 && bag.Capacity==70 && bag.Entries.Single() is {ItemId:5,Amount:9},"inventory snapshot reads weight and item quantity");
        Check(worldState.Apply(inventoryPacket) && worldState.Inventory?.Entries.Single() is {ItemId:5,Amount:9},"inventory snapshot applies atomically");
        var previousBag=worldState.Inventory;
        Reject(()=>WorldInventory.Parse(inventoryPacket[..^1]),"truncated inventory record rejected");
        Check(worldState.Apply(inventoryPacket[..^1]) && worldState.InventoryUnsupported,"unsupported bag response does not abort world session");
        Check(ReferenceEquals(previousBag,worldState.Inventory),"invalid inventory leaves prior contents intact");
        Check(WorldInventory.Parse([241,226,1,254,1,254]).Entries.Count==0,"empty bag snapshot supported");
        // Current item-table graphics/footprints differ from legacy EIF offsets.
        var iconRecord=(byte[])itemData.Clone();EoWire.Number(362,2).CopyTo(iconRecord,1);EoWire.Number(1,1).CopyTo(iconRecord,74);
        var iconsCatalog=new ItemCatalog();iconsCatalog.Append([..itemHeader,2,(byte)'S',..iconRecord]);
        Check(iconsCatalog.Find(1) is {InventoryGraphic:362,InventorySize:1} && iconsCatalog.Find(1)!.Footprint==(1,2),"current inventory graphic and footprint fields");
        foreach(var restriction in new[]{0,1,2,3,7})
        {
            var record=(byte[])iconRecord.Clone();EoWire.Number(restriction*32+17,1).CopyTo(record,7);
            var flags=new ItemCatalog();flags.Append([..itemHeader,2,(byte)'C',..record]);
            Check(flags.Find(1)!.EquipmentRestriction==restriction && flags.Find(1)!.Cursed==(restriction==2),"current packed restriction bits remain separate from low flags");
        }
        for(int size=0;size<8;size++)Check((new ItemAppearance(0,0,0){InventorySize=size}).Footprint==(size/4+1,size%4+1),"multi-cell footprint mapping");
        var footprints=new[]{(2,4),(1,3),(2,2),(1,1),(2,1),(1,4)};
        foreach(int columns in new[]{2,5,8})
        {
            var placements=InventoryLayout.Pack(footprints,columns);var cells=new HashSet<(int,int)>();
            Check(placements.Count==footprints.Length,"packing preserves each inventory entry");
            foreach(var p in placements){Check(p.X>=0&&p.X+p.Width<=columns,"packed footprint stays inside columns");for(int y=0;y<p.Height;y++)for(int x=0;x<p.Width;x++)Check(cells.Add((p.X+x,p.Y+y)),"multi-cell inventory items do not overlap");}
        }
        Check(InventoryLayout.Pack([],8).Count==0,"empty inventory layout");
        Reject(()=>InventoryLayout.Pack([(3,1)],8),"unsupported footprint rejected");


        var panCamera=new CameraPan();
        panCamera.Present(new WorldCamera(50,50),120,90);
        panCamera.Drag(64,0);
        Check(panCamera.Center==(49,51),"horizontal drag anchors camera in map coordinates");
        panCamera.Drag(0,32);
        Check(panCamera.Center==(48,50),"vertical drag inverts diamond projection");
        panCamera.Present(new WorldCamera(55,55),120,90);
        Check(panCamera.Center==(48,50),"moving player or delayed presentation cannot move inspection camera");
        panCamera.Drag(double.NaN,0);
        Check(panCamera.Center==(48,50),"invalid drag ignored");
        panCamera.Drag(-6400,0);
        Check(panCamera.Center==(119,0),"camera reaches map edge beyond former player radius");
        panCamera.Drag(12800,0);
        Check(panCamera.Center==(0,89),"camera clamps against opposite rectangular map bounds");
        panCamera.Reset();
        Check(panCamera.Center is null,"attack restores follow mode");
        panCamera.Present(new WorldCamera(20,30),120,90);
        panCamera.Drag(64,0);
        Check(panCamera.Center==(19,31),"next drag anchors to latest displayed player position");
        panCamera.Retain(new WorldCamera(42.5,38.25));
        Check(panCamera.Center==(42.5,38.25),"closing an inspected map retains its camera instead of following player");
        panCamera.Present(new WorldCamera(20,30),120,90);
        Check(panCamera.Center==(42.5,38.25),"a late frame cannot overwrite the retained map center");
        panCamera.Reset();
        Check(panCamera.Center is null,"attack can recenter after closing map");

        var doorSession=new RechargedSession(Reply(ProtocolDialect.Recharged,1),challenge, RechargedWireVersion.Legacy0457);
        var doorPacket=doorSession.OpenDoor(19,13);
        Check(RechargedSession.Transform(doorPacket.AsSpan(2),oldKey,false).SequenceEqual((byte[])[36,213,8,20,14]),"door request uses verified action/family and coordinates");
        Reject(()=>doorSession.OpenDoor(250,0),"invalid outgoing door coordinate");
        portalMap[143]=11; portalMap[144]=254; portalMap[146]=6; portalMap[148]=30; portalMap[149]=254;
        var parsedDoor=WorldMap.Load(portalMap).Portals.Single();
        Check(parsedDoor.Key==10 && parsedDoor.MinimumLevel==5 && parsedDoor.DestinationMapId==29,"map door restrictions and destination offsets");
        long doorTime=1000;
        var doors=new WorldDoors(()=>doorTime);
        byte[] DoorUpdate(byte action,params int[] values) => [action,213,..values.SelectMany(v=>EoWire.Number(v,1))];
        Check(!doors.IsOpen(2,3),"door starts closed");
        Check(doors.Apply(DoorUpdate(36,2,3)),"door open acknowledgement handled");
        Check(doors.IsOpen(2,3),"acknowledged door opens");
        doorTime=4999;
        Check(doors.IsOpen(2,3),"door remains open before timeout");
        doors.Apply(DoorUpdate(36,2,3));
        doorTime=5000;
        Check(!doors.IsOpen(2,3),"duplicate open does not extend four second timeout");
        doors.Apply(DoorUpdate(21,2,3,1)); doorTime=100000;
        Check(doors.IsOpen(2,3),"explicit door state persists");
        doors.Apply(DoorUpdate(21,2,3,2));Check(doors.IsOpen(2,3),"positive extended portal state remains open");
        Reject(()=>doors.Apply(DoorUpdate(21,2,3,0,250,5,2)),"invalid later door record rejects whole batch");
        Check(doors.IsOpen(2,3),"malformed batch does not partially close door");
        Reject(()=>doors.Apply(DoorUpdate(36,250,3)),"door coordinates bounded");
        Reject(()=>doors.Apply(DoorUpdate(36,2)),"truncated door update rejected");
        doors.Apply(DoorUpdate(21,2,3,0));
        Check(!doors.IsOpen(2,3),"explicit closed state blocks door");
        doors.Apply(DoorUpdate(36,2,3));
        var doorSnapshot=doors.Snapshot(); doors.Clear();
        Check(doorSnapshot.Contains((2,3))&&!doors.IsOpen(2,3),"render snapshot survives map reset independently");
        Check(WorldRenderer.WallFrameCount(32)==1 && WorldRenderer.WallFrameCount(64)==2
            && WorldRenderer.WallFrameCount(96)==3 && WorldRenderer.WallFrameCount(128)==4,"current wall frame widths");
        var doorwayMap=new WorldMap("Fixture",10,10,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray())
            {RestrictedTiles=new HashSet<(int,int)>{(2,3),(4,5)},Portals=[new(2,3,3),new(4,5,3,10)]};
        Check(doorwayMap.CanOpenDoor(2,3)&&!doorwayMap.CanOpenDoor(4,5),"automatic opening excludes locked doors");
        Check(!doorwayMap.CanWalk(2,3,doors),"closed doorway blocks walking");
        Check(doorwayMap.CanLeave(2,3),"player can leave a doorway that closed underneath them");
        doors.Apply(DoorUpdate(36,2,3,4,5));
        Check(doorwayMap.CanWalk(2,3,doors)&&doorwayMap.CanWalk(4,5,doors),"server-confirmed open state permits locked portal traversal");

        var passageMap=doorwayMap with {Portals=[new(4,5,1,2)]};
        var passageDoors=new WorldDoors();
        Check(passageMap.CanWalk(4,5,passageDoors),"factory passage starts open as in official constructor");
        passageDoors.Apply(DoorUpdate(21,4,5,0));
        Check(!passageMap.CanWalk(4,5,passageDoors),"explicit server closure overrides initially open passage");
        passageDoors.Apply(DoorUpdate(21,4,5,1));
        Check(passageMap.CanWalk(4,5,passageDoors),"server reopens passage");
        passageDoors.Apply(DoorUpdate(21,8,8,1));
        Check(!passageMap.CanWalk(2,3,passageDoors),"open update does not unlock unrelated wall");

        var equipmentPacket = new byte[] {241,227,1}.Concat(Enumerable.Range(0,23).SelectMany(i => EoWire.Number(i,2).Concat(Enumerable.Repeat((byte)1,8)))).ToArray();
        var equipmentSnapshot=WorldEquipment.Parse(equipmentPacket);
        Check((int)EquipmentSlot.Weapon==0 && (int)EquipmentSlot.Boots==4 && (int)EquipmentSlot.Accessory==6 && (int)EquipmentSlot.Necklace==8,"current paperdoll order is distinct from classic enum");
        Check(equipmentSnapshot.Slots.SequenceEqual(Enumerable.Range(0,15)),"paperdoll preserves all fifteen slot positions, including empty slots");
        Check(equipmentSnapshot.CosmeticSlots.SequenceEqual(Enumerable.Range(15,8)),"cosmetic equipment stays separate from ordinary slots");
        Check(worldState.Apply(equipmentPacket) && worldState.Equipment?.Slots[8]==8,"server paperdoll snapshot applied");
        foreach(var length in new[]{0,2,152,232,234})
            Reject(()=>WorldEquipment.Parse(equipmentPacket.Take(length).Concat(length>233?new byte[]{1}:Array.Empty<byte>()).ToArray()),"unsupported equipment length rejected");
        var malformedEquipment=(byte[])equipmentPacket.Clone();malformedEquipment[3+14*10]=255;
        Reject(()=>WorldEquipment.Parse(malformedEquipment),"invalid late equipment ID rejects entire snapshot");
        worldState.Apply(malformedEquipment);
        Check(worldState.Equipment?.Slots[8]==8 && worldState.UnsupportedEquipmentLength==233,"malformed replacement retains last confirmed equipment");
        worldState.Apply(equipmentPacket);
        Check(worldState.UnsupportedEquipmentLength is null,"valid equipment update clears unsupported status");

        byte[] PaperdollFixture()
        {
            var text=new[]{"Preview","Town","Partner","Title","\u0001\u0001\u0001Guild","Rank","Job","\u0003\u0002\u0006\u0001"};
            var body=Enumerable.Repeat((byte)1,301).ToArray();
            EoWire.Number(42,2).CopyTo(body,0);EoWire.Number(12,2).CopyTo(body,4);
            for(var i=0;i<9;i++)EoWire.Number(500+i,3).CopyTo(body,40+3*i);
            body[67]=EoWire.Number(7,1)[0];
            for(var slot=0;slot<23;slot++)EoWire.Number(slot,2).CopyTo(body,70+slot*10);
            return new byte[]{2,227}.Concat(text.SelectMany(t=>System.Text.Encoding.Latin1.GetBytes(t).Concat(new byte[]{255}))).Concat(body).ToArray();
        }
        var dollPacket=PaperdollFixture();var doll=WorldPaperdoll.Parse(dollPacket);
        Check(doll.PlayerId==42 && doll.Gender==0 && doll.Level==12,"paperdoll binary header");
        Check(doll.Name=="Preview" && doll.Home=="Town" && doll.Partner=="Partner" && doll.Title=="Title" && doll.Guild=="Guild" && doll.Rank=="Rank" && doll.Job=="Job","paperdoll text and guild metadata separation");
        Check(doll.Badges.SequenceEqual(new PaperdollBadge[]{new(2,1),new(5,0)}),"paperdoll retains badge atlas coordinates in wire order");
        Check(doll.GuildBanner==new WorldGuildBanner(0,0,0),"paperdoll preserves the default guild emblem");
        Check(doll.CombatStats==new PaperdollCombatStats(500,501,502,503,504,505,506,507,508,7),"official Paperdoll status rows retain each independent encoded value");
        Check(doll.Equipment.Slots[8]==8 && doll.Equipment.CosmeticSlots[7]==22,"paperdoll full equipment record");
        foreach(var length in new[]{0,2,20,dollPacket.Length-1})Reject(()=>WorldPaperdoll.Parse(dollPacket[..length]),"truncated profile rejected");
        Reject(()=>WorldPaperdoll.Parse([..dollPacket,1]),"unsupported profile tail rejected");
        var badDoll=(byte[])dollPacket.Clone();badDoll[2]=0;Reject(()=>WorldPaperdoll.Parse(badDoll),"control characters in profile rejected");
        Check(worldState.Apply(dollPacket)&&worldState.Paperdoll?.PlayerId==42,"profile state applied");
        worldState.Apply(badDoll);Check(worldState.Paperdoll?.Name=="Preview","malformed profile retains last confirmed data");
        worldState.Apply(equipmentPacket);Check(ReferenceEquals(worldState.Paperdoll?.Equipment,worldState.Equipment),"new own equipment refreshes the displayed profile snapshot");
        var inspectingSession=new RechargedSession(Reply(ProtocolDialect.Recharged,1),challenge, RechargedWireVersion.Legacy0457);
        Check(RechargedSession.Transform(inspectingSession.InspectPaperdoll(42).AsSpan(2),oldKey,false).SequenceEqual(new byte[]{1,227,8}.Concat(EoWire.Number(42,2))),"read-only paperdoll request golden payload");
        Reject(()=>inspectingSession.InspectPaperdoll(0),"invalid inspection target");
        var classCatalog=new ClassCatalog();
        var classHeader=new byte[13];"ECF"u8.CopyTo(classHeader);classHeader[10]=5;classHeader[11]=58;
        var classFixture=classHeader.Concat(new byte[]{9}).Concat("Wanderer"u8.ToArray()).Concat(Enumerable.Repeat((byte)1,28)).ToArray();
        classCatalog.Append(classFixture);
        Check(classCatalog.Find(1)=="Wanderer","class table name decoded");
        Reject(()=>classCatalog.Append(classFixture[..^1]),"truncated class record rejected");
        Check(classCatalog.Find(0)==null,"unknown class remains unavailable");

        var descriptorBytes=new byte[]{6,254,2,3,4,5,6,7,8,9};
        var descriptor=ItemDescriptor.Parse(descriptorBytes);
        Check(descriptor.ItemId==5 && descriptor.ToArray().SequenceEqual(descriptorBytes),"complete item variant identity round trips");
        Check(descriptor==ItemDescriptor.Parse(descriptorBytes),"descriptor identity has value equality");
        for(var encoded=1;encoded<=254;encoded++)
        {
            byte[] elemental=[6,254,3,4,5,6,(byte)encoded,8,9,10];
            var exact=ItemDescriptor.Parse(elemental);
            Check(exact.ElementVariant==((encoded-1)&3) && exact.ToArray().SequenceEqual(elemental),
                "element uses the low bits of its biased field without changing descriptor identity");
        }
        var variant=(byte[])descriptorBytes.Clone();variant[9]++;
        Check(descriptor!=ItemDescriptor.Parse(variant),"same item ID with different variant remains distinct");
        descriptorBytes[2]=20;var copy=descriptor.ToArray();copy[2]=30;
        Check(descriptor.ToArray()[2]==2,"descriptor is immutable against source and returned arrays");
        Reject(()=>ItemDescriptor.Parse(new byte[9]),"short item identity rejected");
        Reject(()=>ItemDescriptor.Parse(new byte[]{6,254,1,1,1,1,1,1,1,255}),"invalid variant rejects whole descriptor");
        Check(bag.Entries.Single().Descriptor?.ToArray().SequenceEqual(inventoryPacket.AsSpan(6,10).ToArray())==true,"bag preserves action descriptor");
        Check(doll.Equipment.SlotDescriptors?.Count==15 && doll.Equipment.CosmeticDescriptors?.Count==8,"paperdoll retains ordinary and cosmetic identities");
        var invalidVariant=(byte[])inventoryPacket.Clone();invalidVariant[15]=255;worldState.Apply(invalidVariant);
        Check(ReferenceEquals(worldState.Inventory,previousBag),"malformed variant cannot partially replace inventory");

        var doorPicking=new WorldPicking();doorPicking.Reset(20,20);
        doorPicking.Set(4,5,WorldPicking.DoorTarget(12,17));
        Check(doorPicking.DoorAt(4,5)==(12,17) && doorPicking.ActorAt(4,5)==0,"door facade resolves to portal tile without becoming an actor");
        doorPicking.Set(4,5,42);
        Check(doorPicking.DoorAt(4,5)==null && doorPicking.ActorAt(4,5)==42,"foreground actor occludes door target");
        doorPicking.Set(4,5,0);
        Check(doorPicking.DoorAt(4,5)==null,"foreground scenery clears hidden door picking");

        byte[] pickupPacket=[42,100,..descriptor.ToArray(),..EoWire.Number(77,2),..EoWire.Number(3,3),..EoWire.Number(12,2),..EoWire.Number(70,2)];
        var pickup=WorldItemPickup.Parse(pickupPacket);
        var pickupBag=new WorldInventory(10,70,[new(descriptor.ItemId,2){Descriptor=descriptor}]);
        var mergedPickup=pickup.AddTo(pickupBag);
        var namedPickup=pickup with {Descriptor=ItemDescriptor.Parse([..EoWire.Number(2,2),..Enumerable.Repeat((byte)1,8)]),Amount=1};
        Check(catalog.PickupMessage(namedPickup)=="Picked up 1x A","pickup notice uses catalog name and confirmed quantity");
        Check(catalog.PickupMessage(namedPickup with {Amount=12})=="Picked up 12x A","pickup notice displays full stack quantity");
        Check(new ItemCatalog().PickupMessage(namedPickup)=="Picked up 1x Unknown item","missing catalog name retains quantity without fabricating a name");
        Check(mergedPickup.Entries.Single().Amount==5 && mergedPickup.Weight==12 && mergedPickup.Capacity==70,"pickup adds confirmed quantity and replaces server weight");
        Check(pickupBag.Entries.Single().Amount==2,"pickup preserves prior immutable inventory snapshot");
        Check(pickup.AddTo(new WorldInventory(0,70,[])).Entries.Single().Descriptor==descriptor,"new pickup retains the complete item identity");
        Reject(()=>WorldItemPickup.Parse(pickupPacket[..^1]),"truncated pickup leaves inventory untouched");
        Reject(()=>WorldItemPickup.Parse([..pickupPacket,1]),"unsupported pickup extension rejected");
        Reject(()=>pickup.AddTo(new WorldInventory(1,70,[new(descriptor.ItemId,int.MaxValue){Descriptor=descriptor}])) ,"pickup stack overflow rejected atomically");
        var pickupSession=new RechargedSession(Reply(ProtocolDialect.Recharged,1),challenge, RechargedWireVersion.Legacy0457);
        Check(RechargedSession.Transform(pickupSession.PickUpItem(77).AsSpan(2),oldKey,false).SequenceEqual((byte[])[42,100,8,..EoWire.Number(77,2)]),"pickup request sends ground UID rather than catalog item ID");
        var pickupWorld=new RechargedWorldState(42);
        pickupWorld.Apply([241,226,..EoWire.Number(10,2),..EoWire.Number(70,2),..descriptor.ToArray(),..EoWire.Number(2,4)]);
        Check(pickupWorld.Apply(pickupPacket) && pickupWorld.Inventory?.Entries.Single().Amount==5,"world applies confirmed pickup to bag");
        var beforeInvalidPickup=pickupWorld.Inventory;
        Check(pickupWorld.Apply(pickupPacket[..^1]) && pickupWorld.InventoryUnsupported && pickupWorld.InventoryIssue is not null,"malformed pickup is contained and blocks item changes");
        Check(ReferenceEquals(beforeInvalidPickup,pickupWorld.Inventory),"invalid pickup preserves previous bag object");

        byte[] TradeSide(int id,int quantity)=>[..EoWire.Number(id,2),..(quantity==0?[]:descriptor.ToArray().Concat(EoWire.Number(quantity,4)))];
        var tradeOpen=new byte[]{36,236}.Concat(EoWire.Number(42,2)).Concat("Preview"u8.ToArray()).Concat(new byte[]{255}).Concat(EoWire.Number(43,2)).Concat("Visitor"u8.ToArray()).Concat(new byte[]{255}).Concat(EoWire.Number(10,2)).ToArray();
        Check(WorldTrade.Parse(tradeOpen) is TradeOpened {First.Id:42,Second.Name:"Visitor",ContextValue:10},"trade participants preserve server names and identities");
        byte[] tradeSnapshot=[2,236,..TradeSide(43,2),255,..TradeSide(42,3),255];
        var offers=(TradeOffersChanged)WorldTrade.Parse(tradeSnapshot);
        Check(offers.First.PlayerId==43 && offers.Second.Items[0].Descriptor==descriptor && offers.Second.Items[0].Amount==3,"trade snapshot retains side identity and item variant");
        Check(WorldTrade.Parse(new byte[]{35,236}.Concat(tradeSnapshot[2..]).ToArray()) is TradeCompleted,"completion is distinct from an offer update");
        Check(WorldTrade.Parse([22,236,..EoWire.Number(43,2),3]) is TradeAgreement {Stage:2},"trade final-stage agreement decoded");
        Check(WorldTrade.Parse([37,236,..EoWire.Number(43,2)]) is TradeClosed,"trade cancellation identifies participant");
        Reject(()=>WorldTrade.Parse([22,236,..EoWire.Number(43,2),4]),"unknown trade agreement cannot imply consent");
        Reject(()=>WorldTrade.Parse([2,236,..TradeSide(42,0),255,..TradeSide(42,0)]),"duplicate trade side rejected");
        Reject(()=>WorldTrade.Parse(tradeSnapshot[..^2]),"truncated trade quantity rejected");
        Reject(()=>WorldTrade.Parse([36,236,1,254,65,255,2,254,66,255,1,254]),"zero participant rejected");
        Check(WorldTrade.Parse([1,236,139,..EoWire.Number(43,2),.."Visitor"u8.ToArray()]) is TradeInvitation {PlayerId:43,Name:"Visitor"},"trade invitation exposes sender without accepting");

        var tradeState=new WorldTradeState(42);
        Check(!tradeState.Apply(new TradeAgreement(42,2)),"agreement without an active trade is ignored");
        Check(tradeState.Apply(WorldTrade.Parse(tradeOpen)) && tradeState.Active && tradeState.OwnOffer?.PlayerId==42,"trade opens for the local participant");
        Check(tradeState.Apply(offers) && tradeState.OwnOffer?.Items[0].Amount==3 && tradeState.PartnerOffer?.Items[0].Amount==2,"offer orientation follows identities rather than packet order");
        tradeState.Apply(new TradeAgreement(42,1));tradeState.Apply(new TradeAgreement(43,1));
        var offerRevision=tradeState.Revision;tradeState.Apply(offers);
        Check(tradeState.OwnAgreement==0 && tradeState.PartnerAgreement==0 && tradeState.Revision>offerRevision,"changed offers invalidate both previous agreements");
        Check(!tradeState.Apply(new TradeClosed(99)) && tradeState.Active,"unrelated cancellation cannot close the trade");
        Check(!tradeState.Apply(new TradeOffersChanged(new(42,[]),new(99,[]),false)),"unrelated participant cannot replace partner offer");
        Check(tradeState.Apply(new TradeCompleted(offers.First,offers.Second)) && tradeState.Completed && !tradeState.Active,"only completion event records completed exchange");
        tradeState.Clear();Check(!tradeState.Completed && tradeState.Participants is null,"scene reset discards old trade state");
        tradeState.Apply(WorldTrade.Parse(tradeOpen));
        Check(tradeState.Apply(WorldTrade.Parse([46,236,2])) && tradeState.OwnAgreement==1 && tradeState.PartnerAgreement==0,"own acknowledgement does not imply partner agreement");
        Check(tradeState.Apply(WorldTrade.Parse([22,236,..EoWire.Number(43,2),2])) && tradeState.PartnerAgreement==1,"partner agreement remains distinct from own acknowledgement");
        Reject(()=>WorldTrade.Parse([46,236,4]),"unknown own agreement rejected");
        Reject(()=>WorldTrade.Parse([1,236,139,..EoWire.Number(43,2),65,255]),"invitation rejects embedded separators");
        Check(worldState.Apply(tradeOpen) && worldState.Trade.Active,"world routes trade snapshots into confirmed state");
        worldState.Apply([46,236,4]);
        Check(worldState.TradeUnsupported && worldState.Trade.OwnAgreement==0,"invalid trade event preserves confirmed state");
        byte[] TradeCommand(Func<RechargedSession,byte[]> command)
        {
            var client=new RechargedSession(Reply(ProtocolDialect.Recharged,1),challenge, RechargedWireVersion.Legacy0457);
            var body=RechargedSession.Transform(command(client).AsSpan(2),oldKey,false);
            return [..body[..2],..body[3..]]; // Sequence belongs to the shared session encoder.
        }
        Check(TradeCommand(c=>c.RequestTrade(43)).SequenceEqual((byte[])[1,236,139,..EoWire.Number(43,2)]),"trade request golden payload");
        Check(TradeCommand(c=>c.AcceptTrade(43)).SequenceEqual((byte[])[3,236,1,..EoWire.Number(43,2)]),"trade acceptance golden payload");
        Check(TradeCommand(c=>c.AgreeTrade(2)).SequenceEqual((byte[])[22,236,3]),"trade second confirmation golden payload");
        Check(TradeCommand(c=>c.CancelTrade()).SequenceEqual((byte[])[37,236,1]),"trade cancel golden payload");
        Check(TradeCommand(c=>c.OfferTrade(descriptor,5)).SequenceEqual((byte[])[17,236,..descriptor.ToArray(),..EoWire.Number(5,4)]),"trade offers preserve all ten identity bytes");
        Check(TradeCommand(c=>c.RemoveTradeOffer(descriptor)).SequenceEqual((byte[])[27,236,..descriptor.ToArray()]),"trade removal matches exact item identity");
        Reject(()=>session.AgreeTrade(3),"unsupported outgoing agreement rejected");
        Reject(()=>session.OfferTrade(descriptor,0),"zero item offer rejected");


        var picking=new WorldPicking();picking.Reset(32,24);
        picking.Set(8,6,42);picking.Set(9,6,51);
        Check(picking.ActorAt(8.9,6.9)==42 && picking.ActorAt(9,6)==51,"picking follows displayed pixel identity");
        picking.Set(8,6,0);Check(picking.ActorAt(8,6)==0,"foreground scenery removes obscured actor target");
        Check(picking.ActorAt(-.1,6)==0 && picking.ActorAt(double.NaN,0)==0 && picking.ActorAt(32,0)==0,"offscreen picking never clamps to an actor");
        picking.Reset(32,24);Check(picking.ActorAt(9,6)==0,"reused frame clears stale actor targets");



        // Current dialogue tokens and text stay separate from local reward state.
        byte[] QuestText(string value)=>System.Text.Encoding.Latin1.GetBytes(value);
        byte[] dialogPacket=[50,57,2,..EoWire.Number(2,2),..EoWire.Number(7,2),..EoWire.Number(3,2),..EoWire.Number(123,2),..EoWire.Number(9,2),255,
            ..EoWire.Number(7,2),..QuestText("Gnoll Chronicles"),255,
            ..EoWire.Number(1,2),..QuestText("Can you help?"),255,
            ..EoWire.Number(2,2),..EoWire.Number(1,2),..QuestText("I will help."),255];
        var questStateNotice=new RechargedWorldState(1);
        Check(questStateNotice.Apply([16,57,..EoWire.Number(7,2)]) && questStateNotice.LastQuestStateUpdate==7,"server quest state notice records quest identity");
        Check(questStateNotice.Inventory is null && questStateNotice.Experience is null,"quest state notice does not fabricate item or experience rewards");
        Check(questStateNotice.Apply([16,57,1]) && questStateNotice.LastQuestStateUpdate==7 && questStateNotice.QuestNotificationIssue is not null,"truncated quest state notice is contained and preserves prior state");
        var questDialog=WorldQuestDialog.Parse(dialogPacket);
        Check(questDialog.Pages.Single()=="Can you help?" && questDialog.Choices.Single().Id==1,"dialogue distinguishes speech and actionable choices");
        Check(questDialog.SessionId==123 && questDialog.ContextId==9 && questDialog.QuestId==7,"dialogue preserves server reply tokens");
        Check(WorldQuestDialog.Parse(dialogPacket[..^1]).Choices.Single().Text=="I will help.","final dialogue record may omit FF like the official splitter");
        Reject(()=>WorldQuestDialog.Parse(dialogPacket[..12]),"truncated dialogue header is rejected");
        Reject(()=>WorldQuestDialog.Parse([..dialogPacket,4,254,65,255]),"unknown dialogue entry type is rejected");
        var talkSession=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123, RechargedWireVersion.Legacy0457);
        var talkBody=RechargedSession.Transform(talkSession.TalkToNpc(5).AsSpan(2),9,false);
        Check(talkBody[0]==35 && talkBody[1]==57 && EoWire.Number(talkBody.AsSpan(3,2))==5 && EoWire.Number(talkBody.AsSpan(5,2))==0,"NPC request uses instance identity without movement coordinates");
        var replyBody=RechargedSession.Transform(talkSession.ReplyToQuest(questDialog,1).AsSpan(2),9,false);
        Check(replyBody.AsSpan(3).SequenceEqual((byte[])[..EoWire.Number(123,2),..EoWire.Number(9,2),..EoWire.Number(3,2),..EoWire.Number(2,2),..EoWire.Number(7,2),3,2]),"quest choice echoes current dialogue tokens in official order");
        try {talkSession.ReplyToQuest(questDialog,42);throw new Exception("unoffered quest choice accepted");} catch(ArgumentOutOfRangeException){passed++;}
        var sharedReplyDialog=WorldQuestDialog.Parse([..dialogPacket,..EoWire.Number(2,2),..EoWire.Number(1,2),..QuestText("Another way to help."),255]);
        Check(sharedReplyDialog.Choices.Count==2 && sharedReplyDialog.Choices.All(c=>c.Id==1)
            && sharedReplyDialog.Choices[1].Text=="Another way to help.","distinct dialogue labels may share a server reply ID");
        Check(RechargedSession.Transform(talkSession.ReplyToQuest(sharedReplyDialog,1).AsSpan(2),9,false)[^1]==2,"shared-ID choices echo the offered ID without renumbering");
        Reject(()=>WorldQuestDialog.Parse([..dialogPacket,..EoWire.Number(2,2),..EoWire.Number(253,2),..QuestText("Invalid reply"),255]),"quest choices must fit the outgoing protocol field");
        var npcPicking=new WorldPicking();npcPicking.Reset(10,10);npcPicking.Set(3,4,WorldPicking.NpcTarget(12));
        Check(npcPicking.NpcAt(3,4)==12 && npcPicking.ActorAt(3,4)==0 && npcPicking.DoorAt(3,4)==null,"NPC hit identity is separate from players and doors");
        npcPicking.Set(3,4,WorldPicking.NpcTarget(0));
        Check(npcPicking.NpcAt(3,4)==0 && npcPicking.NpcAt(0,0) is null,"opaque NPC zero differs from empty pixels");
        npcPicking.Set(3,4,WorldPicking.NpcTarget(12));

        // Inventory replacements must not be treated as additive pickup rewards.
        byte[] stackA=[..EoWire.Number(20,2),..Enumerable.Repeat((byte)1,8)];
        byte[] stackB=(byte[])stackA.Clone();stackB[9]=2;
        byte[] goldIdentity=[..EoWire.Number(1,2),..Enumerable.Repeat((byte)1,8)];
        byte[] BagAmount(byte[] identity,int amount,int weight)=>[30,100,..identity,..EoWire.Number(amount,4),..EoWire.Number(weight,2)];
        var bagWorld=new RechargedWorldState(42);
        byte[] bagSnapshot=[241,226,11,254,71,254,..stackA,..EoWire.Number(5,4),..stackB,..EoWire.Number(2,4),..goldIdentity,..EoWire.Number(10,4)];
        bagWorld.Apply(bagSnapshot);
        var priorBag=bagWorld.Inventory!;
        bagWorld.Apply(BagAmount(stackA,3,8));
        Check(bagWorld.Inventory!.Entries[0].Amount==3 && bagWorld.Inventory.Entries[1].Amount==2,"absolute quantity update changes only the exact item variant");
        Check(bagWorld.Inventory.Weight==8 && bagWorld.Inventory.Capacity==70 && priorBag.Entries[0].Amount==5,"quantity and weight replace atomically without mutating prior snapshot");
        bagWorld.Apply(BagAmount(stackA,3,8));
        Check(bagWorld.Inventory.Entries[0].Amount==3,"repeated absolute quantity update is idempotent");
        bagWorld.Apply(BagAmount(stackA,0,5));
        Check(bagWorld.Inventory.Entries.Count==2 && bagWorld.Inventory.Entries[0].Descriptor==ItemDescriptor.Parse(stackB),"zero removes the exhausted variant only");
        bagWorld.Apply(BagAmount(stackA,0,5));
        Check(!bagWorld.InventoryUnsupported && bagWorld.Inventory.Entries.Count==2,"repeated exhausted-stack update is harmless");
        bagWorld.Apply(BagAmount(goldIdentity,0,5));
        Check(bagWorld.Inventory.Entries.Single(e=>e.ItemId==1).Amount==0,"zero gold balance remains represented like the desktop client");
        var beforeMalformed=bagWorld.Inventory;
        Check(bagWorld.Apply(BagAmount(stackB,1,4)[..^1]) && bagWorld.InventoryUnsupported && bagWorld.InventoryIssue is not null,"truncated quantity update contained and mutations blocked");
        Check(ReferenceEquals(beforeMalformed,bagWorld.Inventory),"malformed quantity update preserves inventory and weight");
        bagWorld.Apply(BagAmount(stackA,7,15));
        Check(bagWorld.InventoryUnsupported && ReferenceEquals(beforeMalformed,bagWorld.Inventory),"unknown positive stack requires snapshot instead of fabricating inventory");
        bagWorld.Apply(bagSnapshot);
        Check(!bagWorld.InventoryUnsupported && bagWorld.Inventory!.Entries[0].Amount==5,"complete snapshot recovers unsupported inventory state");
        Reject(()=>WorldInventory.Parse([..bagSnapshot,..stackA,..EoWire.Number(1,4)]),"duplicate exact inventory identity rejected");
        Check(WorldInventory.Parse([241,226,1,254,71,254,..goldIdentity,..EoWire.Number(0,4)]).Entries.Single().Amount==0,"snapshot supports exhausted gold balance");
        var noBagWorld=new RechargedWorldState(42);noBagWorld.Apply(BagAmount(stackA,3,8));
        Check(noBagWorld.InventoryUnsupported && noBagWorld.Inventory is null,"quantity update alone cannot construct an incomplete bag");

        // Gathering uses current-client resource/challenge messages, never predicted loot.
        byte[] woodDescriptor=[..EoWire.Number(20,2),..Enumerable.Repeat((byte)1,8)];
        byte[] harvestPacket=[42,237,..woodDescriptor,1,..EoWire.Number(12,2),..EoWire.Number(70,2)];
        var harvested=WorldHarvestReward.Parse(harvestPacket);
        Check(harvested.ResourceId==0 && harvested.Weight==12,"gather reward preserves zero-based resource identity and weight");
        Reject(()=>WorldHarvestReward.Parse(harvestPacket[..^1]),"truncated gathering reward rejected");
        var harvestWorld=new RechargedWorldState(42);
        var resourceReceipts=new List<WorldResourceReceipt>();harvestWorld.ResourceReceived+=resourceReceipts.Add;
        harvestWorld.Apply([241,226,..EoWire.Number(10,2),..EoWire.Number(70,2),..woodDescriptor,..EoWire.Number(2,4)]);
        harvestWorld.Apply(harvestPacket);
        Check(harvestWorld.Inventory!.Entries.Single().Amount==3 && harvestWorld.Inventory.Weight==12,"gather confirmation awards exactly one item");
        Check(harvestWorld.ResourceAmount(9) is null,"resource absence before snapshot stays unknown");
        harvestWorld.Apply([13,237,..EoWire.Number(0,2),1,4,255,2,1,255]);
        Check(harvestWorld.ResourceAmount(9) is null,"sparse snapshot omission does not fabricate an explicit zero");
        Check(harvestWorld.ResourceAmounts[0]==3 && harvestWorld.ResourceAmounts[1]==0,"resource snapshot preserves available and depleted nodes");
        harvestWorld.Apply([14,237,1,3]);
        Check(harvestWorld.ResourceAmounts[0]==2,"resource update replaces remaining amount");
        Check(!harvestWorld.Apply([14,237,1,1,2]) && harvestWorld.ResourceAmounts[0]==2 && harvestWorld.UnsupportedResourceUpdate is {Action:14,Length:5},"unsupported resource batch preserves values without dropping world session");
        harvestWorld.Apply([22,237,1,2,255]);
        Check(harvestWorld.ResourceAmounts[0]==1,"single resource update tolerates suffix without inventing another resource");
        Check(harvestWorld.ResourceAmounts[1]==0,"resource update preserves unrelated nodes");
        harvestWorld.Apply([13,237,..EoWire.Number(99,2)]);
        Check(harvestWorld.ResourceAmount(0)==1 && harvestWorld.ResourceAmount(9) is null,"unrelated snapshot preserves explicit counts and unknown omissions");
        harvestWorld.Apply([13,237,..EoWire.Number(0,2)]);
        Check(harvestWorld.ResourceAmount(0)==1,"same-map sparse snapshot preserves amounts from prior updates");
        harvestWorld.Apply([14,237,1,2]);
        Check(harvestWorld.ResourceAmount(0)==1 && harvestWorld.ResourceAmount(9) is null,"resource update changes one node without inventing amounts for others");
        var harvestBag=harvestWorld.Inventory;
        Check(harvestWorld.Apply(harvestPacket[..^1]) && harvestWorld.InventoryUnsupported && harvestWorld.GatheringIssue is not null,"malformed reward is contained before any mutation");
        Check(ReferenceEquals(harvestBag,harvestWorld.Inventory),"malformed gather preserves bag");
        Check(resourceReceipts.Count==6 && resourceReceipts[0].HarvestResourceId==0,"receipts include confirmed reward and valid resource packets only");
        Check(resourceReceipts[1] is {Action:13,MapId:0} && resourceReceipts[1].Amounts[0]==3,"snapshot receipt retains node counts");
        Check(resourceReceipts.Zip(resourceReceipts.Skip(1)).All(pair=>pair.First.ReceivedMilliseconds<=pair.Second.ReceivedMilliseconds),"resource receipt timestamps preserve arrival order");
        harvestWorld.Apply([22,237,1,2]);
        Check(resourceReceipts.Count==7 && resourceReceipts[^1].Amounts[0]==1,"identical-count packets are timestamped too, without fabricating a change");
        var gatherActor=new WorldActor(42,"Preview",4,5,0,0,0,0,0,10,10,[]);
        var gather=new WorldHarvest();gather.Begin(0,gatherActor,1,100);
        Check(!gather.AwaitingChallengeReply,"initial gathering permits explicit further tool swings");
        Check(gather.TakeDue(gatherActor,1,1099)==null,"gather waits initial delay");
        Check(gather.TakeDue(gatherActor,1,1100)==(0,0),"gather sends initial zero challenge once");
        Check(gather.TakeDue(gatherActor,1,1101)==null,"gather does not resend while awaiting response");
        gather.Apply([21,237,..EoWire.Number(123,4),1],1200);
        Check(gather.AwaitingChallengeReply,"received challenge distinguishes the reply phase from initial tool input");
        Check(gather.TakeDue(gatherActor,1,3199)==null && gather.TakeDue(gatherActor,1,3200)==(123,0),"server challenge echoed only after gathering delay");
        Check(gather.TakeDue(gatherActor,1,7200)==null && !gather.Pending,"gather times out without automatic retry");
        gather.Begin(0,gatherActor,1,0);
        Check(gather.TakeDue(gatherActor with {X=5},1,500)==null && !gather.Pending,"movement cancels gathering acknowledgement");
        gather.Begin(0,gatherActor,1,0);
        Check(gather.TakeDue(gatherActor,2,500)==null && !gather.Pending,"scene change cancels gathering");
        gather.Begin(0,gatherActor,1,0);gather.Apply([46,237],10);
        Check(!gather.AwaitingChallengeReply,"server cancellation clears challenge phase");
        Check(!gather.Pending,"server rejection cancels gathering");
        gather.Apply([21,237,..EoWire.Number(99,4),1],20);
        Check(!gather.Pending,"unsolicited challenge cannot restart cancelled gathering");
        gather.Begin(0,gatherActor,1,0);
        gather.Apply([21,237,..EoWire.Number(99,4),2],20);
        Check(gather.TakeDue(gatherActor,1,1000)==(0,0),"other-resource challenge cannot redirect an active attempt");
        Reject(()=>gather.Apply([21,237,1],1100),"truncated challenge rejected before changing pending state");
        Check(gather.Pending && gather.TakeDue(gatherActor,1,1100)==null,"malformed challenge does not resend an acknowledgement");
        Check(gather.TakeDue(gatherActor with {Hp=0},1,1200)==null && !gather.Pending,"death cancels gathering before its next acknowledgement");
        gather.Begin(0,gatherActor,1,0);
        Check(gather.TakeDue(gatherActor with {Direction=1},1,500)==null && !gather.Pending,"facing away cancels gathering");
        var woodRecord=Enumerable.Repeat((byte)1,78).ToArray();woodRecord[3]=11;woodRecord[4]=16;
        var woodCatalog=new ItemCatalog();woodCatalog.Append([..itemHeader,2,(byte)'W',..woodRecord]);
        var woodMap=new WorldMap("Wood",10,10,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray()) {Resources=[new(0,4,6,5),new(1,5,5,3)]};
        Check(woodMap.GatheringTarget(gatherActor with {Equipment=[0,0,0,1]},woodCatalog)==0,"axe targets wood resource immediately ahead");
        Check(woodMap.GatheringTarget(gatherActor,woodCatalog)==null,"no axe does not start gathering");
        Check(woodMap.GatheringTarget(gatherActor with {Equipment=[0,0,0,1],Direction=3},woodCatalog)==null,"axe does not treat mineral node as wood");

        var miningRecord=(byte[])woodRecord.Clone();miningRecord[4]=15;
        var miningCatalog=new ItemCatalog();miningCatalog.Append([..itemHeader,2,(byte)'P',..miningRecord]);
        Check(woodMap.GatheringTarget(gatherActor with {Equipment=[0,0,0,1],Direction=3},miningCatalog)==1,"pickaxe targets adjacent mineral using the shared gathering flow");
        Check(woodMap.GatheringTarget(gatherActor with {Equipment=[0,0,0,1]},miningCatalog)==null,"pickaxe cannot gather wood");
        var secondMineral=woodMap with {Resources=[new(0,5,5,4)]};
        Check(secondMineral.GatheringTarget(gatherActor with {Equipment=[0,0,0,1],Direction=3},miningCatalog)==0,"second official mineral kind preserves resource zero");
        var overlapping=woodMap with {Resources=[new(0,5,5,5),new(1,5,5,3)]};
        Check(overlapping.GatheringTarget(gatherActor with {Equipment=[0,0,0,1],Direction=3},miningCatalog)==1,"overlapping nodes retain tool-filtered selection beyond the first indexed resource");
        Check(!secondMineral.Resources[0].MatchesTool(new ItemAppearance(0,0,14)),"pickaxe subtype on a non-weapon item is not a gathering tool");
        Check(!new MapResource(0,4,6,1).MatchesTool(miningCatalog.Find(1)),"hand collection is not dispatched by tool attacks");

        return passed;
    }
}

sealed class FragmentedStream(byte[] bytes) : MemoryStream(bytes)
{
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        => base.ReadAsync(buffer[..Math.Min(1, buffer.Length)], cancellationToken);
}
