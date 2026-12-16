using Endless.Apple.Protocol;
using Endless.Apple.World;
using System.Threading.Channels;

internal static class MapDownloadTests
{
    public static async Task<int> RunAsync()
    {
        var count=0;
        void Check(bool ok,string why){if(!ok)throw new Exception(why);count++;}
        async Task Reject(Func<Task> action,string why)
        {try{await action();throw new Exception(why);}catch(InvalidDataException){count++;}}
        var bytes=Enumerable.Repeat((byte)1,164).ToArray();"EMF"u8.CopyTo(bytes);bytes[8]=5;bytes[14]=255;
        var envelope=new byte[]{255,255,6,61,7}.Concat(bytes).ToArray();
        Check(RechargedMapDownload.Parse(envelope,164,false).SequenceEqual(bytes),"plain login map envelope");
        await Reject(()=>Task.Run(()=>RechargedMapDownload.Parse(envelope,164,true)),"wrong phase accepted");
        await Reject(()=>Task.Run(()=>RechargedMapDownload.Parse(envelope[..^1],164,false)),"truncated file accepted");
        var malformed=envelope.ToArray();malformed[2]=5;
        await Reject(()=>Task.Run(()=>RechargedMapDownload.Parse(malformed,164,false)),"wrong envelope type accepted");
        foreach(var transition in new[]{false,true})
        {
            // Independent 0459 wire vectors: raw login231/7 and warp16/42.
            var current=new byte[]{255,255,6,(byte)(transition?16:231),(byte)(transition?42:7)}.Concat(bytes).ToArray();
            Check(RechargedMapDownload.Parse(current,164,transition,RechargedWireVersion.Current0459).SequenceEqual(bytes),"0459 raw map envelope retains unencrypted file bytes");
            await Reject(()=>Task.Run(()=>RechargedMapDownload.Parse(current,164,!transition,RechargedWireVersion.Current0459)),"0459 wrong phase accepted");
            await Reject(()=>Task.Run(()=>RechargedMapDownload.Parse(current,164,transition,RechargedWireVersion.Current0458)),"0459 envelope accepted as0458");
            await Reject(()=>Task.Run(()=>RechargedMapDownload.Parse(current[..^1],164,transition,RechargedWireVersion.Current0459)),"0459 truncated file accepted");
        }
        await Reject(()=>Task.Run(()=>RechargedMapDownload.Parse(envelope,164,false,RechargedWireVersion.Current0459)),"old login envelope accepted as0459");
        var root=Path.Combine(Path.GetTempPath(),"endless-maps-"+Guid.NewGuid().ToString("N"));
        var cache=Path.Combine(root,"cache");Directory.CreateDirectory(cache);
        try
        {
            var old=bytes.ToArray();old[3]=2;var path=Path.Combine(cache,"00015.emf");await File.WriteAllBytesAsync(path,old);
            await Reject(async()=>{await WorldMapCache.LoadOrDownloadAsync(root,cache,15,0,0,164,_=>Task.FromResult(old),default);},"wrong revision accepted");
            Check(File.ReadAllBytes(path).SequenceEqual(old),"bad download preserves existing map");
            var cancelled=new CancellationToken(true);
            try{await WorldMapCache.LoadOrDownloadAsync(root,cache,15,0,0,164,_=>Task.FromResult(bytes),cancelled);throw new Exception("cancellation ignored");}
            catch(OperationCanceledException){count++;}
            Check(File.ReadAllBytes(path).SequenceEqual(old),"cancellation preserves map");
            var map=await WorldMapCache.LoadOrDownloadAsync(root,cache,15,0,0,164,_=>Task.FromResult(bytes),default);
            Check(map.Width==1 && File.ReadAllBytes(path).SequenceEqual(bytes),"verified download replaces cache");
            await WorldMapCache.LoadOrDownloadAsync(root,cache,15,0,0,164,_=>throw new Exception("cache hit downloaded"),default);count++;
            Check(!Directory.GetFiles(cache,"*.tmp").Any(),"no temporary files remain");
            await Reject(async()=>{await WorldMapCache.LoadOrDownloadAsync(root,cache,-1,0,0,164,_=>Task.FromResult(bytes),default);},"invalid map id accepted");

            // A real populated250×250 uncompressed map, larger than one wire
            // frame. Large local assets must not inherit a transfer-only cap.
            var large=new List<byte>(200000);var header=bytes[..134];header[11]=header[12]=250;large.AddRange(header);
            large.AddRange(Enumerable.Repeat((byte)1,16));large.AddRange(EoWire.Number(250,1));
            for(var y=0;y<250;y++)
            {
                large.AddRange(EoWire.Number(y,1));large.AddRange(EoWire.Number(250,1));
                for(var x=0;x<250;x++){large.AddRange(EoWire.Number(x,1));large.AddRange(EoWire.Number(1,2));}
            }
            large.AddRange(Enumerable.Repeat((byte)1,13));var largeBytes=large.ToArray();
            Check(largeBytes.Length>RechargedMapDownload.MaximumFileSize && WorldMap.Load(largeBytes).Layers[0].Count==62500,"populated large-map fixture is structurally valid");
            var downloaded=false;Task<byte[]> NoDownload(CancellationToken _){downloaded=true;throw new Exception("Large local cache tried to download");}
            var largePath=Path.Combine(cache,"00016.emf");await File.WriteAllBytesAsync(largePath,largeBytes);
            var cachedLarge=await WorldMapCache.LoadOrDownloadAsync(root,cache,16,0,0,largeBytes.Length,NoDownload,default);
            Check(cachedLarge.Width==250 && cachedLarge.Height==250 && cachedLarge.Layers[0].Count==62500 && !downloaded,"verified large cached map loads without a wire request");
            var bundle=Path.Combine(root,"data","maps");Directory.CreateDirectory(bundle);await File.WriteAllBytesAsync(Path.Combine(bundle,"00016.emf"),largeBytes);
            var staleLarge=largeBytes.ToArray();staleLarge[3]=2;await File.WriteAllBytesAsync(largePath,staleLarge);
            Check((await WorldMapCache.LoadOrDownloadAsync(root,cache,16,0,0,largeBytes.Length,NoDownload,default)).Width==250 && !downloaded,"stale large cache falls back to verified bundled map");
            await Reject(async()=>{await WorldMapCache.LoadOrDownloadAsync(root,cache,17,0,0,largeBytes.Length,NoDownload,default);},"missing large map attempted an unsupported download");
            Check(!downloaded,"unsupported large transfer never sends a request or fabricates chunks");
            await Reject(async()=>{await WorldMapCache.LoadOrDownloadAsync(root,cache,16,0,0,WorldMapCache.MaximumFileSize+1,NoDownload,default);},"unbounded map metadata accepted");
            try{await WorldMapCache.LoadOrDownloadAsync(root,cache,16,0,0,largeBytes.Length,NoDownload,cancelled);throw new Exception("Large cache ignored cancellation");}
            catch(OperationCanceledException){count++;}
            Check(File.ReadAllBytes(largePath).SequenceEqual(staleLarge),"large local validation never overwrites an unrelated cache");

            foreach(var version in new[]{RechargedWireVersion.Current0458,RechargedWireVersion.Current0459})
            foreach(var transition in new[]{false,true})
            {
                var current=version==RechargedWireVersion.Current0459;
                var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,version);
                using var peer=new PeerStream();var writes=new List<byte[]>();
                peer.Written=b=>writes.Add(RechargedSession.Transform(b.AsSpan(2),9,false));
                peer.Receive(EoWire.Frame(RechargedSession.Transform([(byte)(current?234:64),3,107],6,true)));
                peer.Receive(EoWire.Frame([255,255,6,(byte)(current?(transition?16:231):(transition?18:61)),(byte)(transition?(current?42:40):7),..bytes]));
                var request=transition?session.RequestTransitionMap(new(2,15,0,0,164){SessionId=42}):session.RequestLoginMap(new(1,15,0,0,164){SessionId=42});
                var file=await RechargedMapDownload.ReadAsync(peer,session,request,164,transition,default);
                Check(file.SequenceEqual(bytes) && writes.Count==2,"download services synchronization");
                Check(writes[0][0]==(current?(transition?15:17):(transition?17:19)) && writes[0][1]==(transition?(current?42:40):7),"versioned map request opcodes");
                Check(transition?EoWire.Number(writes[0].AsSpan(3,2))==15 && EoWire.Number(writes[0].AsSpan(5,2))==42
                    :writes[0][3]==2 && EoWire.Number(writes[0].AsSpan(4,2))==42 && EoWire.Number(writes[0].AsSpan(6,2))==15,"map request field order");
            }
        }
        finally {Directory.Delete(root,true);}
        return count;
    }
    private sealed class PeerStream:Stream
    {
        private readonly Channel<byte> input=Channel.CreateUnbounded<byte>();
        public Action<byte[]>? Written;
        public void Receive(byte[] bytes){foreach(var b in bytes)input.Writer.TryWrite(b);}
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken cancellationToken=default)
        {if(buffer.Length==0)return 0;var value=await input.Reader.ReadAsync(cancellationToken);buffer.Span[0]=value;return 1;}
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer,CancellationToken cancellationToken=default)
        {cancellationToken.ThrowIfCancellationRequested();Written?.Invoke(buffer.ToArray());return ValueTask.CompletedTask;}
        public override bool CanRead=>true;public override bool CanWrite=>true;public override bool CanSeek=>false;
        public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override void Flush(){}public override int Read(byte[] b,int o,int c)=>throw new NotSupportedException();
        public override void Write(byte[] b,int o,int c)=>throw new NotSupportedException();public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long v)=>throw new NotSupportedException();
    }
}
