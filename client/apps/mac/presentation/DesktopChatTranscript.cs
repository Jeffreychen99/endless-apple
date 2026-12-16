#if MACCATALYST
using System.Threading.Channels;
using Endless.Apple.Protocol;
using Foundation;

namespace Endless.Apple.iOS;

// One FIFO writer for the application so reconnects and windows append in order.
internal sealed class DesktopChatTranscript
{
    internal static string DefaultPath=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "EndlessApple","Logs","chatlog.txt");
    internal static DesktopChatTranscript Shared {get;}=new(DefaultPath);

    private readonly Channel<(WorldChatEntry Entry,DateTime Time)> lines=
        Channel.CreateBounded<(WorldChatEntry,DateTime)>(256);
    private readonly Task completion;
    private string? failure;
    internal bool Unavailable=>Volatile.Read(ref failure) is not null;

    private DesktopChatTranscript(string path)
    {
        completion=Task.Run(()=>Write(path));
    }

    internal void Append(WorldChatEntry entry)
    {
        if(entry.DisplayMessage.Length==0)return;
        if(entry.Channel==WorldChatChannel.AdminCommand)return;
        if(!lines.Writer.TryWrite((entry,entry.LocalTime??DateTime.Now)) && !completion.IsCompleted)
        {
            if(lines.Writer.TryComplete())SetFailure("Chat transcript paused because its write queue filled.");
        }
    }

    private async Task Write(string path)
    {
        try
        {
            while(await lines.Reader.WaitToReadAsync().ConfigureAwait(false))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await using var file=new FileStream(path,new FileStreamOptions
                {
                    Mode=FileMode.Append,Access=FileAccess.Write,Share=FileShare.Read,
                    Options=FileOptions.Asynchronous,UnixCreateMode=UnixFileMode.UserRead|UnixFileMode.UserWrite
                });
                await using var output=new StreamWriter(file);
                while(lines.Reader.TryRead(out var line))
                    await output.WriteLineAsync(Format(line.Entry,line.Time)).ConfigureAwait(false);
            }
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException)
        {
            lines.Writer.TryComplete();
            while(lines.Reader.TryRead(out _)){}
            SetFailure("Could not save the local chat transcript.");
        }
    }

    private void SetFailure(string message)
    {
        Volatile.Write(ref failure,message);
        Console.Error.WriteLine(message);
    }

    private static string Format(WorldChatEntry entry,DateTime time)
    {
        var tag=entry.Channel switch
        {
            WorldChatChannel.Local=>"-p",WorldChatChannel.Whisper=>"-w",
            WorldChatChannel.Guild or WorldChatChannel.Global=>"-g",WorldChatChannel.System=>"-s",
            _=>entry.Channel.ToString()
        };
        var recipient=entry.Recipient is {} peer?$" → {peer}":"";
        return $"{time:d} {time:T} {tag} > {entry.Speaker}{recipient}: {entry.DisplayMessage}"
            .Replace('\r',' ').Replace('\n',' ');
    }

#if DEBUG
    internal static void VerifyOffline()
    {
        var root=Path.Combine(Path.GetTempPath(),"eo-transcript-"+Guid.NewGuid().ToString("N"));
        try
        {
            var path=Path.Combine(root,"chatlog.txt");
            var log=new DesktopChatTranscript(path);
            var time=new DateTime(2000,1,1,12,0,0);
            log.Append(new(1,WorldChatChannel.Whisper,"Fixture","First\nline",Recipient:"Peer"){LocalTime=time});
            log.Append(new(2,WorldChatChannel.AdminCommand,"Fixture","Private command"));
            log.Append(new(3,WorldChatChannel.System,"Server","Second line"){LocalTime=time});
            log.lines.Writer.TryComplete();
            log.completion.GetAwaiter().GetResult();
            var entries=File.ReadAllLines(path);
            if(entries.Length!=2 || !entries[0].EndsWith("-w > Fixture → Peer: First line") ||
                !entries[1].EndsWith("-s > Server: Second line"))
                throw new InvalidOperationException("Chat transcript lost order or admitted a private command or newline.");
            Console.WriteLine("PASS: desktop chat transcript append ordering, channel tags and sanitized output.");
        }
        finally{if(Directory.Exists(root))Directory.Delete(root,true);}
    }
#endif
}

public sealed partial class GameHudView
{
    private RechargedWorldState? chatTranscriptWorld;
    private void ApplyDesktopChatTranscript()
    {
        var enabled=DesktopInputSettings.Read(DesktopInputSettings.ChatTranscriptKey);
        var world=enabled?desktopSocialWorld:null;
        if(ReferenceEquals(world,chatTranscriptWorld))return;
        CloseDesktopChatTranscript();
        if(world is null)return;
        world.ChatLineCommitted+=DesktopChatTranscript.Shared.Append;
        chatTranscriptWorld=world;
        if(moreMenu.ActionButton(DesktopInputSettings.ChatTranscriptKey) is {} button)
            button.AccessibilityHint=DesktopChatTranscript.DefaultPath;
    }

    private void CloseDesktopChatTranscript()
    {
        if(chatTranscriptWorld is not {} world)return;
        world.ChatLineCommitted-=DesktopChatTranscript.Shared.Append;
        chatTranscriptWorld=null;
    }
}
#endif
