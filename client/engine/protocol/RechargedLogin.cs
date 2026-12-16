using System.Net.Sockets;
using System.Security.Cryptography;

namespace Endless.Apple.Protocol;

/// <summary>Authenticated session flow with bounded network phases and caller-controlled gameplay lifetime.</summary>
public static class RechargedLogin
{
    private enum AccountEdit { None,Password,Email }
    public static async Task<SessionCheckResult> TestAsync(ServerProfile profile, string identity,
        char[] username, char[] password, CancellationToken token, IProgress<SessionCheckResult>? progress = null, bool selectSingleCharacter = false, Task<int>? characterSelection = null, Func<Stream, RechargedSession, RechargedWelcome, CancellationToken, Task<SessionCheckResult>>? worldSession = null, CharacterCreationRequests? creation = null)
    {
        try
        {
            if (profile.Dialect != ProtocolDialect.Recharged) throw new ArgumentException("Requires Recharged profile.");
            // EO sends small latency-sensitive commands; do not hold a swing behind
            // an outstanding TCP acknowledgement while waiting to batch more bytes.
            using var socket = new TcpClient { NoDelay = true };
            await socket.ConnectAsync(profile.Host, profile.Port, token);
            return await TestStreamAsync(socket.GetStream(), profile, identity, username, password, token, progress, selectSingleCharacter, characterSelection, worldSession, creation:creation);
        }
        finally { Array.Clear(username); Array.Clear(password); }
    }

    internal static async Task<SessionCheckResult> TestStreamAsync(Stream stream, ServerProfile profile,
        string identity, char[] username, char[] password, CancellationToken token, IProgress<SessionCheckResult>? progress = null, bool selectSingleCharacter = false, Task<int>? characterSelection = null, Func<Stream, RechargedSession, RechargedWelcome, CancellationToken, Task<SessionCheckResult>>? worldSession = null, TimeProvider? timeProvider = null, CharacterCreationRequests? creation = null)
    {
        var sent = false;
        SessionCheckResult? accepted = null;
        SessionCheckResult? pendingResponse = null;
        RechargedServerNotice? notice = null;
        var acknowledged = false;
        var selectedId = 0;AccountEdit accountEdit=AccountEdit.None;bool rosterRefreshDeferred=false;
        RechargedCharacter? deleting=null;CharacterDeletionOffer? deleteOffer=null;bool deleteSent=false;
        var creating=false;var submitting=false;int? creationTicket=null;
        Task<byte[]>? pendingFrame = null;
        var callerToken = token;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var deadlineTimer=(timeProvider??TimeProvider.System).CreateTimer(state=>{try{((CancellationTokenSource)state!).Cancel();}catch(ObjectDisposedException){}},timeout,TimeSpan.FromSeconds(25),Timeout.InfiniteTimeSpan);
        token = timeout.Token;
        try
        {
            // Validate locally before any network writes; discard the validation buffers.
            CryptographicOperations.ZeroMemory(RechargedCredentials.Encode(username, 123));
            CryptographicOperations.ZeroMemory(RechargedCredentials.Encode(password, 0));
            var challenge = RandomNumberGenerator.GetInt32(1, 1_000_000);
            await stream.WriteAsync(Handshake.Request(profile, challenge, identity), token);
            var initial = await EoWire.ReadFrameAsync(stream, token);
            HandshakeResult result;
            try { result = Handshake.Parse(initial, challenge, profile.Dialect); }
            catch (InvalidDataException)
            {
                return new("invalid-initialization", "The server returned an unexpected initialization response. Credentials were not sent. Please wait before trying again.", false, null, null, initial.Length);
            }
            if (result.Status != "init-received")
                return new(result.Status, "The server did not accept initialization. Credentials were not sent.", false, null, null, initial.Length) {InitializationReplyCode=result.ReplyCode};
            var session = new RechargedSession(initial, challenge, profile.WireVersion);
            await stream.WriteAsync(session.Accept(), token);
            acknowledged = true;
            for (var packets = 0; accepted != null || packets < 2048; packets++)
            {
                pendingFrame ??= EoWire.ReadFrameAsync(stream, token);
                if(creation is not null && accepted is not null && selectedId==0 && deleting is null && !creating && accountEdit==AccountEdit.None && characterSelection is not null)
                {
                    var next=await Task.WhenAny(pendingFrame,characterSelection,creation.OpenRequested);
                    if(next==creation.OpenRequested)
                    {
                        var request=creation.Consume();
                        var previousOffer=deleteOffer;deleteOffer=null;
                        if(request.Password is not null || request.Email is not null)
                        {
                            creationTicket=null;
                            var packet=request.Password is {} passwordChange?session.ChangeRosterPassword(passwordChange):session.ChangeRosterEmail(request.Email!);
                            accountEdit=request.Password is null?AccountEdit.Email:AccountEdit.Password;deadlineTimer.Change(TimeSpan.FromSeconds(25),Timeout.InfiniteTimeSpan);
                            try{await stream.WriteAsync(packet,token);}finally{CryptographicOperations.ZeroMemory(packet);}
                            continue;
                        }
                        if(request.DeleteId is not null || request.Confirmation is not null)
                        {
                            creationTicket=null;
                            int id=request.DeleteId??request.Confirmation!.Character.Id;
                            deleting=accepted.Characters?.FirstOrDefault(c=>c.Id==id);
                            if(deleting is null || request.Confirmation is {} consent && (!ReferenceEquals(consent,previousOffer) || !consent.TryConsume()))
                            {
                                deleting=null;
                                progress?.Report(accepted with{Status="character-deletion-refused",Message="Reopen deletion for a character on the current roster."});continue;
                            }
                            deleteSent=request.Confirmation is not null;
                            deadlineTimer.Change(TimeSpan.FromSeconds(25),Timeout.InfiniteTimeSpan);
                            var packet=deleteSent?session.ConfirmCharacterDeletion(previousOffer!):session.RequestCharacterDeletion(id);
                            await stream.WriteAsync(packet,token);continue;
                        }
                        var draft=request.Draft;
                        if(draft is not null)
                        {
                            if(creationTicket is not {} ticket || accepted.Characters is not {Count:<3})
                            {
                                progress?.Report(accepted with{Status="character-creation-refused",Message="Reopen New character to get a fresh creation offer."});
                                continue;
                            }
                            if(accepted.CreationLimits?.Allows(draft)!=true)
                            {
                                progress?.Report(accepted with{Status="character-creation-refused",Message="The selected appearance or name is outside this server’s creation limits."});
                                continue;
                            }
                            creationTicket=null;creating=submitting=true;
                            deadlineTimer.Change(TimeSpan.FromSeconds(25),Timeout.InfiniteTimeSpan);
                            await stream.WriteAsync(session.CreateCharacter(ticket,draft),token);
                            continue;
                        }
                        creationTicket=null;
                        if(accepted.Characters is {Count:<3})
                        {
                            creating=true;deadlineTimer.Change(TimeSpan.FromSeconds(25),Timeout.InfiniteTimeSpan);
                            await stream.WriteAsync(session.OpenCharacterCreator(),token);
                        }
                        continue;
                    }
                }
                if (accepted != null && selectedId == 0 && deleting is null && !creating && accountEdit==AccountEdit.None && characterSelection != null
                    && (characterSelection.IsCompleted || await Task.WhenAny(pendingFrame, characterSelection) == characterSelection))
                {
                    var id = await characterSelection;
                    if (accepted.Characters == null || !accepted.Characters.Any(c => c.Id == id))
                        throw new InvalidDataException("Select a character returned by this session.");
                    selectedId = id;
                    deadlineTimer.Change(TimeSpan.FromSeconds(25),Timeout.InfiniteTimeSpan);
                    await stream.WriteAsync(session.SelectCharacter(id, RandomNumberGenerator.GetInt32(2, 200)), token);
                }
                var frame = await pendingFrame;
                pendingFrame = null;
                var decoded = session.Decode(frame);
                try
                {
                    if (RechargedSession.IsSynchronizationRequest(decoded))
                    {
                        await stream.WriteAsync(session.Synchronize(), token);
                        if (!sent)
                        {
                            var login = session.Login(username, password);
                            try { await stream.WriteAsync(login, token); }
                            finally { CryptographicOperations.ZeroMemory(login); Array.Clear(username); Array.Clear(password); }
                            sent = true;
                        }
                        continue;
                    }
                    if (decoded[0] == 21 && decoded[1] == 1)
                    {
                        await stream.WriteAsync(session.AnswerKeepalive(decoded), token);
                        continue;
                    }
                    if(accountEdit!=AccountEdit.None && decoded[0]==2 && decoded[1]==40)
                    {
                        var code=decoded.Length>=4?EoWire.Number(decoded.AsSpan(2,2)):-1;
                        var (status,message)=(accountEdit,code) switch
                        {
                            (AccountEdit.Password,5)=>("password-refused","The account name or current password did not match."),
                            (AccountEdit.Password,6)=>("password-changed","Password changed. Use your new password the next time you sign in."),
                            (AccountEdit.Email,9)=>("email-refused","The current recovery email did not match."),
                            (AccountEdit.Email,10)=>("email-changed","The server confirmed your new recovery email."),
                            _=>throw new InvalidDataException("Unexpected account-change result.")
                        };
                        accountEdit=AccountEdit.None;deadlineTimer.Change(Timeout.InfiniteTimeSpan,Timeout.InfiniteTimeSpan);
                        if(rosterRefreshDeferred){progress?.Report(accepted!);rosterRefreshDeferred=false;}
                        progress?.Report(accepted! with{Status=status,Message=message});
                        continue;
                    }
                    if(sent && accepted == null && RechargedServerNotice.Parse(decoded) is {} serverNotice)
                    {
                        notice=serverNotice;
                        pendingResponse=new("login-pending",serverNotice.Message,true,decoded[0],decoded[1],decoded.Length);
                        progress?.Report(pendingResponse);
                        // A dialog is not an authentication result. Keep reading for
                        // Account/Agree under the existing deadline, without resending login.
                        continue;
                    }
                    if(accepted is not null && deleting is not null && !deleteSent && decoded[0]==21 && decoded[1]==50)
                    {
                        // Windows 59fa5b..59fb26: ticket short followed by the target character id.
                        bool matches=decoded.Length==8 && EoWire.Number(decoded.AsSpan(4,4))==deleting.Id && EoWire.Number(decoded.AsSpan(2,2))>0;
                        deleteOffer=matches?new(deleting,EoWire.Number(decoded.AsSpan(2,2))):null;
                        deleting=null;deadlineTimer.Change(Timeout.InfiniteTimeSpan,Timeout.InfiniteTimeSpan);
                        progress?.Report(accepted with{Status=matches?"character-deletion-offered":"character-deletion-refused",
                            Message=matches?"Confirm character deletion.":"Server deletion offer did not match the selected character.",Deletion=deleteOffer});
                        continue;
                    }
                    if(accepted is not null && deleting is not null && decoded[0]==2 && decoded[1]==50)
                    {
                        if(decoded.Length<4)throw new InvalidDataException("Incomplete character deletion reply.");
                        int code=EoWire.Number(decoded.AsSpan(2,2));
                        if(deleteSent && code==6)
                        {
                            if(decoded.Length==4)return accepted with{Status="character-deleted",Message="The server confirmed deletion. Sign in again to refresh the roster."};
                            var replacement=RechargedCharacters.ParseUpdate(decoded);
                            if(replacement.Any(c=>c.Id==deleting.Id))throw new InvalidDataException("Character remains on the returned roster.");
                            accepted=accepted with{Characters=replacement,Message="Character deleted. Your roster has been updated."};
                            progress?.Report(accepted);
                        }
                        else progress?.Report(accepted with{Status="character-deletion-refused",Message=$"The server declined deletion (response {code})."});
                        deleting=null;deleteSent=false;deleteOffer=null;
                        deadlineTimer.Change(Timeout.InfiniteTimeSpan,Timeout.InfiniteTimeSpan);continue;
                    }
                    if(accepted is not null && selectedId==0 && decoded.Length>=4 && decoded[0]==2 && decoded[1]==50 &&
                        profile.WireVersion==RechargedWireVersion.Current0459 && EoWire.Number(decoded.AsSpan(2,2)) is 5 or 6 && decoded.Length>4)
                    {
                        var roster=RechargedCharacters.ParseUpdate(decoded);
                        accepted=accepted with{Characters=roster,Message="The server updated your characters."};
                        creating=submitting=false;creationTicket=null;deleteOffer=null;
                        if(accountEdit!=AccountEdit.None){rosterRefreshDeferred=true;continue;}
                        deadlineTimer.Change(Timeout.InfiniteTimeSpan,Timeout.InfiniteTimeSpan);
                        progress?.Report(accepted);continue;
                    }
                    if(creating && selectedId==0 && decoded[0]==2 && decoded[1]==50)
                    {
                        if(decoded.Length<4)throw new InvalidDataException("Incomplete character-creation response.");
                        var resultCode=EoWire.Number(decoded.AsSpan(2,2));
                        if(submitting && resultCode==5)
                            return accepted! with{Status="character-created",Message="The server confirmed creation. Sign in again to refresh your characters."};
                        var offered=!submitting && resultCode>=10;
                        bool nameRefused=submitting && resultCode is 1 or 4 or 7 or 8 or 9;
                        creationTicket=offered?resultCode:null;
                        creating=submitting=false;deadlineTimer.Change(Timeout.InfiniteTimeSpan,Timeout.InfiniteTimeSpan);
                        progress?.Report(accepted! with {
                            Status=offered?"character-creation-offered":"character-creation-refused",
                            CanReviseCharacterName=nameRefused,
                            Message=offered?"The server opened character design.":resultCode switch
                            {
                                1=>"That character name is already taken. Choose another name.",
                                2 or 3=>"This account already has three characters.",
                                4=>"The server did not approve that character name. Choose another name.",
                                7=>"That character name has already been claimed. Choose another name.",
                                8=>"That character name requires verification. Choose another name or contact server support.",
                                9 when decoded.Length>=5 && char.IsAsciiLetterOrDigit((char)decoded[4])=>
                                    $"That character name repeats ‘{(char)decoded[4]}’ too often. Choose another name.",
                                9=>"That character name repeats a character too often. Choose another name.",
                                _=>$"Character creation was declined (response {resultCode})."
                            }
                        });
                        continue;
                    }
                    if (sent && accepted == null && RechargedLoginReply.Parse(decoded) is { } reply)
                    {
                        if (reply.Status != "login-accepted") return reply;
                        try { reply = reply with { Characters = RechargedCharacters.Parse(decoded) }; }
                        catch (InvalidDataException ex)
                        {
                            // Only structural lengths and a fixed parser error; never packet contents.
                            var lengths = new List<int>();
                            var length = 0;
                            foreach (var b in decoded.Skip(2))
                            {
                                if (b == 255) { lengths.Add(length); length = 0; }
                                else length++;
                            }
                            lengths.Add(length);
                            return reply with { Message = $"Sign-in accepted; character parsing stopped: {ex.Message} Field lengths: {string.Join(",", lengths)}. Connection closed." };
                        }
                        if (selectSingleCharacter)
                        {
                            if (reply.Characters?.Count != 1)
                                return reply with { Status = "selection-needs-choice", Message = "Exactly one character is required for this diagnostic." };
                            accepted = reply;
                            selectedId = reply.Characters[0].Id;
                            deadlineTimer.Change(TimeSpan.FromSeconds(25),Timeout.InfiniteTimeSpan);
                            await stream.WriteAsync(session.SelectCharacter(reply.Characters[0].Id,
                                RandomNumberGenerator.GetInt32(2, 200)), token);
                            continue;
                        }
                        if (progress == null && characterSelection == null) return reply;
                        accepted = reply with { Message = "Connected. Choose a character to enter the world." };
                        progress?.Report(accepted);
                        deadlineTimer.Change(Timeout.InfiniteTimeSpan,Timeout.InfiniteTimeSpan);
                        continue;
                    }
                    if (accepted != null && selectedId != 0)
                    {
                        // Server updates can interleave with selection (observed 17/70).
                        // Only the welcome opcode is a selection result. Keep reading under
                        // the selection deadline; never close on an unrelated update.
                        if (decoded[0] != 2 || decoded[1] != 30) continue;
                        if (decoded.Length < 3) throw new InvalidDataException("Truncated character selection result.");
                        // Current handler 0x592626 reads a one-byte result; 1 takes the welcome path.
                        var confirmed = EoWire.Number(decoded.AsSpan(2, 1)) == 1;
                        var welcome = confirmed ? RechargedWelcome.Parse(decoded, selectedId, session.WireVersion) : null;
                        if (welcome != null && worldSession != null)
                        {
                            deadlineTimer.Change(Timeout.InfiniteTimeSpan,Timeout.InfiniteTimeSpan);
                            var worldResult = await worldSession(stream,session,welcome,token);
                            return worldResult with { Characters = accepted.Characters, Welcome = welcome };
                        }
                        return new(confirmed ? "selection-accepted" : "selection-rejected",
                            confirmed ? $"Character selected. Map {welcome!.MapId} received; diagnostic connection closed before world entry."
                                : "The server did not accept character entry. Please reconnect and try again.",
                            true, decoded[0], decoded[1], decoded.Length) { Characters = accepted.Characters, Welcome = welcome };
                    }
                    // Keep the authenticated roster alive across unrelated server updates.
                    if (accepted != null) continue;
                    if(sent)
                    {
                        pendingResponse=new("login-pending","Waiting for sign-in confirmation.",true,decoded[0],decoded[1],decoded.Length);
                        continue;
                    }
                    return new("pre-login-response","An unsupported response arrived before sign-in. Credentials were not sent.",
                        true,decoded[0],decoded[1],decoded.Length);
                }
                finally { CryptographicOperations.ZeroMemory(decoded); CryptographicOperations.ZeroMemory(frame); }
            }
            if(sent && accepted == null)return Unconfirmed(SessionFailureCause.SignInResponseLimit, "Sign-in confirmation did not arrive within the response limit. The connection is now closed.");
            return new("packet-limit", "The connection reached its packet limit and stopped.", acknowledged, null, null, 0);
        }
        catch(Exception e) when(accountEdit!=AccountEdit.None && e is IOException or InvalidDataException or OperationCanceledException or SocketException)
        {
            if(accountEdit==AccountEdit.Email)return new("email-change-uncertain","The recovery email change was sent, but the server did not confirm it. Check the account before trying again.",true,null,null,0);
            return new("password-change-uncertain","The server did not confirm the change. Try signing in with the new password before requesting another change.",true,null,null,0);
        }
        catch(Exception e) when(deleteSent && e is IOException or InvalidDataException or OperationCanceledException)
        {
            return new("character-deletion-uncertain","Deletion was submitted. Sign in again to check the roster before trying again.",true,null,null,0);
        }
        catch(Exception e) when(submitting && e is IOException or InvalidDataException or OperationCanceledException)
        {
            return new("character-creation-uncertain","Character creation was submitted. Sign in again to check your roster before trying again.",true,null,null,0);
        }
        catch (OperationCanceledException) when (!callerToken.IsCancellationRequested && sent && accepted == null)
        {
            return Unconfirmed(SessionFailureCause.SignInTimeout, "Sign-in confirmation timed out. The connection is now closed.");
        }
        catch (OperationCanceledException) when (!callerToken.IsCancellationRequested && selectedId != 0)
        {
            return new("selection-timeout", "World entry timed out. Please reconnect and try again.",
                acknowledged, null, null, 0) { Characters = accepted?.Characters };
        }
        catch (EndOfStreamException)
        {
            if(sent && accepted == null && pendingResponse != null)
                return Unconfirmed(SessionFailureCause.SignInConnectionClosed, "The server closed the connection before confirming sign-in.");
            return new("login-closed", accepted != null ? "The authenticated connection closed. Sign in again to reconnect." : sent ? "The server closed the connection after sign-in. This does not establish that the password was incorrect."
                : "The connection closed before credentials were sent.", acknowledged, null, null, 0)
                { StartupRetryable = !sent && notice is null };
        }
        finally
        {
            timeout.Cancel();
            if (pendingFrame != null)
            {
                try { await pendingFrame; } catch (Exception) { /* Observe canceled outstanding read. */ }
            }
            Array.Clear(username); Array.Clear(password);
        }
        SessionCheckResult Unconfirmed(SessionFailureCause cause, string reason) => new("login-unconfirmed",
            notice is null ? reason : $"{notice.Message}\n{reason}",acknowledged,
            pendingResponse?.Action,pendingResponse?.Family,pendingResponse?.ResponseBytes??0) { FailureCause = cause };
    }
}
