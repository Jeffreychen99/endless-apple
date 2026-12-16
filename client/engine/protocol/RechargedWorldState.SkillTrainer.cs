namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public WorldSkillTrainer? SkillTrainer {get;private set;}
    public string? SkillTrainerStatus {get;private set;}
    public bool SkillTrainerVisible=>!trainerDismissed;
    public bool SkillLearningPending=>trainerLearn is not null;
    public int SkillLearningResultRevision {get;private set;}
    public bool SkillLearningSucceeded {get;private set;}
    public bool SkillTrainerPending=>SkillLearningPending || trainerOpen is not null && trainerDeadline>0;
    public int? SkillTrainerEons=>TrainerCurrency(out _,out var amount)?amount:null;
    public Func<int,bool>? CanTeachSkill {private get;set;}
    public Func<WorldSkillOffer,string?>? SkillEligibility {private get;set;}
    private WorldCommand? trainerOpen,trainerLearn;
    private (int Npc,int Definition,int X,int Y,int PlayerX,int PlayerY,int Scene)? trainerAt;
    private WorldSkillOffer? learningOffer;
    private WorldSkill? forgettingSkill;
    private ItemDescriptor? learningCurrency;
    private int learningEons,trainerGeneration;
    private bool trainerOpenSent,trainerLearnSent,trainerDismissed=true,trainerContextUnknown;
    private bool trainerRequestedSkills,trainerRequestedProfile,trainerRequestedHistory;
    private long trainerDeadline;
    private bool TrainerReady=>TransferBaseReady && !OtherInventoryTransferBusy && Player is {Sitting:false};
    private bool TrainerContext=>trainerAt is {} at && at.Scene==SceneRevision && Player is {} p && p.X==at.PlayerX && p.Y==at.PlayerY
        && npcs.TryGetValue(at.Npc,out var n) && n.DefinitionId==at.Definition && n.X==at.X && n.Y==at.Y && n.DiedMilliseconds is null
        && CanTeachSkill?.Invoke(n.DefinitionId)==true;
    private bool TrainerCurrency(out ItemDescriptor? descriptor,out int amount)
    {
        descriptor=null;amount=0;var found=false;
        if(Inventory is null || InventoryUnsupported)return false;
        for(var i=0;i<Inventory.Entries.Count;i++)
        {
            var entry=Inventory.Entries[i];if(entry.ItemId!=1)continue;
            if(found || entry.Descriptor is null)return false;found=true;descriptor=entry.Descriptor;amount=entry.Amount;
        }
        return true;
    }
    public bool RequestSkillTrainer(int npcId)
    {
        if(!WorldNpc.IsAddressableInstance(npcId,worldWireVersion))return false;
        if(!TrainerReady || SkillLearningPending || trainerOpen is not null || trainerContextUnknown
            || Player is not {} p || !npcs.TryGetValue(npcId,out var npc) || npc.DiedMilliseconds is not null || CanTeachSkill?.Invoke(npc.DefinitionId)!=true)return false;
        var command=new WorldCommand(CommandKind.SkillTrainerOpen,npcId,Generation:trainerGeneration+1);
        if(!moves.Writer.TryWrite(command))return false;
        trainerGeneration++;CancelMovementIntent();Harvest.Cancel();trainerAt=(npc.Id,npc.DefinitionId,npc.X,npc.Y,p.X,p.Y,SceneRevision);
        trainerOpen=command;trainerOpenSent=false;trainerDismissed=false;SkillLearningSucceeded=false;SkillTrainer=null;SkillTrainerStatus="Loading trainer…";
        trainerRequestedSkills=trainerRequestedProfile=trainerRequestedHistory=false;trainerDeadline=NowMilliseconds+10000;return true;
    }
    public bool CanLearnSkill(WorldSkillOffer offer)=>!trainerDismissed && trainerOpen is null && !SkillLearningPending && !trainerContextUnknown
        && TrainerReady && TrainerContext && !SkillsPending && Skills is not null && SkillTrainer?.Offers.Any(o=>ReferenceEquals(o,offer))==true
        && !Skills.Entries.Any(s=>s.Id==offer.SkillId) && SkillEligibility is not null && SkillEligibility(offer) is null && TrainerCurrency(out _,out var amount) && amount>=offer.Cost;
    public bool RequestLearnSkill(WorldSkillOffer offer)
    {
        if(!CanLearnSkill(offer) || !TrainerCurrency(out var currency,out var amount))return false;
        var command=new WorldCommand(CommandKind.SkillLearn,offer.SkillId,Generation:trainerGeneration+1,Amount:SkillTrainer!.Context);
        if(!moves.Writer.TryWrite(command))return false;
        trainerGeneration++;CancelMovementIntent();Harvest.Cancel();trainerLearn=command;trainerLearnSent=false;learningOffer=offer;learningCurrency=currency;learningEons=amount;
        trainerDeadline=NowMilliseconds+10000;SkillLearningSucceeded=false;SkillTrainerStatus="Learning…";return true;
    }
    public bool CanForgetSkill(WorldSkill skill)=>!SkillLearningPending && ForgetSelectionCurrent(skill);
    private bool ForgetSelectionCurrent(WorldSkill skill)=>worldWireVersion==RechargedWireVersion.Current0459 &&
        !trainerDismissed && trainerOpen is null && !trainerContextUnknown && SkillTrainer is not null && TrainerReady && TrainerContext &&
        PendingSkillUse is null && !SkillsPending && Skills?.Entries.Any(entry=>ReferenceEquals(entry,skill))==true;
    public bool RequestForgetSkill(WorldSkill skill)
    {
        if(!CanForgetSkill(skill))return false;
        var command=new WorldCommand(CommandKind.SkillForget,skill.Id,Generation:trainerGeneration+1,Amount:SkillTrainer!.Context);
        if(!moves.Writer.TryWrite(command))return false;
        trainerGeneration++;CancelMovementIntent();Harvest.Cancel();
        trainerLearn=command;trainerLearnSent=false;forgettingSkill=skill;
        trainerDeadline=NowMilliseconds+10000;SkillLearningSucceeded=false;SkillTrainerStatus="Forgetting skill…";
        return true;
    }
    public void DismissSkillTrainer()
    {
        trainerDismissed=true;SkillTrainer=null;
        if(trainerLearn is not null && !trainerLearnSent)FinishSkillLearning(null);
        if(trainerOpen is not null && !trainerOpenSent){trainerOpen=null;trainerDeadline=0;}
        if(trainerOpen is null && trainerLearn is null)trainerAt=null;
    }
    private bool DispatchSkillTrainer(WorldCommand command,RechargedSession session,out byte[]? packet)
    {
        packet=null;
        if(command.Kind==CommandKind.SkillTrainerOpen)
        {
            if(trainerOpen!=command)return false;
            if(!TrainerReady || SkillLearningPending || !TrainerContext || trainerDismissed)
            {trainerOpen=null;trainerDeadline=0;SkillTrainerStatus="Trainer is no longer available.";return false;}
            trainerOpenSent=true;trainerDeadline=NowMilliseconds+10000;packet=session.OpenSkillTrainer(command.Value);return true;
        }
        if(trainerLearn!=command)return false;
        if(command.Kind==CommandKind.SkillForget)
        {
            if(forgettingSkill is not {} skill || command.Generation!=trainerGeneration ||
                command.Amount!=SkillTrainer?.Context || !ForgetSelectionCurrent(skill))
            {FailSkillLearning();return false;}
            trainerLearnSent=true;trainerDeadline=NowMilliseconds+10000;
            packet=session.ForgetSkill(command.Amount,skill.Id);return true;
        }
        if(learningOffer is not {} offer)return false;
        if(!TrainerReady || !TrainerContext || trainerDismissed || command.Generation!=trainerGeneration || SkillTrainer is not {} trainer || command.Amount!=trainer.Context
            || trainer.Offers.Any(o=>ReferenceEquals(o,offer))!=true || SkillsPending || Skills is null || Skills.Entries.Any(s=>s.Id==offer.SkillId) || SkillEligibility is null || SkillEligibility(offer) is not null
            || !TrainerCurrency(out var currency,out var amount) || currency!=learningCurrency || amount!=learningEons)
        {FailSkillLearning();return false;}
        trainerLearnSent=true;trainerDeadline=NowMilliseconds+10000;packet=session.LearnSkill(trainer.Context,offer.SkillId);return true;
    }
    private bool ApplySkillTrainer(ReadOnlySpan<byte> packet)
    {
        if(packet[0]==36 && trainerOpen is not null && trainerOpenSent)
        {
            try
            {
                var value=WorldSkillTrainer.Parse(packet);
                var visible=!trainerDismissed && trainerDeadline>0 && trainerAt?.Scene==SceneRevision && TrainerContext;
                SkillTrainer=visible?value:null;trainerContextUnknown=false;SkillTrainerStatus=visible?null:"Open the trainer to refresh.";
            }
            catch(InvalidDataException){SkillTrainer=null;trainerContextUnknown=true;SkillTrainerStatus="Trainer unavailable. Reconnect to try again.";}
            trainerOpen=null;trainerOpenSent=false;trainerDeadline=0;return true;
        }
        if(packet[0]==36 && SkillTrainer is {} currentTrainer && !trainerDismissed && !trainerContextUnknown && TrainerContext)
        {
            // A refreshed quote invalidates an unsent row/review even without a
            // second opening request. Never retain old prices as actionable.
            try
            {
                var value=WorldSkillTrainer.Parse(packet);
                if(value.Context!=currentTrainer.Context)throw new InvalidDataException("Trainer context changed.");
                SkillTrainer=value;SkillLearningSucceeded=false;SkillTrainerStatus=SkillLearningPending?SkillTrainerStatus:null;
            }
            catch(InvalidDataException)
            {trainerContextUnknown=true;SkillLearningSucceeded=false;SkillTrainerStatus="Trainer changed. Reconnect before learning.";}
            return true;
        }
        if(trainerLearn is null || !trainerLearnSent)return false;
        if(forgettingSkill is {} removed)
        {
            // Official 529728–529862: raw21/17 contains only the removed skill short.
            if(packet[0]!=27 || packet.Length!=4)return false;
            try
            {
                if(EoWire.Number(packet.Slice(2,2))!=removed.Id)return false;
                if(trainerAt?.Scene!=SceneRevision || Skills is not {} roster){FailSkillLearning();return true;}
                Skills=roster with {Entries=roster.Entries.Where(entry=>entry.Id!=removed.Id).ToArray()};
                FinishSkillLearning("Skill forgotten.");return true;
            }
            catch(InvalidDataException){FailSkillLearning();return true;}
        }
        if(learningOffer is not {} offer)return false;
        if(packet[0]==2)
        {
            // Official526acf..526c3f: result-short2 and class char refuses learning.
            try
            {
                if(packet.Length!=5 || EoWire.Number(packet.Slice(2,2))!=2)return false;
                var classId=EoWire.Number(packet.Slice(4,1));SetConfirmedClass(classId);
                if(Paperdoll?.PlayerId==playerId)Paperdoll=Paperdoll with {ClassId=classId};FinishSkillLearning("Your class cannot learn this skill.");return true;
            }
            catch(InvalidDataException){return false;}
        }
        if(packet[0]!=20)return false;
        try
        {
            var result=WorldSkillLearned.Parse(packet);if(result.SkillId!=offer.SkillId)return false;
            if(trainerAt?.Scene!=SceneRevision || !TrainerCurrency(out var currency,out var current) || currency!=learningCurrency
                || current!=learningEons && current!=learningEons-offer.Cost || offer.Cost>0 && result.Currency is null
                || result.Currency is {} confirmed && confirmed!=learningEons-offer.Cost)
                throw new InvalidDataException("Unmatched training currency result.");
            var bag=Inventory!;
            if(result.Currency is {} remaining && learningCurrency is {} identity)
                bag=bag.SetAmount(new(identity,remaining,bag.Weight)) with {WeightConfirmed=bag.WeightConfirmed};
            var now=NowMilliseconds;var known=Skills;
            var updated=known?.Entries.Where(s=>s.Id!=result.SkillId).ToList()??[];
            updated.Add(new(result.SkillId,0));
            if(updated.Count>1024)throw new InvalidDataException("Too many learned skills.");
            var roster=new WorldSkills(updated.ToArray(),known?.ReceivedMilliseconds??now);
            Inventory=bag;Skills=roster;SkillsStatus=null;
            if(SkillTrainer is {} trainer)SkillTrainer=trainer with {Offers=trainer.Offers.Where(o=>o.SkillId!=result.SkillId).ToArray()};
            FinishSkillLearning("Skill learned.",true);return true;
        }
        catch(InvalidDataException){FailSkillLearning();return true;}
    }
    private void FinishSkillLearning(string? status,bool learned=false)
    {
        if(trainerLearn is not null && status is not null)SkillLearningResultRevision++;
        SkillLearningSucceeded=learned;
        trainerLearn=null;trainerLearnSent=false;learningOffer=null;forgettingSkill=null;learningCurrency=null;learningEons=0;trainerDeadline=0;SkillTrainerStatus=status;
        if(trainerDismissed){SkillTrainer=null;trainerAt=null;}
    }
    private void FailSkillLearning()
    {
        var sent=trainerLearnSent;
        if(forgettingSkill is not null)
        {
            if(sent){trainerContextUnknown=true;Skills=null;SkillsStatus="Refresh Skills to check the roster.";}
            FinishSkillLearning(sent?"Skill removal unconfirmed. Refresh Skills to check the roster.":"Selection changed. Open the trainer again.");
            return;
        }
        if(sent){InventoryUnsupported=true;trainerContextUnknown=true;}
        FinishSkillLearning(sent?"Learning unconfirmed. Reconnect before changing items.":"Selection changed. Open the trainer again.");
    }
    private bool ExpireSkillTrainer(long now)
    {
        if(trainerDeadline==0 || now<trainerDeadline)return false;
        if(SkillLearningPending){FailSkillLearning();return true;}
        if(trainerOpen is null)return false;
        trainerDeadline=0;SkillTrainerStatus="Trainer did not respond. Reconnect to try again.";
        if(trainerOpenSent)trainerContextUnknown=true;else trainerOpen=null;
        return true;
    }
    private void InterruptSkillTrainer()
    {
        if(SkillLearningPending)FailSkillLearning();
        trainerDismissed=true;SkillTrainer=null;
        if(trainerOpenSent){trainerContextUnknown=true;trainerDeadline=0;}
        else{trainerOpen=null;trainerAt=null;trainerDeadline=0;}
    }
    private void RequestTrainerDependencies(long now)
    {
        if(trainerDismissed || SkillTrainer is not {} trainer || SkillLearningPending || !TrainerContext)return;
        if(Skills is null && !trainerRequestedSkills && RequestSkills()){trainerRequestedSkills=true;return;}
        if(trainer.Offers.Any(o=>o.ClassId>0 && ConfirmedClassId is null || o.MinimumLevel>0 && ConfirmedLevel is null && Experience is null)
            && Paperdoll?.PlayerId!=playerId && !trainerRequestedProfile && now>=nextInspection && RequestPaperdoll(playerId))
        {trainerRequestedProfile=true;return;}
        if(trainer.Offers.Any(o=>o.RequiredQuest>0) && QuestHistory is null && !trainerRequestedHistory && RequestQuestHistory())trainerRequestedHistory=true;
    }
}
