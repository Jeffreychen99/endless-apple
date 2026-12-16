using Endless.Apple.Protocol;

internal static class EnvironmentalHitTests
{
    internal static async Task<int> RunAsync()
    {
        var checks=0;
        void Check(bool ok,string message){if(!ok)throw new Exception(message);checks++;}
        byte[] Number(int value,int width)=>EoWire.Number(value,width);
        byte[] Hit(int id,int kind,int damage,int percent)=>[36,13,..Number(id,2),..Number(kind,1),..Number(damage,3),..Number(percent,1)];
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        using var peer=new SyntheticPeerStream();
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var clock=new ManualTimeProvider();
        var authoredWeather=new MapWeather(6,1);
        var world=new RechargedWorldState(42,timeProvider:clock){DesktopActorTiming=true,AuthoredMapWeather=()=>authoredWeather};
        void Send(byte[] raw)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(raw,world.Entered?20:6,true)));
        void Seed(byte action,byte family,byte[] body)
        {
            var wire=RechargedIdentifiers0459.Outgoing(action,family);
            Send([wire.Action,wire.Family,..body]);
        }
        var actor=Enumerable.Repeat((byte)1,52).ToArray();
        Number(42,2).CopyTo(actor,0);Number(100,3).CopyTo(actor,18);Number(100,3).CopyTo(actor,21);
        Seed(13,224,[.."Preview"u8.ToArray(),255,..actor,255]);
        Seed(241,226,[..Number(0,2),..Number(70,2)]);
        Seed(5,30,[3,4,1,254,254,1,254,254,1,255]);
        var stage=0;
        void Update(RechargedWorldState state)
        {
            if(!state.Entered || state.Player is not {} own)return;
            if(stage==0)
            {
                Check(state.Weather==authoredWeather,"initial scene uses authored weather before a server update");
                stage=1;
                Send([20,42,4,5,1]);
                Send(Hit(42,1,9,91));
            }
            else if(stage==1 && own.Hits.Count==1)
            {
                Check(own.Hp==100 && own.HealthPercent==91 && own.Hits[0] is {Damage:9,DisplayZero:false},
                    "short environmental receipt displays damage without inventing local HP");
                Check(state.EnvironmentalTint is {Kind:1} &&
                    state.TakeGameplaySounds().SequenceEqual(new[]{58}),"kind one displays the green tint and plays the original cue");
                stage=2;
                Send([..Hit(42,3,0,82),255]); // Incomplete authoritative tail.
                Send([..Hit(42,3,0,82),..Number(82,3),..Number(44,3)]);
            }
            else if(stage==2 && own.Hp==82)
            {
                Check(own.Tp==44 && own.HealthPercent==82 && own.Hits.Count==2 && own.Hits[^1] is {Damage:0,DisplayZero:true},
                    "long receipt applies absolute local vitals and keeps frost zero numeric");
                Check(state.Weather.Kind==4 && state.FrostPulseMilliseconds is not null &&
                    state.TakeGameplaySounds().SequenceEqual(new[]{89}),"only a valid frost hit starts the pulse and cue");
                Check(own.HealthBarUntilMilliseconds==RechargedWorldState.ActorTickDeadline(own.Hits[^1].StartedMilliseconds,800),
                    "environmental health bar uses eight desktop actor ticks");
                Check(state.EnvironmentalTint is {Kind:3},"frost replaces the environmental tint");
                clock.AdvanceTo(1200);
                Check(state.EnvironmentalTint is null,"the environmental tint expires after twelve actor ticks");
                stage=3;Send([20,42,4,1,1]);
            }
            else if(stage==3 && !state.Weather.Active)
            {
                Check(state.Weather==default,"explicit server clear masks authored weather");
                Check(state.Apply([3,216,3,..Number(250,2),..Number(0,2),..Number(0,2),..Number(164,3),..Number(42,2)]),
                    "fixture begins a destination transition");
                authoredWeather=new(7,2);
                var completion=Enumerable.Repeat((byte)1,19).ToArray();
                completion[0]=22;completion[1]=216;completion[2]=3;
                Number(250,2).CopyTo(completion,3);
                Check(state.Apply(completion) && state.Weather==authoredWeather,"zero completion weather uses the new map's authored values");
                stage=4;stop.Cancel();
            }
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Update,stop.Token,tick:Update);}
        catch(OperationCanceledException) when(stage==4){}
        Check(stage==4,"synthetic environmental exchange completed");
        return checks;
    }
}
