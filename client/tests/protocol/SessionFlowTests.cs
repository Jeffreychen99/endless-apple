using Endless.Apple.Protocol;

internal static class SessionFlowTests
{
    public static async Task<int> RunAsync()
    {
        var assertions = 0;
        void Check(bool condition, string description)
        {
            if (!condition) throw new Exception(description);
            assertions++;
        }

        using (var refusal = new DuplexFixture(EoWire.Frame([255,255,4])))
        {
            var account="testuser".ToCharArray();var secret="TestOnly123".ToCharArray();
            var result=await RechargedLogin.TestStreamAsync(refusal,ServerProfile.Official,"123456789",account,secret,default);
            Check(result.Status=="rejected" && refusal.Writes.Count==1,"current initialization refusal sends no credentials or follow-up requests");
            Check(account.All(c=>c==0) && secret.All(c=>c==0),"current refusal clears credentials");
            Check(!result.StartupRetryable,"explicit initialization refusal must not become a retryable EOF");
        }
        using (var closed = new DuplexFixture([]))
        {
            var result = await RechargedLogin.TestStreamAsync(closed,ServerProfile.Official,"123456789",
                "testuser".ToCharArray(),"TestOnly123".ToCharArray(),default);
            Check(result.Status=="login-closed" && result.StartupRetryable && closed.Writes.Count==1,
                "EOF before initialization is a retryable connection loss, with no sign-in write");
        }
        // Fragment every read. Writes are kept separately from simulated server input.
        byte[] initial = [255,255,2,8,9,7,254,8,254,43,254,2,254,254,4];
        byte[] Server(byte[] body) => EoWire.Frame(RechargedSession.Transform(body, 6, true));
        using (var closed = new DuplexFixture(EoWire.Frame(initial)))
        {
            var result = await RechargedLogin.TestStreamAsync(closed,ServerProfile.Official with {Patch=57},"123456789",
                "testuser".ToCharArray(),"TestOnly123".ToCharArray(),default);
            Check(result.Status=="login-closed" && result.StartupRetryable && closed.Writes.Count==2,
                "EOF after initialization but before sign-in remains safely retryable");
        }
        using (var stream = new DuplexFixture([.. EoWire.Frame(initial), .. Server([244,3,1]), .. Server([21,1,6,113,254,254,254,4])]))
        {
            var result = await RechargedSession.CheckStreamAsync(stream, ServerProfile.Official with { Patch=57 }, "123456789", default, watch: true);
            Check(result.Status == "session-closed", "EOF after keepalive must not claim a sustained connection");
            Check(stream.Writes.Count == 4, "init, acknowledgement, synchronization and keepalive only");
            var challenge = EoWire.Number(stream.Writes[0].AsSpan(11, 3));
            var parameter = 7 + challenge % 11;
            byte[] Body(int index) => RechargedSession.Transform(stream.Writes[index].AsSpan(2), parameter, false);
            Check(Body(1)[..3].SequenceEqual(new byte[] {3,1,8}), "acknowledgement begins sequence at seven");
            Check(Body(2).SequenceEqual(new byte[] {244,3,9,107}), "synchronization uses next sequence");
            Check(Body(3).SequenceEqual(new byte[] {241,1,19,107}), "keepalive sequence base replaces old base and preserves counter");
        }
        using (var stream = new DuplexFixture(EoWire.Frame([255,255,3,2])))
        {
            var result = await RechargedSession.CheckStreamAsync(stream, ServerProfile.Official with { Patch=57 }, "123456789", default);
            Check(result.Status == "rejected" && stream.Writes.Count == 1, "init rejection sends no acknowledgement");
        }
        using (var stream = new DuplexFixture([.. EoWire.Frame(initial), .. Server([99,99,1])]))
        {
            var result = await RechargedSession.CheckStreamAsync(stream, ServerProfile.Official with { Patch=57 }, "123456789", default, watch: true);
            Check(result.Status == "session-response" && stream.Writes.Count == 2, "unknown packet is reported without speculative reply");
        }
        using (var stream = new DuplexFixture([.. EoWire.Frame(initial), .. Server([21,1,1,1,254,254,254,1])]))
        {
            try
            {
                await RechargedSession.CheckStreamAsync(stream, ServerProfile.Official with { Patch=57 }, "123456789", default, watch: true);
                throw new Exception("malformed keepalive was accepted");
            }
            catch (InvalidDataException) { Check(stream.Writes.Count == 2, "invalid keepalive sends no reply"); }
        }
        byte[] notice=[35,3,.."Connection notice"u8.ToArray(),255,.."Please wait."u8.ToArray(),255,..EoWire.Number(5,2)];
        using (var stream = new DuplexFixture([.. EoWire.Frame(initial), .. Server([244,3,1]), .. Server([244,3,1]), .. Server(notice)]))
        {
            var account = "testuser".ToCharArray();
            var secret = "TestOnly123".ToCharArray();
            var result = await RechargedLogin.TestStreamAsync(stream, ServerProfile.Official with { Patch=57 }, "123456789", account, secret, default);
            Check(result.Status == "login-unconfirmed" && result.FailureCause == SessionFailureCause.SignInConnectionClosed && result.Action == 35 && result.Family == 3 && result.Message.Contains("Please wait."), "server notice survives EOF without claiming authentication");
            Check(stream.Writes.Count == 5, "repeated synchronization does not resend credentials");
            var challenge = EoWire.Number(stream.Writes[0].AsSpan(11, 3));
            var login = RechargedSession.Transform(stream.Writes[3].AsSpan(2), 7 + challenge % 11, false);
            Check(login[..3].SequenceEqual(new byte[] {35,2,10}), "login opcode and sequence follow synchronization");
            byte[] expected = [.. RechargedCredentials.Encode("testuser", 123), 255,
                .. RechargedCredentials.Encode("TestOnly123", unchecked((byte)(challenge % 250 + 136))), 255];
            Check(login[3..].SequenceEqual(expected), "login uses initialization-derived password parameter and delimiters");
            Check(account.All(c => c == 0) && secret.All(c => c == 0), "credentials cleared after submission");
        }
        using (var stream = new DuplexFixture(EoWire.Frame([255,255,3,2])))
        {
            var account = "testuser".ToCharArray();
            var secret = "TestOnly123".ToCharArray();
            var result = await RechargedLogin.TestStreamAsync(stream, ServerProfile.Official with { Patch=57 }, "123456789", account, secret, default);
            Check(result.Status == "rejected" && stream.Writes.Count == 1, "rejected initialization never submits login");
            Check(secret.All(c => c == 0), "credentials cleared on rejection");
        }
        using (var stream = new DuplexFixture(EoWire.Frame([3,2,2,254])))
        {
            var account = "testuser".ToCharArray();
            var secret = "TestOnly123".ToCharArray();
            var result = await RechargedLogin.TestStreamAsync(stream, ServerProfile.Official with { Patch=57 }, "123456789", account, secret, default);
            Check(result.Status == "invalid-initialization", "unexpected first packet is a recoverable result");
            Check(stream.Writes.Count == 1 && !result.AcknowledgementSent, "unexpected initialization never sends credentials or acknowledgement");
            Check(account.All(c => c == 0) && secret.All(c => c == 0), "unexpected initialization clears credentials");
        }
        byte[] accepted = [3,2,2,254,2,254,2,254,13,2,254,2,254,2,254,255];
        Check(RechargedLoginReply.Parse(accepted)?.Status == "login-accepted", "accepted reply requires result one and complete numeric header");
        Check(RechargedLoginReply.Parse([3,2,3,254])?.Status == "login-unrecognized-result", "other result codes do not imply success");
        Check(RechargedLoginReply.Parse([2,2,..EoWire.Number(5,2)])?.Status == "login-account-in-use", "duplicate session refusal is explicit, not authentication or takeover");
        Check(RechargedLoginReply.Parse([2,2,..EoWire.Number(4,2)]) == null, "unrelated account refusals retain unknown semantics");
        Check(RechargedLoginReply.Parse([99,99]) == null, "unrelated reply is not interpreted as login");
        foreach (var malformed in new byte[][] { [2,2], [3,2], [3,2,2,254], [3,2,2,254,255] })
        {
            try { RechargedLoginReply.Parse(malformed); throw new Exception("truncated login accepted"); }
            catch (InvalidDataException) { Check(true, "truncated accepted reply rejected"); }
        }
        byte[] stats = [.. EoWire.Number(42,4), .. Enumerable.Repeat((byte)1,22)];
        byte[] roster = [.. accepted, 2,255, .. System.Text.Encoding.ASCII.GetBytes("Testhero"),255,255,255, .. stats,255];
        var rosterResult = RechargedCharacters.Parse(roster);
        Check(RechargedServerNotice.Parse(notice) is {Title:"Connection notice",Text:"Please wait.",PresentationId:5},"server dialog decodes both text fields and presentation metadata");
        Check(RechargedServerNotice.Parse(notice[..^2])?.PresentationId==0,"server dialog supports omitted presentation metadata");
        Check(RechargedServerNotice.Parse(roster)==null,"account roster is not a server dialog");
        foreach(var malformed in new byte[][]{[35,3],[35,3,65,255],[..notice,1],[35,3,0,255,65,255],[35,3,255,255],[35,3,..Enumerable.Repeat((byte)65,1025),255,66,255]})
        {
            try{RechargedServerNotice.Parse(malformed);throw new Exception("Malformed notice accepted");}
            catch(InvalidDataException){Check(true,"malformed server dialog rejected");}
        }
        foreach(var current in new[]{false,true})
        {
            byte[] Encoded(byte[] body)
            {
                body=body.ToArray();
                if(current)
                {
                    body[0]=body[0] switch {244=>64,35=>30,21=>18,17=>15,_=>body[0]};
                    if(body[1]==70)body[1]=11;
                }
                return Server(body);
            }
            foreach(var kind in new[]{"update","notice","refusal","duplicate","closed"})
            {
                byte[] ending=kind switch {"closed"=>[],"refusal"=>Encoded([3,2,3,254]),"duplicate"=>Encoded([2,2,..EoWire.Number(5,2)]),_=>Encoded(roster)};
                using var fixture=new DuplexFixture([..EoWire.Frame(initial),..Encoded([244,3,1]),
                    ..Encoded([17,70,1]),..Encoded(notice),..Encoded([21,1,6,113,254,254,254,4]),..ending]);
                var updates=new List<SessionCheckResult>();
                // No progress callback for direct completion; otherwise accepted roster
                // stays connected until the fixture EOF, just like the phone's chooser.
                var account="testuser".ToCharArray();var secret="TestOnly123".ToCharArray();
                var result=await RechargedLogin.TestStreamAsync(fixture,ServerProfile.Official with {Patch=current?58:57},"123456789",account,secret,default,
                    kind=="notice"?new InlineProgress(updates.Add):null);
                Check(result.Status==(kind switch {"closed"=>"login-unconfirmed","refusal"=>"login-unrecognized-result","duplicate"=>"login-account-in-use","notice"=>"login-closed",_=>"login-accepted"}),"interleaved login updates retain explicit confirmation/refusal/EOF semantics");
                Check(!result.StartupRetryable,"sign-in outcomes and server notices are never pre-credential EOF retries");
                Check(fixture.Writes.Count==5,"intervening notices do not resend credentials or stop keepalive replies");
                Check(account.All(c=>c==0)&&secret.All(c=>c==0),"interleaved login clears credentials");
                if(kind=="notice")Check(updates.Count==2 && updates[0].Status=="login-pending" && updates[0].Characters==null && updates[1].Status=="login-accepted","a server notice cannot expose roster or imply authentication");
                if(kind=="closed")Check(result.Characters==null && result.Message.Contains("Please wait."),"closed unconfirmed login preserves server notice without character access");
            }
        }
        Check(rosterResult.Count == 1 && rosterResult[0].Id == 42 && rosterResult[0].Name == "Testhero", "character record extracts name and id");
        Check(RechargedCharacters.Parse([.. accepted,1,255]).Count == 0, "zero characters supported");
        foreach (var malformed in new byte[][] { roster[..^15], [.. roster,1] })
        {
            try { RechargedCharacters.Parse(malformed); throw new Exception("invalid roster accepted"); }
            catch (InvalidDataException) { Check(true, "invalid roster rejected"); }
        }
        using (var stream = new DuplexFixture([.. EoWire.Frame(initial), .. Server([244,3,1]), .. Server(roster), .. Server([21,1,6,113,254,254,254,4])]))
        {
            SessionCheckResult? update = null;
            var result = await RechargedLogin.TestStreamAsync(stream, ServerProfile.Official with { Patch=57 }, "123456789",
                "testuser".ToCharArray(), "TestOnly123".ToCharArray(), default,
                new InlineProgress(value => update = value));
            Check(update?.Status == "login-accepted" && update.Characters?.Count == 1, "authenticated roster published while connection remains open");
            Check(stream.Writes.Count == 5, "authenticated session continues answering keepalive without resending login");
            Check(result.Status == "login-closed", "authenticated EOF closes cleanly");
        }
        // A character selection screen can outlive the old diagnostic packet budget.
        using (var stream = new DuplexFixture([.. EoWire.Frame(initial), .. Server([244,3,1]), .. Server(roster),
            .. Enumerable.Range(0,2050).SelectMany(_ => Server([21,1,6,113,254,254,254,4]))]))
        {
            var result = await RechargedLogin.TestStreamAsync(stream, ServerProfile.Official with { Patch=57 }, "123456789",
                "testuser".ToCharArray(), "TestOnly123".ToCharArray(), default,
                new InlineProgress(_ => { }));
            Check(result.Status == "login-closed", "authenticated roster has no diagnostic packet limit");
            Check(stream.Writes.Count == 2054, "every keepalive answered during prolonged character selection");
        }
        Check(RechargedCharacters.Parse(roster[..^1]).Count == 1, "official reader permits final field without delimiter");
        byte[] extendedCount = [.. accepted,2,1,1,255, .. roster[(accepted.Length + 2)..]];
        Check(RechargedCharacters.Parse(extendedCount).Count == 1, "official reader uses first count byte and skips remaining header");
        byte[] liveLayout = [.. accepted,101,1,255,
            .. System.Text.Encoding.ASCII.GetBytes("Examplehero"),255,
            .. System.Text.Encoding.ASCII.GetBytes("ExampleX"),255,
            .. System.Text.Encoding.ASCII.GetBytes("ExampleXX"),255,
            .. stats,1,1,1,1,1,255];
        Check(liveLayout.Length == 82, "regression matches observed 82-byte response shape");
        Check(RechargedCharacters.Parse(liveLayout).Single().Name == "Examplehero", "large count does not reject populated character slots");
        byte[] portraitStats=[..EoWire.Number(42,4),..EoWire.Number(12,2),2,6,4,3,1,1,1,
            ..Enumerable.Range(1,9).SelectMany(n=>EoWire.Number(n,2))];
        var portraitRoster=RechargedCharacters.Parse([..accepted,2,255,(byte)'A',255,255,255,..portraitStats,255]);
        var portrait=portraitRoster.Single().Appearance!;
        Check(portrait.Gender==1 && portrait.HairStyle==5 && portrait.HairColor==3 && portrait.Skin==2,
            "selection appearance uses official record offsets");
        Check(portrait.Equipment.SequenceEqual(Enumerable.Range(1,9)), "selection equipment shorts decoded");
        Check(rosterResult[0].Appearance==null,"short legacy character record does not invent appearance");
        byte[] welcome = [2,30,2,1,1, .. EoWire.Number(12,2), .. EoWire.Number(42,4),
            .. EoWire.Number(7,2),1, .. EoWire.Number(10,2), .. EoWire.Number(11,2), .. EoWire.Number(1200,3)];
        Check(RechargedWelcome.Parse(welcome, 42).MapId == 7, "welcome prefix identifies map");
        var welcomeStats=Enumerable.Repeat((byte)1,94).ToArray();
        welcomeStats[7]=2;
        EoWire.Number(60,2).CopyTo(welcomeStats,28);EoWire.Number(100,2).CopyTo(welcomeStats,30);
        "AB "u8.CopyTo(welcomeStats.AsSpan(1,3));
        EoWire.Number(12345,4).CopyTo(welcomeStats,12);
        var populated=RechargedWelcome.Parse([..welcome,255,65,255,255,..welcomeStats,255],42,RechargedWireVersion.Current0459);
        Check(populated.UsageMinutes==12345,"current welcome play-time counter");
        Check(populated.GuildTag=="AB ","welcome retains the server guild tag including its third byte");
        Check(populated.Experience is {Total:1,Award:0} && populated.Stamina==60 && populated.MaxStamina==100,"welcome progression comes from numeric stats, not appearance");
        Check(RechargedWelcome.Parse(welcome,42).Experience is null,"unknown welcome layout does not invent progression");

        foreach (var invalid in new[] { welcome[..^1], welcome })
        {
            try { RechargedWelcome.Parse(invalid, 999); throw new Exception("invalid welcome accepted"); }
            catch (InvalidDataException) { Check(true, "truncated or mismatched welcome rejected"); }
        }
        using (var stream = new DuplexFixture([.. EoWire.Frame(initial), .. Server([244,3,1]), .. Server(roster),
            .. Server([21,1,6,113,254,254,254,4]), .. Server(welcome)]))
        {
            var selection = new TaskCompletionSource<int>();
            var result = await RechargedLogin.TestStreamAsync(stream, ServerProfile.Official with { Patch=57 }, "123456789",
                "testuser".ToCharArray(), "TestOnly123".ToCharArray(), default,
                new InlineProgress(_ => selection.SetResult(42)), characterSelection: selection.Task);
            Check(result.Status == "selection-accepted" && result.Welcome?.MapFileSize == 1200,
                "UI selection receives validated welcome");
            Check(stream.Writes.Count == 6, "one selection and continued keepalive after login");
            var challenge = EoWire.Number(stream.Writes[0].AsSpan(11,3));
            var key = 7 + challenge % 11;
            var request = RechargedSession.Transform(stream.Writes[4].AsSpan(2), key, false);
            Check(request[0] == 35 && request[1] == 30 && EoWire.Number(request.AsSpan(3,4)) == 42,
                "selection sends only roster-owned character");
            var modifier = EoWire.Number(request.AsSpan(7,1));
            var keepalive = RechargedSession.Transform(stream.Writes[5].AsSpan(2), key + modifier, false);
            Check(keepalive[0] == 241 && keepalive[1] == 1, "post-selection keepalive uses advanced key");
        }
        // A map update may arrive before the welcome. It is not a selection refusal.
        byte[] mapUpdate = [17,70, .. EoWire.Number(7,2), .. EoWire.Number(1,2)];
        foreach (var automatic in new[] { false, true })
        {
            using var stream = new DuplexFixture([.. EoWire.Frame(initial), .. Server([244,3,1]),
                .. Server(roster), .. Server(mapUpdate), .. Server([99,99,1]),
                .. Server([21,1,6,113,254,254,254,4]), .. Server(welcome)]);
            var entered = false;
            var result = await RechargedLogin.TestStreamAsync(stream, ServerProfile.Official with { Patch=57 }, "123456789",
                "testuser".ToCharArray(), "TestOnly123".ToCharArray(), default,
                selectSingleCharacter: automatic, characterSelection: automatic ? null : Task.FromResult(42),
                worldSession: (_, _, received, _) =>
                {
                    entered = received.CharacterId == 42 && received.MapId == 7;
                    return Task.FromResult(new SessionCheckResult("world-test", "", true, null, null, 0));
                });
            Check(entered && result.Status == "world-test", "interleaved updates do not prevent world handoff");
            Check(stream.Writes.Count == 6, "interleaved updates neither resend selection nor interrupt keepalive");
        }
        foreach (var ending in new byte[][] { [], Server([2,30,3]) })
        {
            using var stream = new DuplexFixture([.. EoWire.Frame(initial), .. Server([244,3,1]),
                .. Server(roster), .. Server(mapUpdate), .. ending]);
            var result = await RechargedLogin.TestStreamAsync(stream, ServerProfile.Official with { Patch=57 }, "123456789",
                "testuser".ToCharArray(), "TestOnly123".ToCharArray(), default, selectSingleCharacter: true,
                worldSession: (_, _, _, _) => throw new Exception("Refusal or EOF must not enter world"));
            Check(result.Status == (ending.Length == 0 ? "login-closed" : "selection-rejected"),
                "unrelated update is not mistaken for success and explicit refusal terminates selection");
        }
        using (var stream = new DuplexFixture([.. EoWire.Frame(initial), .. Server([244,3,1]),
            .. Server(roster), .. Server(mapUpdate), .. Server([21,1,6,113,254,254,254,4])]))
        {
            var result = await RechargedLogin.TestStreamAsync(stream, ServerProfile.Official with { Patch=57 }, "123456789",
                "testuser".ToCharArray(), "TestOnly123".ToCharArray(), default, new InlineProgress(_ => { }));
            Check(result.Status == "login-closed" && stream.Writes.Count == 5,
                "roster waiting preserves connection and keepalive after unrelated updates");
        }
        using (var stream = new DuplexFixture([.. EoWire.Frame(initial), .. Server([244,3,1]), .. Server(roster)]))
        {
            try
            {
                await RechargedLogin.TestStreamAsync(stream, ServerProfile.Official with { Patch=57 }, "123456789",
                    "testuser".ToCharArray(), "TestOnly123".ToCharArray(), default,
                    characterSelection: Task.FromResult(999));
                throw new Exception("unowned selection accepted");
            }
            catch (InvalidDataException) { Check(stream.Writes.Count == 4, "unowned character never sent to server"); }
        }
        using(var quiet=new DuplexFixture([],holdOpen:true))
        {
            var clock=new ManualTimeProvider();
            using var caller=new CancellationTokenSource();
            var waiting=RechargedLogin.TestStreamAsync(quiet,ServerProfile.Official with {Patch=57},"123456789",
                "testuser".ToCharArray(),"TestOnly123".ToCharArray(),caller.Token,timeProvider:clock);
            clock.AdvanceTo(25000);
            try{await waiting;throw new Exception("silent handshake did not time out");}
            catch(OperationCanceledException)
            {
                Check(!caller.IsCancellationRequested,"inner handshake timeout is distinct from caller stop");
                Check(quiet.Writes.Count==1,"silent handshake timeout never sends credentials or retries a write");
            }
        }
        using(var quiet=new DuplexFixture([..EoWire.Frame(initial),..Server([244,3,1]),..Server(notice)],holdOpen:true))
        {
            var account="testuser".ToCharArray();var secret="TestOnly123".ToCharArray();
            var clock=new ManualTimeProvider();
            var waiting=RechargedLogin.TestStreamAsync(quiet,ServerProfile.Official with {Patch=57},"123456789",account,secret,default,timeProvider:clock);
            clock.AdvanceTo(25000);var result=await waiting;
            Check(result.Status=="login-unconfirmed" && result.FailureCause==SessionFailureCause.SignInTimeout && result.Message.Contains("timed out") && result.Message.Contains("Please wait."),"silent server times out with its notice instead of authentication");
            Check(clock.GetTimestamp()==25000 && quiet.Writes.Count==4,"login notice never resets the response deadline or resends credentials");
            Check(account.All(c=>c==0)&&secret.All(c=>c==0),"quiet sign-in clears credentials on timeout");
        }
        return assertions;
    }

    private sealed class InlineProgress(Action<SessionCheckResult> report) : IProgress<SessionCheckResult>
    {
        public void Report(SessionCheckResult value) => report(value);
    }

    private sealed class DuplexFixture(byte[] input,bool holdOpen=false) : Stream
    {
        private int position;
        public List<byte[]> Writes { get; } = [];
        public override bool CanRead => true;
        public override bool CanWrite => true;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => position; set => throw new NotSupportedException(); }
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            if(buffer.IsEmpty)return ValueTask.FromResult(0);
            if(position==input.Length)return holdOpen?new ValueTask<int>(WaitForCancel(token)):ValueTask.FromResult(0);
            buffer.Span[0] = input[position++];
            return ValueTask.FromResult(1);
        }
        private static async Task<int> WaitForCancel(CancellationToken token)
        {
            await Task.Delay(Timeout.Infinite,token);return 0;
        }
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            Writes.Add(buffer.ToArray());
            return ValueTask.CompletedTask;
        }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
