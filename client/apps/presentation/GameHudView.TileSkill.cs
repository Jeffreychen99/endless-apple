using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private WorldConfirmationView tileSkillReview=null!;
    private int? choosingTileSkill;
    private (int Id,WorldTileSkillTarget Target)? reviewedTileSkill;
    public Func<int,int,int,WorldTileSkillTarget?>? ChooseSkillTile {get;set;}
    public Func<int,WorldTileSkillTarget,bool>? CanUseTileSkill {get;set;}
    public event Action<int,WorldTileSkillTarget>? TileSkillRequested;
    private void SetupTileSkills()=>AddSubview(tileSkillReview=new(worldChoiceWood,worldChoiceButton,"tile-skill"));
    private void CancelTileSkillSelection()
    {
#if MACCATALYST
        if(desktopTargetSpell is not null)
        {
            desktopTargetSpell=null;
            skills?.SetTileSelection(null);
            SetWorldNotice(null,NoticeSource.SkillTarget);
        }
#endif
        if(choosingTileSkill is null && reviewedTileSkill is null)return;choosingTileSkill=null;reviewedTileSkill=null;tileSkillReview?.Hide();skills?.SetTileSelection(null);SetDestination(null,markerCamera);SetWorldNotice(null,NoticeSource.SkillTarget);}
    private void BeginTileSkill(int id)
    {
        if(skillCanUse?.Invoke(id)!=true || ChooseSkillTile is null)return;
        DismissChatKeyboard();StopControls();TransferOpened?.Invoke();CancelItemChoices();
        choosingTileSkill=id;skills.SetTileSelection(id);SetWorldNotice($"Tap a tile for {skills.Catalog.Find(id)?.Name??"this spell"}.",NoticeSource.SkillTarget,true);
    }
    public bool TryChooseSkillTile(int x,int y)
    {
        if(choosingTileSkill is not {} id)return false;
        if(ChooseSkillTile?.Invoke(id,x,y) is not {} target){SetWorldNotice("Choose a tile on this map.",NoticeSource.SkillTarget,true);return true;}
#if MACCATALYST
        StopControls();
        if(CanUseTileSkill?.Invoke(id,target)==true)TileSkillRequested?.Invoke(id,target);
        else UpdateWorldMessage("Tile is outside spell range.");
        return true;
#else
        StopControls();reviewedTileSkill=(id,target);SetDestination((x,y),markerCamera);
        tileSkillReview.Show("Cast spell",$"Cast {skills.Catalog.Find(id)?.Name??"spell"} at {x}, {y}?","Cast",()=>
        {
            reviewedTileSkill=null;SetDestination(null,markerCamera);
            if(CanUseTileSkill?.Invoke(id,target)==true)TileSkillRequested?.Invoke(id,target);
            else UpdateWorldMessage("Spell or target changed. Choose again.");
        },()=>{reviewedTileSkill=null;SetDestination(null,markerCamera);});BringSubviewToFront(tileSkillReview);return true;
#endif
    }
    private void UpdateTileSkillSelection()
    {
#if MACCATALYST
        if(desktopTargetSpell is {} actorSpell && skillCanUse?.Invoke(actorSpell)!=true)CancelTileSkillSelection();
#endif
        if(choosingTileSkill is {} id && skillCanUse?.Invoke(id)!=true || reviewedTileSkill is {} choice && CanUseTileSkill?.Invoke(choice.Id,choice.Target)!=true)CancelTileSkillSelection();
    }
}
