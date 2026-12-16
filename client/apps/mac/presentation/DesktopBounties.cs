#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using Foundation;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;
namespace Endless.Apple.iOS;

internal sealed class DesktopBounties(string root,NpcCatalog npcs,ItemCatalog items,BountyBoard initial,
    Action<BountyBoard,int> claim,Action close,DialogCatalog? dialogs=null):DesktopBitmapPanel(root,59,new CGRect(77,16,484,290))
{
    private readonly InventoryItemArt icons=new(root,items);
    private readonly UITableView table=new(){Frame=new CGRect(16,45,428,195),RowHeight=37,BackgroundColor=UIColor.Clear,SeparatorStyle=UITableViewCellSeparatorStyle.None};
    private readonly UIImage portraitAtlas=NativeWorldImage.CreateTransparent(ClientAssets.For(root).Archive("gfx/gfx003.egf").Bitmap(19));
    private readonly UIImage stateAtlas=NativeWorldImage.CreateTransparent(ClientAssets.For(root).Archive("gfx/gfx003.egf").Bitmap(15));
    private BountyRows? source;
    private UILabel? title,status;
    private (BountyBoard? Board,bool Pending,string? Status) shown;
    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        title=Text("",new CGRect(18,8,440,25));
        status=Text("",new CGRect(17,250,348,24));
        Canvas.AddSubview(table);
        DismissButton("Close",new CGRect(380,251,90,28),()=>{close();DismissViewController(false,null);});
        Update(initial,false,null);
    }
    internal void Update(BountyBoard board,bool pending,string? notice)
    {
        if(!IsViewLoaded || shown==(board,pending,notice))return;
        shown=(board,pending,notice);
        title!.Text=$"Bounty Board [{board.Targets.Count}]";
        status!.Text=notice??$"Completed {board.Targets.Count(r=>r.Claimed)} / {board.Targets.Count}     Reset {board.ResetHours}:{board.ResetMinutes:00}";
        source=new(board,npcs,items,icons,portraitAtlas,stateAtlas,index=>SelectRow(board,index),!pending);
        table.Source=source;table.ReloadData();
    }
    private void SelectRow(BountyBoard board,int index)
    {
        var target=board.Targets[index];
        if(target.Ready){claim(board,index);return;}
        var copy=dialogs?.Find(target.Claimed?199:198);
        string detail=copy?.Text??(target.Claimed?"Already collected.":"The required target has not been reached.");
        if(!target.Claimed)detail+=$"\n{npcs.Name(target.Npc)??$"NPC {target.Npc}"}   {target.Killed} / {target.Required}";
        if(PresentedViewController is null)
            new DesktopConfirmation(dialogs,copy?.Title??"Bounty",detail,null,()=>{},()=>{}).Open(this);
    }
    protected override void Dispose(bool disposing){if(disposing){icons.Dispose();portraitAtlas.Dispose();stateAtlas.Dispose();}base.Dispose(disposing);}
    private sealed class BountyCell:UITableViewCell
    {
        private readonly UIImageView portrait=new(),prize=new(),state=new(),category=new();
        private readonly UILabel name=Label(12),reward=Label(11),progress=Label(12),xp=Label(11);
        internal BountyCell():base(UITableViewCellStyle.Default,"bounty")
        {
            BackgroundColor=UIColor.Clear;
            foreach(var icon in new[]{portrait,prize,state,category})icon.Layer.MagnificationFilter=CALayer.FilterNearest;
            ContentView.AddSubviews(name,reward,progress,xp,portrait,prize,state,category);
            category.Frame=new(3,11,9,11);state.Frame=new(14,10,15,14);portrait.Frame=new(34,2,32,32);name.Frame=new(72,0,190,18);
            reward.Frame=new(97,17,188,17);prize.Frame=new(73,16,20,20);prize.ContentMode=UIViewContentMode.ScaleAspectFit;
            progress.Frame=new(296,0,120,18);xp.Frame=new(296,17,120,17);
        }
        private static UILabel Label(float size)=>new(){Font=EoTypography.Body(size),TextColor=UIColor.FromRGB(245,225,178),AdjustsFontSizeToFitWidth=true};
        private static void Slice(UIImageView image,UIImage atlas,int x,int y,int width,int height)
        {
            image.Hidden=x+width>atlas.Size.Width || y+height>atlas.Size.Height;
            if(image.Hidden)return;
            image.Image=atlas;image.Layer.ContentsRect=new(x/atlas.Size.Width,y/atlas.Size.Height,width/atlas.Size.Width,height/atlas.Size.Height);
        }
        internal void Set(BountyTarget row,NpcCatalog npcs,ItemCatalog items,InventoryItemArt icons,UIImage portraits,UIImage states,bool enabled)
        {
            int icon=Math.Max(0,npcs.Portrait(row.Npc)-1);
            Slice(portrait,portraits,30+icon%20*33,20+icon/20*33,32,32);
            if(row.Category>0)Slice(category,states,row.Category==1?82:91,78,9,11);
            else category.Hidden=true;
            Slice(state,states,(row.Claimed?2:row.Ready?1:0)*15,76,15,14);
            prize.Image=icons.Get(row.RewardItem);
            name.Text=$"{row.Required} {npcs.Name(row.Npc)??$"NPC {row.Npc}"}";
            reward.Text=row.RewardItem>0?$"{items.Find(row.RewardItem)?.Name??$"Item {row.RewardItem}"} × {row.RewardAmount:N0}":"";
            progress.Text=$"{row.Killed} / {row.Required}";xp.Text=$"+{row.RewardValue:N0} exp";
            SelectionStyle=enabled?UITableViewCellSelectionStyle.Default:UITableViewCellSelectionStyle.None;
            IsAccessibilityElement=true;AccessibilityTraits=enabled?UIAccessibilityTrait.Button:UIAccessibilityTrait.StaticText;
            AccessibilityLabel=$"{name.Text}, {progress.Text}, {xp.Text}, {reward.Text}, "+(row.Claimed?"Collected":row.Ready?"Collect reward":"In progress");
        }
    }
    private sealed class BountyRows(BountyBoard board,NpcCatalog npcs,ItemCatalog items,InventoryItemArt icons,UIImage portraits,UIImage states,Action<int> claim,bool enabled):UITableViewSource
    {
        public override nint RowsInSection(UITableView table,nint section)=>board.Targets.Count;
        public override UITableViewCell GetCell(UITableView table,NSIndexPath index)
        {
            var row=board.Targets[index.Row];
            var cell=table.DequeueReusableCell("bounty") as BountyCell??new BountyCell();
            cell.Set(row,npcs,items,icons,portraits,states,enabled);
            return cell;
        }
        public override void RowSelected(UITableView table,NSIndexPath index)
        {
            table.DeselectRow(index,false);
            if(enabled)claim(index.Row);
        }
    }
}
public sealed partial class GameHudView
{
    private DesktopBounties? bountyPanel;
    internal void UpdateBounties(RechargedWorldState world,NpcCatalog npcs)
    {
        if(world.Bounties is not {} board || sceneLocked || world.HumanVerificationRequired)
        {
            if(bountyPanel is {} old){bountyPanel=null;old.DismissViewController(false,old.Dispose);}
            return;
        }
        if(bountyPanel is {} panel){panel.Update(board,world.BountyPending,world.BountyStatus);return;}
        if(Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        bountyPanel=new(desktopAssetRoot,npcs,itemCatalog,board,(snapshot,index)=>world.ClaimBounty(snapshot,index),world.CloseBounties,dialogs)
            {ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen,ModalInPresentation=true};
        StopControls();host.PresentViewController(bountyPanel,true,null);
    }
}
#endif
