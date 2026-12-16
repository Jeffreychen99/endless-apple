using Endless.Apple.Protocol;
using Endless.Apple.World;
using System.Threading.Channels;

internal static class AreaPartySkillTests
{
    private static byte[] N(int v,int w)=>EoWire.Number(v,w);
    private static byte[] Member(int key,int id,string name)=>[..N(key,2),..N(id,2),1,1,1,1,1,1,1,..System.Text.Encoding.ASCII.GetBytes(name)];
    private static byte[] Group(int peer=43)=>[16,225,..Member(0,42,"Preview"),255,..Member(2,peer,peer==43?"Friend":"Replacement"),255];
    private static byte[] Actor()
    {var row=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(row,0);N(100,3).CopyTo(row,18);N(100,3).CopyTo(row,21);return [13,224,.."Preview"u8.ToArray(),255,..row,255];}
    private static byte[] Roster(int id,int cooldown=0)=>[241,103,..N(id,2),..N(cooldown,2)];
    public static async Task<int> RunAsync(string? root)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Area/party skill: "+why);checks++;}
        foreach(var category in Enumerable.Range(0,253))
        {
            var data=new SkillAppearance("Fixture","","",1){Category=category,Preparation=20};
            var expected=category==1?WorldSkillUseMode.ActorDamage:category is >=2 and <=5?WorldSkillUseMode.Area:category==6?WorldSkillUseMode.Coordinate:category==7?WorldSkillUseMode.Party:category==9?WorldSkillUseMode.Self:category==8?(WorldSkillUseMode?)WorldSkillUseMode.Special:null;
            Check(data.Use?.Mode==expected && (expected is null || data.Use?.PreparationMilliseconds==2000),"verified metadata routes only");
        }
        foreach(var bad in new[]{-1,32768,64008})foreach(var category in new[]{2,5,7,8,9})
            Check(new SkillAppearance("Fixture","","",1){Category=category,Preparation=bad}.Use is null,"invalid signed preparation stays unavailable");
        if(root is not null)
        {
            var catalog=SkillCatalog.Load(root);
            Check(catalog.Find(133) is {Name:"Warcry",Use.Mode:WorldSkillUseMode.Area,Use.PreparationMilliseconds:0},"original nearby-allies area skill");
            Check(catalog.Find(287) is {Name:"Minor Groupheal",Use.Mode:WorldSkillUseMode.Party,Use.PreparationMilliseconds:0},"original group-heal activation");
            Check(Enumerable.Range(1,catalog.Count).Count(i=>catalog.Find(i)?.Use?.Mode==WorldSkillUseMode.Party)==6,"six original party skills");
            Check(catalog.Find(224)?.Use is {Mode:WorldSkillUseMode.Coordinate,PreparationMilliseconds:3000},"coordinate preparation remains a separate explicit-target route");
            Check(catalog.Find(571) is {Name:"Puppet",Use.Mode:WorldSkillUseMode.Special},"original category8 special route");
            Check(Enumerable.Range(1,catalog.Count).Count(i=>catalog.Find(i)?.Use?.Mode==WorldSkillUseMode.Special)==4,"four original special definitions");
        }
        foreach(var mode in new[]{WorldSkillUseMode.Area,WorldSkillUseMode.Party,WorldSkillUseMode.Special})
        foreach(var scenario in new[]{"success","prepared","no-group","own-absent","partial","muted","queued-change","prepared-change","rejoin","malformed","identical","route-change","refusal","failed-write"})
            checks+=await Run(mode,scenario);
        var session=Session();
        foreach(var id in new[]{0,64009})
        {try{session.UseSkill(id,WorldSkillUseMode.Party);throw new Exception("Invalid skill ID accepted");}catch(ArgumentOutOfRangeException){checks++;}}
        try{session.UseSkill(1,(WorldSkillUseMode)99);throw new Exception("Invalid route accepted");}catch(ArgumentOutOfRangeException){checks++;}
        return checks;
    }
    private static RechargedSession Session()=>new([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
    private static async Task<int> Run(WorldSkillUseMode route,string scenario)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception($"{route} {scenario}: {why}");checks++;}
        var id=route==WorldSkillUseMode.Area?133:route==WorldSkillUseMode.Party?287:571;var delay=scenario is "prepared" or "prepared-change" or "rejoin"?300:0;
        var definition=new WorldSkillUse(route,delay);var world=new RechargedWorldState(42){SkillUseDefinition=i=>i==id?definition:null};
        var session=Session();using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(4));
        void Receive(byte[] body,int key){var ids=RechargedIdentifiers.Outgoing(body[0],body[1]);body[0]=ids.Action;body[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));}
        Receive(Actor(),6);Receive(Group(),6);Receive([5,30,3,4,1,254,254,1,254,254,1,255],6);Receive(Roster(id),20);
        var requested=false;var preparing=false;var changed=false;var done=false;var writes=0;var refreshes=0;var began=0L;
        peer.Written=data=>
        {
            var body=RechargedSession.Transform(data.AsSpan(2),9,false);
            if(body[1]==80 && body[0] is 12 or 45 or 50 or 53)
            {
                writes++;Check(body[0]==(route==WorldSkillUseMode.Area?12:route==WorldSkillUseMode.Party?53:45),"exact separate current request route");
                Check(body.Length==5 && EoWire.Number(body.AsSpan(3,2))==id,"only selected owned skill short, no target fields");
                Check(Environment.TickCount64-began>=delay,"preparation is completed before sending");
                Check(world.Player!.Hp==100 && world.Player.AttackStartedMilliseconds is null && world.Inventory is null,"no guessed heal, damage, cost or attack pose");
                if(scenario=="failed-write")throw new IOException("Synthetic interrupted cast");
                if(scenario=="refusal")Receive([31,59,..N(6,1),..N(id,2)],20);
            }
            if(body[0]==61 && body[1]==16){refreshes++;Receive(Roster(id,scenario=="refusal"?0:12),20);}
        };
        void ChangeParty()
        {
            if(scenario=="malformed")world.Apply([16,225,1]);
            else if(scenario=="rejoin"){world.Apply([37,225]);world.Apply(Group());}
            else world.Apply(Group(scenario=="identical"?43:44));
        }
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
            {
                if(!requested && w.Entered && w.Skills is not null)
                {
                    if(scenario=="no-group")w.Apply([37,225]);
                    if(scenario=="own-absent")w.Apply([16,225,..Member(0,44,"Other"),255,..Member(2,43,"Friend"),255]);
                    if(scenario=="partial")w.Apply([16,225,..Member(0,42,"Preview"),255]);
                    if(scenario=="muted")w.Apply([31,200,..N(5,2),.."Moderator"u8.ToArray()]);
                    requested=true;began=Environment.TickCount64;
                    if(route==WorldSkillUseMode.Party && scenario is "no-group" or "own-absent" or "partial")
                    {Check(!w.CanUseSkill(id) && !w.RequestSkill(id),"confirmed own multi-member party required");done=true;stop.Cancel();return;}
                    Check(w.CanUseSkill(id) && w.RequestSkill(id) && !w.RequestSkill(id),"one explicit available skill selection");
                    if(scenario is "queued-change" or "malformed" or "identical")ChangeParty();
                    if(scenario=="route-change")definition=new(WorldSkillUseMode.Self,delay);
                    return;
                }
                if(w.PreparingSkill==id)preparing=true;
                if(writes>0 && w.PendingSkillUse is null && !w.SkillsPending)
                {Check(writes==1 && refreshes==1,"exactly one cast followed by separate cooldown refresh");Check(w.Player!.Hp==100,"roster/refusal did not fabricate a heal");done=true;stop.Cancel();}
            },stop.Token,tick:w=>
            {
                if(preparing && !changed && scenario is "prepared-change" or "rejoin"){changed=true;ChangeParty();}
                var canceled=scenario=="route-change" || route==WorldSkillUseMode.Party && scenario is "queued-change" or "prepared-change" or "rejoin" or "malformed";
                if(requested && canceled && Environment.TickCount64-began>600)
                {Check(writes==0 && refreshes==0 && w.PendingSkillUse is null && w.PreparingSkill is null,"changed party/metadata cannot dispatch an old selection");done=true;stop.Cancel();}
            });
        }
        catch(OperationCanceledException)when(done){}
        catch(IOException)when(scenario=="failed-write"){Check(writes==1 && refreshes==0,"failed write never replays or refreshes");done=true;}
        catch(OperationCanceledException){throw new Exception($"Area/party timeout: {route}/{scenario}: {world.SkillUseStatus}");}
        Check(done,"bounded cast lifecycle");return checks;
    }
    private sealed class Peer:Stream
    {
        private readonly Channel<byte> input=Channel.CreateUnbounded<byte>();public Action<byte[]>? Written;
        public void Receive(byte[] bytes){foreach(var b in bytes)input.Writer.TryWrite(b);}
        public override async ValueTask<int> ReadAsync(Memory<byte> b,CancellationToken token=default){var value=await input.Reader.ReadAsync(token);b.Span[0]=value;return 1;}
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> b,CancellationToken token=default){token.ThrowIfCancellationRequested();Written?.Invoke(b.ToArray());return ValueTask.CompletedTask;}
        public override bool CanRead=>true;public override bool CanWrite=>true;public override bool CanSeek=>false;public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override int Read(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Write(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Flush(){}public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long n)=>throw new NotSupportedException();
    }
}
