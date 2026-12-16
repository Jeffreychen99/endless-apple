using Endless.Apple.Protocol;

internal static class WireFaultTests
{
    public static async Task<int> RunAsync()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Wire fault: "+why);checks++;}
        foreach(var fragment in new[]{1,2,7,4096})
        {
            using var peer=new SyntheticPeerStream(fragment);
            byte[] first=[18,31,2,3,4];byte[] second=[61,16,1,2];
            peer.Receive([..EoWire.Frame(first),..EoWire.Frame(second)]);peer.EndInput();
            Check((await EoWire.ReadFrameAsync(peer,default)).SequenceEqual(first),"fragmented/coalesced first frame");
            Check((await EoWire.ReadFrameAsync(peer,default)).SequenceEqual(second),"coalesced suffix remains a separate frame");
            try{await EoWire.ReadFrameAsync(peer,default);throw new Exception("EOF accepted");}catch(EndOfStreamException){checks++;}
        }
        foreach(var bytes in new byte[][]{[3],[6,254,1,2],[0,254],[2,254],[3,255]})
        {
            using var peer=new SyntheticPeerStream(2);peer.Receive(bytes);peer.EndInput();
            try{await EoWire.ReadFrameAsync(peer,default);throw new Exception("partial/invalid frame accepted");}
            catch(Exception e)when(e is EndOfStreamException or InvalidDataException){checks++;}
        }
        using(var peer=new SyntheticPeerStream())
        {
            using var stop=new CancellationTokenSource();var pending=EoWire.ReadFrameAsync(peer,stop.Token);stop.Cancel();
            try{await pending;throw new Exception("read ignored cancellation");}catch(OperationCanceledException){checks++;}
        }
        using(var peer=new SyntheticPeerStream())
        {
            peer.EndInput(new IOException("Synthetic reset"));
            try{await EoWire.ReadFrameAsync(peer,default);throw new Exception("reset accepted");}catch(IOException){checks++;}
        }
        // A truncated roster cannot replace any previously confirmed skill identity/cooldown.
        var state=new RechargedWorldState(42);state.Apply([241,103,2,254,4,254]);var before=state.Skills;
        state.Apply([241,103,2,254,4]);Check(ReferenceEquals(state.Skills,before),"partial roster retains confirmation");
        return checks;
    }
}
