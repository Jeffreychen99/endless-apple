using System.Security.Cryptography;
namespace Endless.Apple.Protocol;

public sealed record CutsceneEvent(int Kind,int A=0,int B=0,int C=0,string Text="");

/// <summary>Current official ESS format (Mapprelude), not the classic quest format.</summary>
public sealed record WorldCutsceneScript(int Id,IReadOnlyList<CutsceneEvent> Events)
{
    public static WorldCutsceneScript Parse(int id,byte[] data)
    {
        if(id is <1 or >999 || data.Length is <18 or >262144 || !data.AsSpan(0,3).SequenceEqual("ESS"u8))
            throw new InvalidDataException("Invalid scene script.");
        // Shipped scene48 ends with an operand-free unknown237. The current
        // loader70d472..70d4b3 and timeline fall through without acting on it.
        // Restrict that compatibility to this exact asset, not arbitrary scripts.
        var official48=id==48 && SHA256.HashData(data).AsSpan().SequenceEqual(Convert.FromHexString("c99a5c8bee8dfeb9c8e9725bcb7c8fa64bbe7b1120a2ccef4d8954cb8b2a9c45"));
        var count=EoWire.Number(data.AsSpan(7,2));
        var start=18+EoWire.Number(data.AsSpan(17,1));
        if(count is <1 or >2000 || start>data.Length)throw new InvalidDataException("Invalid scene header.");
        var body=data[start..];
        for(var i=1;i+1<body.Length;i+=2)(body[i],body[i+1])=(body[i+1],body[i]);
        if(body.Sum(b=>(int)unchecked((sbyte)b))!=EoWire.Number(data.AsSpan(13,4)))throw new InvalidDataException("Scene checksum mismatch.");
        var offset=0;
        int Read(int width=1)
        {
            if(offset+width>body.Length)throw new InvalidDataException("Truncated scene event.");
            // ESS reader 0x70d95c stops at FE even with non-padding bytes after it.
            // Packet numbers remain strict; this permissive rule is local to script files.
            var value=0;var place=1;
            for(var i=0;i<width;i++)
            {
                var b=body[offset+i];if(b==254)break;
                if(b is 0 or 255)throw new InvalidDataException("Invalid scene number.");
                value+=(b-1)*place;place*=253;
            }
            offset+=width;return value;
        }
        string Text()
        {
            var length=Read(2);
            if(length>4096 || offset+length>body.Length)throw new InvalidDataException("Invalid scene text.");
            var chars=new char[length];
            const string high="€\u0081‚ƒ„…†‡ˆ‰Š‹Œ\u008dŽ\u008f\u0090‘’“”•–—˜™š›œ\u009džŸ";
            for(var i=0;i<length;i++)
            {
                var b=unchecked((byte)(body[offset++]+(i%2==0?2:1)));
                chars[i]=b is >=128 and <=159?high[b-128]:(char)b;
            }
            return new string(chars);
        }
        var events=new List<CutsceneEvent>();
        for(var i=0;i<count;i++)
        {
            var kind=Read();
            events.Add(kind switch
            {
                0 or 33 or 101 => new(kind),
                1 or 3 or 4 or 5 or 16 or 21 or 88 or 89 => new(kind,Read(2)),
                2 or 9 or 20 or 22 or 25 => new(kind,Read(2),Read(),Read()),
                10 or 91 or 92 => new(kind,Read(2),Text:Text()),
                11 or 12 or 13 or 14 or 15 or 34 or 35 => new(kind,Read(2),Read()),
                81 or 82 => new(kind,Read(),Read()),
                31 => new(kind,Read()),
                32 => new(kind,Read(),Read(),Read()),
                237 when official48 && i==count-1 && offset==body.Length => new(kind),
                _ => throw new InvalidDataException("Unsupported scene event.")
            });
        }
        if(offset!=body.Length)throw new InvalidDataException("Trailing scene data.");
        return new(id,events.AsReadOnly());
    }
}

public sealed record WorldSceneEffect(int EffectId,int X,int Y,long StartedMilliseconds)
{
    public int? FootprintDirection {get;init;}
    public int FootprintKind {get;init;}
    public int TrackStyle {get;init;}
    public WorldTerrainPress? TerrainPress {get;init;}
    public const int FootprintLifetimeMilliseconds=50000;
    internal const int FootprintFadeStartMilliseconds=40500,FootprintFadeEndMilliseconds=45500;
    public int FootprintOpacity(long now)
    {
        var age=now-StartedMilliseconds;
        if(FootprintDirection is null || age is <0 or >=FootprintLifetimeMilliseconds)return 0;
        return FootprintKind switch
        {
            1=>age>=FootprintFadeEndMilliseconds?12:age>=FootprintFadeStartMilliseconds?30:50,
            2=>200,
            _=>0
        };
    }
}

public sealed record WorldTerrainPress(long ChangedMilliseconds,bool Held,int ReleasedFrame=0)
{
    public int FrameAt(long now)=>Held?(int)Math.Clamp(now/500-ChangedMilliseconds/500,0,3)
        :(int)Math.Max(0,ReleasedFrame-Math.Max(0,now/4000-ChangedMilliseconds/4000));
    public long? NextChange(long now)=>Held
        ?FrameAt(now)<3?(now/500+1)*500:null
        :FrameAt(now)>0?(now/4000+1)*4000:null;
}

public sealed record CutscenePresentation(int Id,string Status,string Caption,int? SpeakerDefinition,
    WorldNpc[] Npcs,int[] HiddenDefinitions,(int X,int Y)? Camera,int Light,bool Playing)
{
    public WorldSpeech? Speech {get;init;}
    public string? Narration {get;init;}
    public WorldGroundItem[] Items {get;init;}=[];
    public WorldSceneEffect[] Effects {get;init;}=[];
    public SceneScreenShake? Shake {get;init;}
    public SceneScreenDistortion? Distortion {get;init;}
    public (int Bright,int Ambient)? LightRange {get;init;}
}

/// <summary>Presentation-only actors. Never rewrites authoritative NPC/player coordinates.</summary>
public sealed class WorldCutscene
{
    private readonly WorldCutsceneScript script;
    private readonly Func<int,int?> definition;
    private readonly Dictionary<int,WorldNpc> actors=[];
    private readonly HashSet<int> hidden=[];
    private readonly Queue<int> sounds=[];
    private readonly Queue<int> clientSounds=[];
    private readonly Queue<WorldSoundCue> effectSounds=[];
    private readonly List<WorldSceneEffect> effects=[];
    private readonly Func<int,int?>? effectSound;
    private readonly Action<int,int>? setSwitch;
    private readonly Action<int,bool>? setAmbientGroup;
    private readonly Action<WorldNpc>? playNpcAttack;
    private readonly Action<string>? showWarning;
    private readonly List<WorldNpc> pendingNpcAttacks=[];
    private readonly List<WorldGroundItem> items=[];
    private readonly Func<int,int?>? sceneNpcInstance;
    private readonly Action<WorldNpc>? retainSceneNpc;
    private readonly Action<int>? removeSceneNpc;
    private int sceneNpcSequence=1;
    private int index;
    private long due;
    private bool deferred,finished,acknowledged,refreshRequested;
    private string caption="";
    private string? narration;
    private long narrationExpires;
    private WorldSpeech? speech;
    private int? speaker;
    private (int,int)? camera;
    private int light=100;
    private (int Bright,int Ambient)? lightRange;
    private SceneScreenShake? shake;
    private SceneScreenDistortion? distortion;
    public int Id=>script.Id;
    public bool Playing=>!finished;
    internal bool AwaitingReadiness=>deferred;
    public WorldCutscene(WorldCutsceneScript script,Func<int,int?> definition,bool deferred,long now,Func<int,int?>? effectSound=null,Action<int,int>? setSwitch=null,Action<int,bool>? setAmbientGroup=null,Action<WorldNpc>? playNpcAttack=null,Action<string>? showWarning=null,Func<int,int?>? sceneNpcInstance=null,Action<WorldNpc>? retainSceneNpc=null,Action<int>? removeSceneNpc=null)
    {this.sceneNpcInstance=sceneNpcInstance;this.retainSceneNpc=retainSceneNpc;this.removeSceneNpc=removeSceneNpc;this.script=script;this.definition=definition;this.deferred=deferred;due=now;this.effectSound=effectSound;this.setSwitch=setSwitch;this.setAmbientGroup=setAmbientGroup;this.playNpcAttack=playNpcAttack;this.showWarning=showWarning;}
    public void Ready(long now){if(deferred){deferred=false;due=now;}}
    public CutscenePresentation Snapshot()=>new(Id,deferred?"Loading scene…":finished?"Scene ended":"Scene in progress",caption,speaker,actors.Values.ToArray(),hidden.ToArray(),camera,light,!finished){Speech=speech,Narration=narration,Items=items.ToArray(),Effects=effects.ToArray(),Shake=shake,Distortion=distortion,LightRange=lightRange};
    public int? TakeCompletion(){if(!finished || acknowledged || deferred)return null;acknowledged=true;return Id;}
    internal bool TakeRefresh()
    {
        var requested=refreshRequested;
        refreshRequested=false;
        return requested;
    }
    public int[] TakeSounds()=>QueueSnapshot.Drain(sounds);
    public int[] TakeClientSounds()=>QueueSnapshot.Drain(clientSounds);
    public int[] TakeEffectSounds()=>TakeEffectSoundCues().Select(cue=>cue.Id).ToArray();
    public WorldSoundCue[] TakeEffectSoundCues()=>QueueSnapshot.Drain(effectSounds);
    public void Stop()=>Finish(true);
    private void Finish(bool discardSounds)
    {RetainSceneNpcs();finished=true;caption="";speaker=null;speech=null;light=100;lightRange=null;shake=null;distortion=null;camera=null;actors.Clear();hidden.Clear();items.Clear();effects.Clear();pendingNpcAttacks.Clear();if(discardSounds){narration=null;refreshRequested=false;sounds.Clear();clientSounds.Clear();effectSounds.Clear();}}
    private void RetainSceneNpcs()
    {
        if(retainSceneNpc is null)return;
        foreach(var npc in actors.Values)if(npc.MapLocal)retainSceneNpc(npc);
    }
    public bool Advance(long now,IReadOnlyCollection<WorldNpc> npcs,WorldActor? player)
    {
        var changed=AdvanceCore(now,npcs,player);if(changed)RetainSceneNpcs();return changed;
    }
    private bool AdvanceCore(long now,IReadOnlyCollection<WorldNpc> npcs,WorldActor? player)
    {
        var narrationExpired=narration is not null && now>=narrationExpires;
        if(narrationExpired)narration=null;
        if(finished || deferred)return narrationExpired;
        var attackSoundReady=PlayNpcAttackCues(now);
        if(now<due)return attackSoundReady || narrationExpired;
        // Do not skip dialogue after suspension or a slow frame. Each wait begins at presentation time.
        while(index<script.Events.Count)
        {
            var e=script.Events[index++];
            if(e.Kind==1){due=now+(long)e.A*400;return true;}
            if(e.Kind==101){refreshRequested=true;continue;}
            // Scene 67 includes two-byte controls 88/89. Preserve timing and
            // alignment without interpreting their operands as NPC references.
            if(e.Kind is 88 or 89)continue;
            if(e.Kind is 91 or 92 && showWarning is not null)
            {
                var text=WorldQuestText.ForCharacter(e.Text,player?.Name,player?.Gender);
                if(e.Kind==92)showWarning(text);
                else
                {
                    narration=text;
                    narrationExpires=RechargedWorldState.ActorTickDeadline(now,((long)e.A+1)*RechargedWorldState.ActorTickMilliseconds);
                }
                continue;
            }
            // Current70c48f..70c4af ->42f680 ->425fa0 selects sfx/custom.
            // Invalid/absent files are presentation omissions, never game mutations.
            if(e.Kind==21)
            {if(e.A is >=1 and <=999 && sounds.Count+clientSounds.Count+effectSounds.Count<32)sounds.Enqueue(e.A);continue;}
            // Current70c4b7..70c4e8 ->45a6e8: descriptor from itemA, amount1,
            // X/Y from B/C, local visual identity70001 (never a server pickup).
            // Local visual props share the bounded ground-item appearance adapter.
            if(e.Kind==25)
            {
                if(e.A is >=1 and <=64008 && e.B is >=0 and <250 && e.C is >=0 and <250 && items.Count<64)
                {items.Add(new(70001,e.A,1,e.B,e.C){AppearedMilliseconds=now});if(sounds.Count+clientSounds.Count+effectSounds.Count<32)clientSounds.Enqueue(91);}
                continue;
            }
            // Current70c533..70c559: effectA at tileB/C. These visuals never
            // mutate actor health, ground items, inventory or quest progress.
            if(e.Kind==20)
            {
                if(e.A is >=1 and <=64008 && e.B is >=0 and <250 && e.C is >=0 and <250 && effects.Count<64)
                {
                    effects.Add(new(e.A,e.B,e.C,now));
                    if(effectSound?.Invoke(e.A) is int sound && sound is >=1 and <=999 && sounds.Count+clientSounds.Count+effectSounds.Count<32)effectSounds.Enqueue(new(sound,player is {} listener?WorldSoundCue.DistanceGain(e.B,e.C,listener.X,listener.Y):1));
                }
                continue;
            }
            if(e.Kind==34){setAmbientGroup?.Invoke(e.A,e.B!=0);continue;}
            if(e.Kind==35){setSwitch?.Invoke(e.A,e.B);continue;}
            var id=definition(e.A);
            WorldNpc? npc=id is {} d && !hidden.Contains(d) ? actors.GetValueOrDefault(d) ?? npcs.FirstOrDefault(n=>n.DefinitionId==d) : null;
            if(e.Kind is 2 or 9 && id is {} placed)
            {
                if(e.Kind==2 && npc is not null && !hidden.Contains(placed))continue;
                actors[placed]=(npc ?? new WorldNpc(sceneNpcInstance?.Invoke(placed)??60100+sceneNpcSequence++,placed,e.B,e.C,0){MapLocal=true}) with {X=e.B,Y=e.C};hidden.Remove(placed);
            }
            else if(e.Kind==3 && id is {} removed){if(npc is {MapLocal:true})removeSceneNpc?.Invoke(npc.Id);actors.Remove(removed);hidden.Add(removed);}
            else if(e.Kind==4 && npc is not null)actors[npc.DefinitionId]=npc;
            else if(e.Kind==5 && id is {} released){actors.Remove(released);hidden.Remove(released);}
            else if(e.Kind is 11 or 12 or 13 or 16 && npc is not null)
            {
                var direction=e.B;
                if(e.Kind==16 && player is not null)
                {var dx=player.X-npc.X;var dy=player.Y-npc.Y;direction=Math.Abs(dx)>Math.Abs(dy)?dx>0?3:1:dy>0?0:2;}
                if(direction is <0 or >3)continue;
                actors[npc.DefinitionId]=e.Kind switch
                {
                    11=>npc with {X=npc.X+(direction==3?1:direction==1?-1:0),Y=npc.Y+(direction==0?1:direction==2?-1:0),Direction=direction},
                    13=>npc with {Direction=direction,AttackStartedMilliseconds=now,DesktopAttackTiming=playNpcAttack is not null},
                    _=>npc with {Direction=direction}
                };
                if(e.Kind==13 && playNpcAttack is not null)
                {
                    pendingNpcAttacks.RemoveAll(attack=>attack.DefinitionId==npc.DefinitionId);
                    pendingNpcAttacks.Add(actors[npc.DefinitionId]);
                }
            }
            // Current70cb84..70cbe8 ->6386a4: special pose, not an attack.
            //14 passes-1(clamped2 ticks);15 passes10000, holding through the scene.
            else if(e.Kind is 14 or 15 && npc is not null)
                actors[npc.DefinitionId]=npc with
                {
                    Direction=e.B is >=0 and <=3?e.B:npc.Direction,
                    ScenePose=new(now,e.Kind==14?2:10000)
                };
            else if(e.Kind is 10 or 91 or 92)
            {
                caption=e.Text.Replace("%NAME%",player?.Name??"",StringComparison.OrdinalIgnoreCase);speaker=e.Kind==10?id:null;
                speech=speaker is not null?new WorldSpeech(caption,now):null;
            }
            else if(e.Kind==22)camera=e.A==0?null:(e.B,e.C);
            else if(e.Kind==32){light=Math.Clamp(e.C,0,100);lightRange=e.A is >=0 and <=250 && e.B is >=0 and <=250?(e.A,e.B):null;}
            else if(e.Kind==33){light=100;lightRange=null;}
            else if(e.Kind is 81 or 82)
            {
                if(e.Kind==81)shake=new(Math.Clamp(e.A,1,4),Math.Clamp(e.B,5,50),now);
                else distortion=new(Math.Clamp(e.A,1,4),Math.Clamp(e.B,5,50),now);
                // Current70c437/70c463 enable audio in45980c/4598ec:
                // intensity1..4 selects client71..74; kind82 selects client103.
                if(sounds.Count+clientSounds.Count+effectSounds.Count<32)
                    clientSounds.Enqueue(e.Kind==81?70+Math.Clamp(e.A,1,4):103);
            }
            // The current dispatch also ignores the shipped 0, 31 and 237 records.
        }
        Finish(false);return true;
    }
    private bool PlayNpcAttackCues(long now)
    {
        var played=false;
        for(var i=pendingNpcAttacks.Count-1;i>=0;i--)
        {
            var attack=pendingNpcAttacks[i];
            var started=attack.AttackStartedMilliseconds!.Value;
            if(now<RechargedWorldState.ActorTickDeadline(started,2*RechargedWorldState.ActorTickMilliseconds))continue;
            pendingNpcAttacks.RemoveAt(i);
            if(attack.AttackPhase(now)!=1 || !actors.TryGetValue(attack.DefinitionId,out var npc) ||
                npc.AttackStartedMilliseconds!=started)continue;
            playNpcAttack?.Invoke(npc);
            played=true;
        }
        return played;
    }
    public static WorldNpc[] PresentNpcs(IReadOnlyCollection<WorldNpc> source,CutscenePresentation? scene)
    {
        if(scene is null)return source.ToArray();
        var replaced=scene.Npcs.Select(n=>n.DefinitionId).Concat(scene.HiddenDefinitions).ToHashSet();
        return source.Where(n=>!replaced.Contains(n.DefinitionId)).Concat(scene.Npcs).ToArray();
    }
}
