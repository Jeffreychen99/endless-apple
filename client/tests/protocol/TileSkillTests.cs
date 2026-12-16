using Endless.Apple.Protocol;
using Endless.Apple.World;
using System.Threading.Channels;

internal static class TileSkillTests
{
    private static byte[] N(int n,int width)=>EoWire.Number(n,width);
    private static RechargedSession Session()=>new([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
    private static byte[] Actor(int x=0,int hp=100)
    {var row=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(row,0);N(x,1).CopyTo(row,2);N(hp,3).CopyTo(row,18);N(100,3).CopyTo(row,21);return [13,224,.."Preview"u8.ToArray(),255,..row,255];}
    private static byte[] Roster(int cooldown=0)=>[241,103,..N(224,2),..N(cooldown,2)];
    public static async Task<int> RunAsync(string? root)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Tile skill: "+why);checks++;}
        if(root is not null)
        {
            var catalog=SkillCatalog.Load(root);
            Check(catalog.Find(224) is {Name:"Boulders",Category:6,Use.Mode:WorldSkillUseMode.Coordinate,Use.PreparationMilliseconds:3000},"original Boulders prepares for thirty100ms ticks");
            Check(Enumerable.Range(1,catalog.Count).Count(id=>catalog.Find(id)?.Use?.Mode==WorldSkillUseMode.Coordinate)==8,"eight original coordinate-target definitions");
        }
        foreach(var (x,y) in new[]{(0,0),(0,249),(249,0),(249,249)})
        {
            var request=Session().UseTileSkill(224,x,y);var raw=RechargedSession.Transform(request.AsSpan(2),9,false);
            Check(raw.Length==7 && raw[0]==55 && raw[1]==80 && EoWire.Number(raw.AsSpan(3,2))==224 && EoWire.Number(raw.AsSpan(5,1))==x && EoWire.Number(raw.AsSpan(6,1))==y,"exact current skill-short/X-char/Y-char request");
        }
        foreach(var (id,x,y) in new[]{(0,0,0),(64009,0,0),(224,-1,0),(224,0,-1),(224,250,0),(224,0,250)})
        {try{Session().UseTileSkill(id,x,y);throw new Exception("Invalid coordinate skill accepted.");}catch(ArgumentOutOfRangeException){checks++;}}
        try{RechargedIdentifiers.Outgoing(251,100);throw new Exception("Coordinate action leaked into another family.");}catch(InvalidDataException){checks++;}
        try{Session().UseSkill(224,WorldSkillUseMode.Coordinate);throw new Exception("Untargeted route accepted coordinate skill.");}catch(ArgumentOutOfRangeException){checks++;}
        try{new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Legacy0457).UseTileSkill(224,5,6);throw new Exception("Current-only coordinate request leaked into the legacy dialect.");}catch(InvalidDataException){checks++;}
        foreach(var scenario in new[]{"instant","prepared","refresh","cancel","queued-bounds","preparing-bounds","move","damage","dead","roster","metadata","scene","refusal","failed-write"})checks+=await Run(scenario);
        return checks;
    }
    private static async Task<int> Run(string scenario)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception($"Tile skill {scenario}: {why}");checks++;}
        var bounds=true;WorldSkillUse? definition=new(WorldSkillUseMode.Coordinate,scenario=="instant"?0:200);
        var state=new RechargedWorldState(42){SkillUseDefinition=id=>id==224?definition:null,CanTargetSkillTile=(x,y)=>bounds && x>=0 && y>=0 && x<12 && y<12};
        using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(4));var session=Session();
        void Receive(byte[] body,int key){body=body.ToArray();var ids=RechargedIdentifiers.Outgoing(body[0],body[1]);body[0]=ids.Action;body[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));}
        Receive(Actor(),6);Receive([5,30,3,4,1,254,254,1,254,254,1,255],6);Receive(Roster(),20);
        var requested=false;var preparing=false;var done=false;var writes=0;var refreshes=0;var began=0L;
        peer.Written=data=>
        {
            var raw=RechargedSession.Transform(data.AsSpan(2),9,false);
            if(raw[0]==55 && raw[1]==80)
            {
                writes++;Check(raw.Length==7 && EoWire.Number(raw.AsSpan(3,2))==224 && EoWire.Number(raw.AsSpan(5,1))==5 && EoWire.Number(raw.AsSpan(6,1))==6,"only the explicitly reviewed static tile is serialized");
                Check(scenario=="instant" || Environment.TickCount64-began>=190,"prepared cast cannot dispatch early");
                Check(state.Player!.Hp==100 && state.Inventory is null && state.WorldEffects.Length==0,"casting predicts no health, costs, inventory or impact effects");
                if(scenario=="failed-write")throw new IOException("Synthetic interrupted coordinate cast.");
                if(scenario=="refusal")Receive([31,59,..N(6,1),..N(224,2)],20);
            }
            if(raw[0]==61 && raw[1]==16){refreshes++;Receive(Roster(scenario=="refusal"?0:12),20);}
        };
        try
        {
            await state.RunAsync(peer,session,new(1,21,0,0,164){SessionId=42},w=>
            {
                if(!requested && w.Entered && w.Skills is not null)
                {
                    requested=true;began=Environment.TickCount64;
                    Check(!w.RequestSkill(224) && w.ChooseSkillTile(224,12,0) is null && w.ChooseSkillTile(224,0,-1) is null,"no implicit or outside-map target");
                    var target=w.ChooseSkillTile(224,5,6)??throw new Exception("Missing tile target.");Check(w.CanUseTileSkill(224,target),"valid map tile receives scene-bound review");
                    Check(!w.RequestSkill(224,tile:target with {SceneRevision=target.SceneRevision+1}),"review from another scene cannot queue");
                    Check(w.RequestSkill(224,tile:target) && !w.RequestSkill(224,tile:target),"one explicit tile cast at a time");
                    if(scenario=="queued-bounds")bounds=false;return;
                }
                if(!preparing && w.PreparingSkill==224)
                {
                    preparing=true;Check(writes==0 && refreshes==0,"local preparation sends no premature skill/cooldown request");
                    if(scenario=="cancel")w.CancelUnsentSkillUse();
                    if(scenario=="preparing-bounds")bounds=false;
                    if(scenario=="move")w.Apply(Actor(1));
                    if(scenario=="damage")w.Apply(Actor(hp:50));
                    if(scenario=="dead")w.Apply(Actor(hp:0));
                    if(scenario=="refresh")w.Apply(Actor());
                    if(scenario=="roster")w.Apply(Roster());
                    if(scenario=="metadata")definition=new(WorldSkillUseMode.Self,0);
                    if(scenario=="scene")w.Apply([3,216,1]);
                }
                if(writes>0 && w.PendingSkillUse is null && !w.SkillsPending)
                {Check(writes==1 && refreshes==1,"one write and one cooldown refresh without replay");if(scenario=="refusal")Check(w.SkillUseStatus?.Contains("exhausted")==true,"matching refusal remains distinct from a cast outcome");done=true;stop.Cancel();}
            },stop.Token,tick:w=>
            {
                if(requested && scenario is "cancel" or "queued-bounds" or "preparing-bounds" or "move" or "damage" or "dead" or "roster" or "metadata" or "scene" && Environment.TickCount64-began>400)
                {Check(writes==0 && refreshes==0 && w.PendingSkillUse is null && w.PreparingSkill is null,"invalidated or canceled tile cannot send a delayed cast");done=true;stop.Cancel();}
            });
        }
        catch(OperationCanceledException)when(done){}
        catch(IOException)when(scenario=="failed-write"){Check(writes==1 && refreshes==0,"interrupted write is not replayed");done=true;}
        catch(OperationCanceledException){throw new Exception($"Tile cast timeout {scenario}: {state.SkillUseStatus}");}
        Check(done,"bounded synthetic tile-cast lifecycle");return checks;
    }
    private sealed class Peer:Stream
    {
        private readonly Channel<byte> input=Channel.CreateUnbounded<byte>();public Action<byte[]>? Written;
        public void Receive(byte[] data){foreach(var b in data)input.Writer.TryWrite(b);}
        public override async ValueTask<int> ReadAsync(Memory<byte> b,CancellationToken token=default){var value=await input.Reader.ReadAsync(token);b.Span[0]=value;return 1;}
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> b,CancellationToken token=default){token.ThrowIfCancellationRequested();Written?.Invoke(b.ToArray());return ValueTask.CompletedTask;}
        public override bool CanRead=>true;public override bool CanWrite=>true;public override bool CanSeek=>false;public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override int Read(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Write(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Flush(){}public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long n)=>throw new NotSupportedException();
    }
}
