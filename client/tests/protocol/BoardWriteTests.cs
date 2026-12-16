using Endless.Apple.Protocol;
internal static class BoardWriteTests
{
    private static byte[] N(int v,int w)=>EoWire.Number(v,w);
    private static byte[] Listing(bool posted=false,bool duplicate=false,int permission=0,bool ownLimit=false)=>
        [36,140,..N(34,2),..N(permission,1),..N(0,1),..N(posted?(duplicate?3:2):ownLimit?2:1,1),
        ..N(11,2),255,..System.Text.Encoding.ASCII.GetBytes(ownLimit?"Preview":"Author"),255,.."News"u8.ToArray(),255,
        ..(ownLimit?[..N(12,2),255,.."Preview"u8.ToArray(),255,.."Second"u8.ToArray(),255]:Array.Empty<byte>()),
        ..(posted?[..N(13,2),255,.."Preview"u8.ToArray(),255,.."Test subject"u8.ToArray(),255]:Array.Empty<byte>()),
        ..(duplicate?[..N(14,2),255,.."Preview"u8.ToArray(),255,.."Test subject"u8.ToArray(),255]:Array.Empty<byte>())];
    public static async Task<int> RunAsync()
    {
        var checks=0;void Check(bool ok){if(!ok)throw new Exception("Board draft validation");checks++;}
        foreach(var draft in new[]{new WorldBoardDraft("","Body"),new("Subject",""),new(new string('a',33),"Body"),new("Subject",new string('b',451)),new("bad\nsubject","Body"),new("Subject","Bad\u00ffbody")})Check(draft.Validate() is not null);
        Check(new WorldBoardDraft("Subject","First\nSecond").WireBody=="First\rSecond");Check(new WorldBoardDraft("Private subject","Private body").ToString()=="WorldBoardDraft");
        byte[] header=[2,30,..N(1,1),1,1,..N(42,2),..N(1,4),..N(21,2),1,..N(0,2),..N(0,2),..N(164,3)];
        Check(RechargedWelcome.Parse(header,1).BoardModerationAllowed is null);
        foreach(var flags in new[]{0,1,7,8,64,65,252})
        {
            var stats=Enumerable.Repeat((byte)1,94).ToArray();stats[4]=N(flags,1)[0];
            var welcome=RechargedWelcome.Parse([..header,255,.."Preview"u8.ToArray(),255,255,..stats,255],1);
            Check(welcome.BoardModerationAllowed==((flags&7)>0));
        }
        foreach(var mode in new[]{"normal","close-sent","close-queued","stale-position","muted-queued","readonly","own-limit","missing-list","missing-body","wrong-body","ambiguous-list","malformed","transition","delete","delete-refused","delete-timeout","delete-nonmoderator","delete-close"})checks+=await Run(mode);
        foreach(var mode in new[]{"normal","delete","wrong-body"})checks+=await Run(mode,current:true);
        return checks;
    }
    private static async Task<int> Run(string mode,bool current=false)
    {
        using var scenario=ScenarioTiming.Measure("BoardWriteTests/"+(current?"0459/":"")+mode,"virtual");
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception($"Board write {mode}: {why}");checks++;}
        var deleting=mode.StartsWith("delete");
        var clock=new ManualTimeProvider();
        var world=new RechargedWorldState(42,timeProvider:clock);var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,current?RechargedWireVersion.Current0459:RechargedWireVersion.Current0458);
        using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        void Send(byte[] packet){var ids=current?RechargedIdentifiers0459.Outgoing(packet[0],packet[1]):RechargedIdentifiers.Outgoing(packet[0],packet[1]);packet[0]=ids.Action;packet[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(packet,world.Entered?20:6,true)));}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(4,1).CopyTo(actor,2);N(5,1).CopyTo(actor,3);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        byte[] Appearance()=>[13,224,.."Preview"u8.ToArray(),255,..actor,255];
        Send(Appearance());Send([241,226,..N(20,2),..N(70,2)]);Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var stage=0;var writes=0;var refreshes=0;var reads=0;var done=false;
        var draft=new WorldBoardDraft("Test subject","First\nSecond");
        peer.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);if(body[1]!=(current?25:23))return;
            if(body[0]==(current?21:24))
            {
                writes++;Check(deleting && body.AsSpan(3).SequenceEqual(N(34,2).Concat(N(11,2)).ToArray()),"current deletion opcode and exact context/post shorts");
                Check(world.Board!.Entries.Any(e=>e.Id==11),"deletion not optimistic");
                if(mode=="delete-close")world.DismissBoard();return;
            }
            if(body[0]==(current?13:15))
            {
                writes++;byte[] expected=[..N(34,2),(byte)255,.."Test subject"u8.ToArray(),255,.."First\rSecond"u8.ToArray(),255];Check(body.AsSpan(3).SequenceEqual(expected),"verified current payload and CR line breaks");
                Check(world.Board!.Entries.Count==1 && world.BoardWritePending && !world.RequestBoardWrite(world.Board,draft),"no optimistic post or second submission");
                if(mode=="close-sent"){world.DismissBoard();Check(world.BoardWritePending && !world.BoardVisible,"dismissal retains sent tracking");}
                if(mode=="transition")Send([3,216,..N(0,1)]);return;
            }
            if(body[0]==(current?28:31))
            {
                if(stage<2){Send(Listing(permission:mode=="readonly"?1:0,ownLimit:mode=="own-limit"));return;}
                refreshes++;if(mode is "missing-list" or "transition" or "delete-timeout"){clock.AdvanceTo(clock.GetTimestamp()+11000);return;}
                if(deleting){Send(mode=="delete-refused"?Listing():[36,140,..N(34,2),1,1,1]);return;}
                var list=Listing(true,mode=="ambiguous-list");Send(mode=="malformed"?list[..^2]:list);return;
            }
            if(body[0]==(current?15:17))
            {
                reads++;Check(EoWire.Number(body.AsSpan(3,2))==34 && EoWire.Number(body.AsSpan(5,2))==13,"reads exact new candidate");
                if(mode=="missing-body"){clock.AdvanceTo(clock.GetTimestamp()+11000);return;}
                Send([21,140,..N(13,2),..System.Text.Encoding.ASCII.GetBytes(mode=="wrong-body"?"Different":"First\rSecond")]);
            }
        };
        void Finish()
        {
            if(stage!=2 || world.BoardWritePending)return;
            var unsent=mode is "close-queued" or "stale-position" or "muted-queued";
            Check(writes==(unsent?0:1),"one dispatch, no replay");
            if(deleting)Check(world.BoardWriteUnconfirmed==(mode is "delete-refused" or "delete-timeout") && reads==0 && (mode is "delete-refused" or "delete-timeout" || world.BoardStatus=="Notice deleted."),"server list confirms permitted deletion or remains unconfirmed");
            else if(mode is "normal" or "close-sent")Check(!world.BoardWriteUnconfirmed && world.BoardStatus=="Notice posted." && reads==1 && refreshes==1,"list plus body confirms publication");
            else Check(world.BoardWriteUnconfirmed==!unsent,"ambiguous publication isolated from inventory");
            Check(!world.InventoryUnsupported && world.Inventory!.Entries.Count==0,"posting never mutates/locks inventory");
            if(mode is "close-sent" or "delete-close")Check(!world.BoardVisible && world.Board is null,"late results do not reopen dismissed board");
            done=true;stop.Cancel();
        }
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42,BoardModerationAllowed=deleting && mode!="delete-nonmoderator"},w=>
            {
                if(!w.Entered)return;
                if(stage==0){stage=1;Check(w.RequestBoard(4,4),"open nearby board");return;}
                if(stage==1 && w.Board is {} board && !w.BoardPending)
                {
                    if(deleting)
                    {
                        var entry=board.Entries[0];Check(!w.RequestBoardDelete(board,entry with {}),"forged deletion entry rejected");
                        if(mode=="delete-nonmoderator"){Check(!w.CanDeleteBoardPost(board,entry) && !w.RequestBoardDelete(board,entry),"normal account cannot moderate");done=true;stop.Cancel();return;}
                        stage=2;Check(w.CanDeleteBoardPost(board,entry) && w.RequestBoardDelete(board,entry),"confirmed moderation access permits reviewed deletion");return;
                    }
                    Check(!w.CanDeleteBoardPost(board,board.Entries[0]),"unknown/default access cannot moderate");
                    if(mode is "readonly" or "own-limit"){Check(!w.CanWriteBoard && !w.RequestBoardWrite(board,draft),"server restriction respected");done=true;stop.Cancel();return;}
                    Check(w.CanWriteBoard && !w.RequestBoardWrite(board with {},draft),"exact confirmed board reference");
                    stage=2;Check(w.RequestBoardWrite(board,draft),"explicit reviewed draft queued");
                    if(mode=="close-queued")w.DismissBoard();
                    if(mode=="stale-position"){actor[2]=N(5,1)[0];w.Apply(Appearance());}
                    if(mode=="muted-queued")w.Apply([31,200,..N(5,2),.."Moderator"u8.ToArray()]);
                    Finish();return;
                }
                Finish();
            },stop.Token,tick:_=>Finish(),noticeBoardAt:(x,y)=>(x,y)==(4,4)?0:null);
        }
        catch(OperationCanceledException)when(done){}
        Check(done,"fixture finished");return checks;
    }
}
