using Endless.Apple.Protocol;

internal static class CombatSlotTests
{
    internal static async Task<int> RunAsync()
    {
        int checks=0,stage=0,writes=0;
        void Check(bool condition,string message)
        {
            if(!condition)throw new Exception(message);
            checks++;
        }
        var world=new RechargedWorldState(42){CombatSkillGroup=id=>id switch
            {351=>CombatSlotGroup.Attack,435=>CombatSlotGroup.Passive,_=>null}};
        using var peer=new SyntheticPeerStream();
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(6));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        void Send(byte[] p)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(p,world.Entered?20:6,true)));
        void Seed(byte a,byte f,byte[] body)
        {
            var ids=RechargedIdentifiers0459.Outgoing(a,f);
            Send([ids.Action,ids.Family,..body]);
        }
        byte[] N(int n,int width)=>EoWire.Number(n,width);
        byte[] Snapshot(params int[] ids)=>ids.SelectMany(id=>N(id,2).Concat(N(0,2))).ToArray();
        void Delta(int group,int col,int id,int job)=>Send([16,18,..N(group,1),..N(col,1),..N(0,1),..N(id,2),..N(job,1)]);
        var actor=Enumerable.Repeat((byte)1,52).ToArray();
        N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Seed(13,224,[.."Preview"u8.ToArray(),255,..actor,255]);
        Seed(5,30,[3,4,1,254,254,1,254,254,1,255]);
        peer.Written=frame=>
        {
            var p=RechargedSession.Transform(frame.AsSpan(2),9,false);
            if(p[1]!=18)return;
            writes++;
            int id=writes==1?351:435,col=writes==1?1:2;
            Check(p[0]==(writes==4?22:16) && p.AsSpan(3).SequenceEqual((byte[])[..N(writes==1?2:0,1),..N(col,1),..N(0,1),..N(id,2)]),"official slot write");
            if(writes==1){Delta(0,1,id,3);Delta(0,1,id,2);}
            if(writes==2)Send([23,80,..N(5,1),..N(id,2)]);
            if(writes==3)Delta(1,2,id,2);
            if(writes==4)Send([231,18,..Snapshot(0,351,0,0,0,0)]);
        };
        void Update(RechargedWorldState s)
        {
            if(stage==0 && s.Entered)
            {
                stage++;
                Check(!s.RequestCombatSlot(CombatSlotGroup.Attack,1,351),"snapshot required");
                Seed(241,103,[..N(351,2),..N(0,2),..N(435,2),..N(0,2)]);
                Send([231,18,..Snapshot(0,0,0,0,0,0)]);
            }
            else if(stage==1 && s.EquippedCombatSkills is {} slots && s.Skills is not null)
            {
                stage++;
                Check(slots.Attack.Count==3 && slots.Passive.Count==3 && !s.RequestCombatSlot(CombatSlotGroup.Attack,1,435),"six slots and correct types");
                Check(s.RequestCombatSlot(CombatSlotGroup.Attack,1,351) && !s.RequestCombatSlot(CombatSlotGroup.Attack,0,351),"serialize assignments");
            }
            else if(stage==2 && !s.CombatSlotPending && s.EquippedCombatSkills?.Attack[1]==351)
            {stage++;Check(s.RequestCombatSlot(CombatSlotGroup.Passive,2,435),"edit passive slot");}
            else if(stage==3 && !s.CombatSlotPending)
            {
                stage++;
                Check(s.CombatSlotStatus?.Contains("class requirement")==true && s.EquippedCombatSkills?.Passive[2]==0,"refusal leaves slot untouched");
                Check(s.RequestCombatSlot(CombatSlotGroup.Passive,2,435),"explicit new attempt");
            }
            else if(stage==4 && !s.CombatSlotPending && s.EquippedCombatSkills?.Passive[2]==435)
            {stage++;Check(s.RequestCombatSlot(CombatSlotGroup.Passive,2,0),"remove equipped skill");}
            else if(stage==5 && !s.CombatSlotPending && s.EquippedCombatSkills?.Passive[2]==0)
            {stage++;stop.Cancel();}
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42,ClassId=2},Update,stop.Token,tick:Update);}
        catch(OperationCanceledException)when(stage==6){}
        Check(stage==6 && writes==4 && world.EquippedCombatSkills is null,"clean disconnect");return checks;
    }
}
