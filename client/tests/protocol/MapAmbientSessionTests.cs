using Endless.Apple.Protocol;

internal static class MapAmbientSessionTests
{
    internal static async Task<int> RunAsync()
    {
        int checks=0;void Check(bool ok,string reason){if(!ok)throw new Exception(reason);checks++;}
        byte[] packet=[27,19,..EoWire.Number(7,1)];RechargedIdentifiers0459.NormalizeIncoming(packet);
        Check(packet[0]==35 && packet[1]==106,"official ambient variant maps to its own domain handler");
        var world=new RechargedWorldState(42);using var peer=new SyntheticPeerStream();
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        void Send(byte[] p)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(p,world.Entered?20:6,true)));
        var enter=RechargedIdentifiers0459.Outgoing(5,30);
        Send([enter.Action,enter.Family,3,4,1,254,254,1,254,254,1,255]);
        var sent=false;var finished=false;
        void Update(RechargedWorldState s)
        {
            if(!s.Entered)return;
            if(!sent){sent=true;Send([27,19,..EoWire.Number(7,1)]);return;}
            if(s.AmbientVariant!=7)return;
            Check(s.WorldLightPhase==0,"ambient selector does not alter daylight phase");
            s.AmbientVariantSounds=variant=>[new(variant+1,1){Bank=WorldSoundBank.Client}];
            s.Apply([35,106]);Check(s.AmbientVariant==7,"truncated selector preserves confirmation");
            s.Apply([35,106,..EoWire.Number(0,1)]);Check(s.AmbientVariant==0,"zero is a real confirmed selector");
            s.Apply([35,106,..EoWire.Number(31,1)]);Check(s.AmbientVariant==31,"retain complete byte; modulo16 belongs to effect condition");
            Check(s.TakeMechanismSoundCues() is [{Id:1,Bank:WorldSoundBank.Client},{Id:32,Bank:WorldSoundBank.Client}],
                "only valid selector packets admit cues, in receipt order");
            byte[] mechanism=[16,41,..EoWire.Number(4,1),..EoWire.Number(1,1),..EoWire.Number(2,1),..EoWire.Number(30,2)];
            RechargedIdentifiers0459.NormalizeIncoming(mechanism);
            Check(mechanism[0]==21 && mechanism[1]==215,"official mechanism normalization");
            var admissions=0;s.MechanismSound=(id,activation)=>{admissions++;return new WorldSoundCue(id,1){Bank=WorldSoundBank.Switch};};
            Check(s.Apply(mechanism) && s.MapMechanismStates[4]==new MapMechanismState(true,2,30),"mechanism state reaches current session");
            Check(s.MapSwitchValues.Span[4]==0,"physical state does not overwrite numeric switches");
            Check(s.TakeMechanismSoundCues() is [{Id:4,Bank:WorldSoundBank.Switch}],"validated update queues original-bank sound");
            Check(s.TakeMechanismSoundCues().Length==0,"cue drains exactly once");
            Check(!s.Apply([21,215,..EoWire.Number(4,1),..EoWire.Number(1,1)]) && admissions==1,"truncated receipt cannot sound");
            for(var i=0;i<40;i++)s.Apply(mechanism);
            Check(s.TakeMechanismSoundCues().Length==32,"duplicate confirmations sound but queue remains bounded");
            finished=true;stop.Cancel();
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Update,stop.Token,tick:Update);}
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        Check(finished,"synthetic session delivered official ambient packet");
        return checks;
    }
}
