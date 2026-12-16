using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

public sealed partial class ConnectionViewController
{
    private static void ConfigureSkillTrainerPreview(GameHudView hud,string root)
    {
        var catalog=ClientAssets.For(root).Store.Skills;var ids=Enumerable.Range(1,catalog.Count).Where(id=>catalog.Find(id)?.Icon>0).Take(2).ToArray();
        var zero=new WorldAttributes(0,0,0,0,0,0,0,0,0,0,0);
        var trainer=new WorldSkillTrainer(34,[new(ids[0],0,1,0,100,[0,0,0,0],zero),new(ids[1],0,1,0,200,[0,0,0,0],zero)]){Title="Aeven Skill Trainer"};
        var money=ItemDescriptor.Parse([..EoWire.Number(1,2),1,1,1,1,1,1,1,1]);
        var bag=new WorldInventory(10,70,[new(1,250){Descriptor=money}]);var skills=new WorldSkills([],Environment.TickCount64);
        var pending=false;var visible=true;var revision=0;string? status=null;
        int Balance()=>bag.Entries.Single(e=>e.ItemId==1).Amount;
        bool Allowed(WorldSkillOffer offer)=>!pending && trainer.Offers.Any(o=>ReferenceEquals(o,offer)) && Balance()>=offer.Cost;
        void Refresh(){hud.UpdateInventory(bag);hud.UpdateSkills(skills,false,null);hud.UpdateSkillTrainer(trainer,bag,status,pending,visible,Allowed,
            offer=>Balance()<offer.Cost?"Not enough Eons.":null,revision,pending,revision>0 && !pending);}
        hud.UpdateAttributes(new(11,22,33,44,55,66,1,2,3,4,5));hud.UpdateTraining(14,new(3,14),_=>false);
        hud.SkillTrainerClosed+=()=>{visible=false;Refresh();};
        hud.SkillLearningRequested+=async offer=>
        {
            if(!Allowed(offer))return;pending=true;status="Learning…";Refresh();await Task.Delay(900);
            var result=WorldSkillLearned.Parse([20,103,..EoWire.Number(offer.SkillId,2),..EoWire.Number(Balance()-offer.Cost,4)]);
            bag=bag.SetAmount(new(money,result.Currency!.Value,bag.Weight));skills=new([..skills.Entries,new(result.SkillId,0)],skills.ReceivedMilliseconds);
            trainer=trainer with {Offers=trainer.Offers.Where(o=>o.SkillId!=result.SkillId).ToArray()};
            pending=false;status="Skill learned.";revision++;Refresh();
        };
#if MACCATALYST && DEBUG
        if(Foundation.NSProcessInfo.ProcessInfo.Arguments.Contains("--trainer-forget-proof"))
        {
            var learned=new WorldSkill(ids[0],0);
            var removals=0;
            skills=new([learned],skills.ReceivedMilliseconds);
            hud.ConfigureDesktopSkillRemoval(()=>skills,skill=>ReferenceEquals(skill,learned) && removals==0,skill=>
            {
                if(!ReferenceEquals(skill,learned))throw new InvalidOperationException("Unexpected skill.");
                removals++;skills=skills with {Entries=[]};status="Skill forgotten.";Refresh();
            });
            Foundation.NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>hud.PreviewDesktopForgetSkill(catalog.Find(learned.Id)!.Name,()=>removals));
        }
#endif
        Refresh();
#if MACCATALYST && DEBUG
        if(Foundation.NSProcessInfo.ProcessInfo.Arguments.Contains("--trainer-desktop-proof"))
            Foundation.NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>hud.PreviewDesktopTrainer());
#endif
    }
}
