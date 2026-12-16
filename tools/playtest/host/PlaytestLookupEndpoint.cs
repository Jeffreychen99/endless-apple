using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

// Owns private discovery and the listening socket, including partial-startup cleanup.
internal sealed class PlaytestLookupEndpoint : IDisposable
{
    internal Socket Listener {get;}=new(AddressFamily.Unix,SocketType.Stream,ProtocolType.Unspecified);
    internal string Token {get;}=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private readonly string socketPath=$"/tmp/eo-lookup-{Environment.ProcessId}-{Guid.NewGuid():N}.sock";
    private readonly string manifest,temporary;
    private bool published,disposed;
    internal PlaytestLookupEndpoint(string repository,string assets)
    {
        manifest=Path.Combine(repository,".local","item-lookup-session.json");
        temporary=manifest+"."+Guid.NewGuid().ToString("N");
        try
        {
            if(OperatingSystem.IsWindows())throw new PlatformNotSupportedException("Private item lookup requires Unix file permissions.");
            Directory.CreateDirectory(Path.GetDirectoryName(manifest)!);
            Listener.Bind(new UnixDomainSocketEndPoint(socketPath));
            File.SetUnixFileMode(socketPath,UnixFileMode.UserRead|UnixFileMode.UserWrite);Listener.Listen(4);
            using var fingerprint=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach(var pattern in new[]{"dat_items*.epf","dat_npcs*.epf"})
                if(Directory.Exists(Path.Combine(assets,"data/pub")))
                    foreach(var path in Directory.GetFiles(Path.Combine(assets,"data/pub"),pattern).Order(StringComparer.Ordinal))
                    {fingerprint.AppendData(Encoding.UTF8.GetBytes(Path.GetFileName(path)));fingerprint.AppendData(File.ReadAllBytes(path));}
            var catalogFingerprint=Convert.ToHexString(fingerprint.GetHashAndReset()).ToLowerInvariant();
            using(var output=new StreamWriter(new FileStream(temporary,new FileStreamOptions{Mode=FileMode.CreateNew,Access=FileAccess.Write,UnixCreateMode=UnixFileMode.UserRead|UnixFileMode.UserWrite})))
                output.Write(JsonSerializer.Serialize(new {version=1,pid=Environment.ProcessId,socket=socketPath,token=Token,assets=Path.GetFullPath(assets),catalogFingerprint,operations=new[]{"item","range"}}));
            File.Move(temporary,manifest,true);published=true;
        }
        catch{Dispose();throw;}
    }
    private static void Delete(string path)
    {try{File.Delete(path);}catch(Exception e) when(e is IOException or UnauthorizedAccessException){}}
    public void Dispose()
    {
        if(disposed)return;disposed=true;Listener.Dispose();Delete(socketPath);Delete(temporary);
        if(!published)return;
        try
        {
            using var owner=JsonDocument.Parse(File.ReadAllText(manifest));
            if(owner.RootElement.ValueKind==JsonValueKind.Object && owner.RootElement.TryGetProperty("token",out var token)
                && token.ValueKind==JsonValueKind.String && token.GetString()==Token)Delete(manifest);
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException){}
    }
}
