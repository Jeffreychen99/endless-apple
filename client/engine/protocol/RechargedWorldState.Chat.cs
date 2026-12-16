namespace Endless.Apple.Protocol;

public enum GroundDropNotices { Off, Own, All }

public sealed partial class RechargedWorldState
{
    private WorldChatEntry[] chatEntries=[];
    private readonly Queue<WorldSoundCue> chatAlertSounds=[];
    public WorldSoundCue[] TakeChatAlertSounds()=>QueueSnapshot.Drain(chatAlertSounds);
    public IReadOnlyList<WorldChatEntry> ChatEntries=>chatEntries;
    public int ChatRevision {get;private set;}
    public string? ChatStatus {get;private set;}
    public bool ChatPending=>queuedChatId is not null;
    public bool ChatMuted {get;private set;}
    public bool ChatSelfMuted {get;private set;}
    private const string SelfMuteNotice="You are self-muted. Type #mute to undo this.";

    public bool ToggleDesktopChatMute()
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459 || !Entered || TransitionPending || CutsceneInputLocked)
            return false;
        ChatSelfMuted=!ChatSelfMuted;
        if(ChatSelfMuted)InterruptChat();
        var message=ChatSelfMuted?SelfMuteNotice:"Self-mute disabled.";
        if(!ChatMuted)ChatStatus=message;
        AddChat(new(++chatId,WorldChatChannel.System,"Client",message));
        return true;
    }
    public WhisperReception WhisperReception {get;set;}=WhisperReception.Everyone;
    public GroundDropNotices DropNotices {get;set;}
    public bool TimestampChat {get;set;}
    public Func<string,WorldChatFilterPolicy,string>? FilterChatText {get;set;}
    public int ChatFilterLevel {get;set;}
    public WorldChatFilterPolicy ServerChatFilter {get;private set;}=new(0);
    internal const byte ChatFilterPolicyAction=55,ChatFilterPolicyFamily=28;

    private bool ApplyChatFilterPolicy(ReadOnlySpan<byte> body)
    {
        if(body.Length!=3 || body[0] is 0 or 255 || body[1] is 0 or 255 || body[2] is 0 or 255)return true;
        var packed=EoWire.Number(body[..1]);
        var level=Math.Min(packed%10,3);
        var gap=Math.Clamp(EoWire.Number(body.Slice(1,1)),1,10);
        ServerChatFilter=level==0?new(0,GapLimit:gap):new(level,Math.Min(packed%50/10,4),Math.Min(packed/50,2),gap);
        if(FilterChatText is not null && EoWire.Number(body[2..])>0)
        {
            var mode=ServerChatFilter.MatchMode switch {1=>"1.strict",2=>"2.ultra-strict",_=>"0.normal"};
            if(ServerChatFilter.MatchMode>0)mode+=$" ({gap}ch)";
            var replacement=ServerChatFilter.ReplacementMode switch {0=>"cut",1=>"stars",2=>"dada",3=>"dada+",_=>"duck+"};
            var floor=level>0?$" server.overwrite.filter: {level}/3":"";
            AddChat(new(++chatId,WorldChatChannel.System,"Server",
                $"client.filter: {ChatFilterLevel}/3{floor}, mode: {mode}, {replacement}"));
        }
        return true;
    }

    private WorldChatEntry WithChatPresentation(WorldChatEntry entry)
    {
        if(entry.Channel is WorldChatChannel.System or WorldChatChannel.AdminCommand or WorldChatChannel.Announcement ||
            FilterChatText is not {} filter)return entry;
        var display=filter(entry.Message,ServerChatFilter with {Level=Math.Max(ChatFilterLevel,ServerChatFilter.Level)});
        return display==entry.Message?entry:entry with {FilteredMessage=display};
    }
    // Emitted for new displayed lines and completed local sends, never for backfill or echo revisions.
    public event Action<WorldChatEntry>? ChatLineCommitted;

    private void AnnounceGroundDrop(WorldGroundItem item,ReadOnlySpan<byte> packet)
    {
        if(DropNotices==GroundDropNotices.Off || worldWireVersion!=RechargedWireVersion.Current0459 || packet.Length<21)return;
        int ownerId;
        try{ownerId=EoWire.Number(packet.Slice(19,2));}
        catch(InvalidDataException){return;}
        if(ownerId!=playerId && DropNotices!=GroundDropNotices.All)return;
        var name=QuestItemName?.Invoke(item.ItemId)??$"item #{item.ItemId}";
        var message=$"Dropped {item.Amount} {name}";
        if(actors.TryGetValue(ownerId,out var owner))
            message+=packet.Length>21?$" by {owner.Name}":$" for {owner.Name}";
        AddChat(new(++chatId,WorldChatChannel.System,"Server",message));
    }

    private (WorldCommand Command,string Sender)? whisperRefusal;
    private long nextWhisperRefusal;
    public bool CanSendChat=>Entered && !TransitionPending && !CutsceneInputLocked && Player is {Hp:>0,Downed:false} && !ChatPending && !ChatMuted;
    public int AdministrativeRank {get;private set;}
    public bool CanAnnounce=>AdministrativeRank>=2 && CanSendChat;
    public bool GuideChatAllowed {get;private set;}
    public bool CanSendGuideChat=>GuideChatAllowed && CanSendChat;
    private long chatId,nextChatSend;
    private long? queuedChatId;
    private readonly List<(long Id,WorldChatChannel Channel,string Text,long Until)> chatEchoes=[];

    public bool RequestChat(WorldChatSubmission value)
    {
        if(WorldChat.Validate(value) is {} problem){ChatStatus=problem;return false;}
        if(!CanSendChat){if(!ChatMuted)ChatStatus="Chat unavailable right now.";return false;}
        if(ChatSelfMuted){ChatStatus=SelfMuteNotice;return false;}
        if(value.Channel==WorldChatChannel.AdminCommand && AdministrativeRank<1){ChatStatus="Administrative commands require server permission.";return false;}
        if(value.Channel==WorldChatChannel.Announcement && AdministrativeRank<2){ChatStatus="Announcements require server permission.";return false;}
        if(value.Channel==WorldChatChannel.Guide && !GuideChatAllowed){ChatStatus="Guide chat requires server permission.";return false;}
        if(value.Channel==WorldChatChannel.Global && !CanSendGlobalChat){ChatStatus="Open Global before sending.";return false;}
        if(value.Channel==WorldChatChannel.Party && !PartyReady){ChatStatus=PartyChatStatus;return false;}
        if(NowMilliseconds<nextChatSend){ChatStatus="Wait a moment before sending again.";return false;}
        var id=++chatId;
        if(!moves.Writer.TryWrite(new(CommandKind.Chat,0,Generation:SceneRevision,Chat:value,ChatId:id,IntentGeneration:value.Channel==WorldChatChannel.Party?partyGeneration:-1)))
        {ChatStatus="Busy. Your message was not sent.";return false;}
        queuedChatId=id;ChatStatus="Sending…";
        AddChat(new(id,value.Channel,Player!.Name,value.Message,WorldChatDelivery.Sending,value.Recipient,playerId));
        CancelMovementIntent();return true;
    }
    private void AddChat(WorldChatEntry entry)
    {
        entry=WithChatPresentation(entry);
        var previous=chatEntries;
        var retained=Math.Min(previous.Length,WorldChat.HistoryLimit-1);
        var next=new WorldChatEntry[retained+1];
        previous.AsSpan(previous.Length-retained).CopyTo(next);
        next[retained]=TimestampChat?entry with {LocalTime=DateTime.Now}:entry;
        chatEntries=next;ChatRevision++;
        if(entry.Delivery==WorldChatDelivery.Received)ChatLineCommitted?.Invoke(next[retained]);
    }
    private void SetChatDelivery(long id,WorldChatDelivery delivery)
    {
        chatEntries=chatEntries.Select(e=>e.Id==id?e with {Delivery=delivery}:e).ToArray();ChatRevision++;
        if(delivery==WorldChatDelivery.SentToServer && ChatLineCommitted is {} committed)
        {
            foreach(var entry in chatEntries)
                if(entry.Id==id){committed(entry);break;}
        }
    }
    private void InterruptChat()
    {
        whisperRefusal=null;
        if(queuedChatId is not {} id)return;
        SetChatDelivery(id,WorldChatDelivery.Failed);queuedChatId=null;ChatStatus="Message not sent. The game state changed.";
    }
    private async Task DispatchChat(WorldCommand command,Stream stream,RechargedSession session,CancellationToken token)
    {
        if(queuedChatId is not {} id || id!=command.ChatId || command.Chat is not {} value)return;
        if(command.Generation!=SceneRevision || !Entered || TransitionPending || CutsceneInputLocked || ChatMuted || ChatSelfMuted || Player is not {Hp:>0,Downed:false}
            || value.Channel==WorldChatChannel.Global && !CanSendGlobalChat || value.Channel==WorldChatChannel.Party && (!PartyReady || command.IntentGeneration!=partyGeneration)
            || value.Channel==WorldChatChannel.Guide && !GuideChatAllowed || value.Channel==WorldChatChannel.Announcement && AdministrativeRank<2 || value.Channel==WorldChatChannel.AdminCommand && AdministrativeRank<1)
        {InterruptChat();return;}
        try
        {
            await stream.WriteAsync(session.SendChat(value),token);
            if(value.Channel is WorldChatChannel.Local or WorldChatChannel.Party)ShowWorldSpeech(playerId,chatEntries.FirstOrDefault(e=>e.Id==id)?.DisplayMessage??value.Message,party:value.Channel==WorldChatChannel.Party);
            SetChatDelivery(id,WorldChatDelivery.SentToServer);ChatStatus="Sent to server.";nextChatSend=NowMilliseconds+1000;
            chatEchoes.RemoveAll(e=>e.Until<NowMilliseconds);
            if(value.Channel is WorldChatChannel.Local or WorldChatChannel.Global or WorldChatChannel.Party)chatEchoes.Add((id,value.Channel,value.Message,NowMilliseconds+10000));
        }
        catch
        {SetChatDelivery(id,WorldChatDelivery.Unconfirmed);ChatStatus="Send not confirmed. It will not be retried.";throw;}
        finally {queuedChatId=null;}
    }
    private bool HearWhisper(string sender)
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459 || WhisperReception==WhisperReception.Everyone)return true;
        if(WhisperReception==WhisperReception.Off || SocialDirectory.Friends is not {} friends)return false;
        if(friends.Contains(sender,StringComparer.OrdinalIgnoreCase))return true;
        var now=NowMilliseconds;
        if(whisperRefusal is null && now>=nextWhisperRefusal && Entered && !TransitionPending &&
            !HumanVerificationRequired && RechargedSocialDirectory.ValidName(sender))
        {
            var command=new WorldCommand(CommandKind.WhisperRefusal,0,Generation:SceneRevision,Expires:now+1000);
            if(moves.Writer.TryWrite(command)){whisperRefusal=(command,sender);nextWhisperRefusal=now+1000;}
        }
        return false;
    }
    private byte[]? DispatchWhisperRefusal(WorldCommand command,RechargedSession session)
    {
        if(whisperRefusal is not {} pending || pending.Command!=command)return null;
        whisperRefusal=null;
        return WhisperReception==WhisperReception.Friends && Entered && !TransitionPending && !HumanVerificationRequired &&
            command.Generation==SceneRevision && command.Expires>=NowMilliseconds &&
            SocialDirectory.Friends is {} friends && !friends.Contains(pending.Sender,StringComparer.OrdinalIgnoreCase) &&
            !SocialDirectory.Ignores(pending.Sender)?session.RefuseWhisper(pending.Sender):null;
    }

    private bool ApplyChat(ReadOnlySpan<byte> body)
    {
        try
        {
            if(body[0] is 24 or 31)
            {
                var value=WorldChatModeration.Parse(body);
                ChatMuted=value.Muted;if(ChatMuted)InterruptChat();
                ChatStatus=value.Message;AddChat(new(++chatId,WorldChatChannel.System,"Server",value.Message));return true;
            }
            if(body[0]==38)return ApplyGlobalChatHistory(body);
            if(body[0]==2)
            {
                if(body.Length<5 || EoWire.Number(body.Slice(2,2))!=1)throw new InvalidDataException("Unsupported whisper result.");
                var name=WorldChat.Text(body[4..],32);
                // The reply identifies a recipient, not a particular message. Do not
                // assign it to an arbitrary line when several whispers were sent.
                ChatStatus=$"{name} was not found.";
                AddChat(new(++chatId,WorldChatChannel.System,"Server",ChatStatus));return true;
            }
            var parsed=body[0]==36?ReadPartyChat(body):WorldChat.Parse(body);
            if(parsed is not {} received)return false;
            chatEchoes.RemoveAll(e=>e.Until<NowMilliseconds);
            var echo=chatEchoes.FindIndex(e=>e.Channel==received.Channel && e.Text==received.Message
                && (received.PlayerId==playerId || received.Channel==WorldChatChannel.Global
                    && string.Equals(received.Name,chatEntries.FirstOrDefault(line=>line.Id==e.Id)?.Speaker,StringComparison.OrdinalIgnoreCase)));
            if(echo>=0){SetChatDelivery(chatEchoes[echo].Id,WorldChatDelivery.Received);chatEchoes.RemoveAt(echo);return true;}
            var namedSpeaker=received.Name??(received.PlayerId is {} actorId && actors.TryGetValue(actorId,out var known)?known.Name:null);
            if(SocialDirectory.Ignores(namedSpeaker))return false;
            if(received.Channel==WorldChatChannel.Whisper && namedSpeaker is {} sender && !HearWhisper(sender))return false;
            var speaker=namedSpeaker??$"Player {received.PlayerId}";
            AddChat(new(++chatId,received.Channel,speaker,received.Message,PlayerId:received.PlayerId));
            if(received.PlayerId is {} speakerId && (received.Channel==WorldChatChannel.Local || received.Channel==WorldChatChannel.Party && actors.TryGetValue(speakerId,out var partyActor) && string.Equals(partyActor.Name,received.Name,StringComparison.OrdinalIgnoreCase)))
                ShowWorldSpeech(speakerId,chatEntries[^1].DisplayMessage,party:received.Channel==WorldChatChannel.Party);
            // 52deec selects cue9 for a whisper. 52e433 and 52ef84 select
            // cue29 for Guide and Guild chat. Rejected messages never reach here.
            if(worldWireVersion==RechargedWireVersion.Current0459 && chatAlertSounds.Count<8 &&
                received.Channel is WorldChatChannel.Whisper or WorldChatChannel.Guide or WorldChatChannel.Guild)
                chatAlertSounds.Enqueue(new(received.Channel==WorldChatChannel.Whisper?9:29,1){Bank=received.Channel==WorldChatChannel.Guild?WorldSoundBank.GuildAlert:WorldSoundBank.PersonalAlert});
            return true;
        }
        catch(InvalidDataException){ChatStatus="An unsupported chat message was skipped.";ChatRevision++;return true;}
    }
    private void ShowWorldSpeech(int id,string message,long? duration=null,bool actorTicks=false,bool party=false)
    {
        if(message.Length==0 || !actors.TryGetValue(id,out var actor) || actor.MaxHp>0 && actor.Hp<=0)return;
        var now=NowMilliseconds;
        if(actorTicks && DesktopActorTiming && duration is {} ticks)duration=ActorTickDeadline(now,ticks)-now;
        // One shared bound across player and NPC balloons.
        TrimWorldSpeech(now,actor.Speech is { } previous && previous.Active(now));
        actors[id]=actor with {Speech=new(message,now){DurationOverrideMilliseconds=duration,IsParty=party}};
    }
}
