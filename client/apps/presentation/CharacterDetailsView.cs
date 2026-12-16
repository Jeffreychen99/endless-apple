using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

/// <summary>Classic paperdoll board with server-confirmed equipment. No implicit item actions.</summary>
internal sealed partial class CharacterDetailsView : UIView
{
    private static readonly CGRect[] Slots = [
        new(87,220,56,54),new(55,250,23,23),new(22,188,56,54),new(87,188,56,23),
        new(86,82,56,98),new(152,51,56,23),new(87,21,56,54),new(152,82,56,98),
        new(22,82,56,98),new(152,190,23,23),new(185,190,23,23),new(152,220,23,23),
        new(185,220,23,23),new(152,250,23,23),new(185,250,23,23)];
    private static readonly EquipmentSlot[] SlotOrder = [EquipmentSlot.Boots,EquipmentSlot.Accessory,
        EquipmentSlot.Gloves,EquipmentSlot.Belt,EquipmentSlot.Armor,EquipmentSlot.Necklace,
        EquipmentSlot.Hat,EquipmentSlot.Shield,EquipmentSlot.Weapon,EquipmentSlot.Ring1,
        EquipmentSlot.Ring2,EquipmentSlot.Armlet1,EquipmentSlot.Armlet2,EquipmentSlot.Bracer1,EquipmentSlot.Bracer2];
    private static readonly string[] SlotNames = ["Boots","Accessory","Gloves","Belt","Armor","Necklace","Hat","Shield","Weapon","Ring","Ring","Armlet","Armlet","Bracer","Bracer"];
    private bool cosmetic;
    private static readonly CGRect CosmeticArea=new(0,0,220,290);
    private static CGRect CosmeticSlot(int index)=>new(12+index%3*66,14+index/3*88,60,80);
#if !MACCATALYST
    private readonly UIButton loadouts=new HudButton{Hidden=true,AccessibilityIdentifier="paperdoll-loadouts",AccessibilityLabel="Equipment loadouts"};
    internal event Action? LoadoutsRequested;
#endif
    private readonly UIButton style=new HudButton {AccessibilityIdentifier="paperdoll-style",AccessibilityLabel="Show cosmetic equipment"};
    private EquipmentSlot SlotAt(int index)=>cosmetic?index==6?EquipmentSlot.CosmeticBoots:(EquipmentSlot)(15+index):SlotOrder[index];
    private readonly UIView cosmeticBoard=new(){BackgroundColor=UIColor.FromRGB(143,105,44),ClipsToBounds=true};
    private readonly UIView[] cosmeticWells=new UIView[7];
    private readonly UILabel[] cosmeticNames=new UILabel[7];
    private readonly UIView board = new();
    private readonly UIImageView background = new();
    private readonly UIImageView cosmeticProfile=new(){Hidden=true};
    private readonly UIImage[] profileBackgrounds;
    private readonly UILabel[] fields = new UILabel[8];
    private readonly SlotImage[] icons = new SlotImage[15];
    private readonly ItemCatalog catalog;
    private readonly ClassCatalog classes;
    private WorldPaperdoll? profile;
    private readonly InventoryItemArt itemArt;
    private readonly UIImage[] backgrounds;
    private readonly UIImage cosmeticWood;
    private readonly UIImage styleButtonArt;
    private const double DetailHeight=52;
    internal static double PreferredHeight(double width)=>290*Math.Max(0,width)/380+DetailHeight;
    private readonly UIScrollView itemDetails=new(){AccessibilityIdentifier="paperdoll-item-scroll"};
    private readonly UILabel selection = new(){Font=EoTypography.Body(12),TextColor=UIColor.FromRGB(245,225,178),Lines=0,AccessibilityIdentifier="paperdoll-item-details"};
    private readonly UIButton close = new HudButton {AccessibilityLabel="Close paperdoll"};
    private WorldEquipment? equipment;
    private readonly PresentationValue<(string?,int?,bool,bool)> appearance=new();
    private readonly List<int> appearanceEquipment=[];
#if DEBUG
    private int appearanceRebuilds;
#endif
    public event Action? CloseRequested;
    public Func<EquipmentSlot,ItemDescriptor,bool>? CanUnequip {get;set;}
    public event Action<EquipmentSlot,ItemDescriptor>? UnequipRequested;
    private bool ownPaperdoll;
    public bool IsOwnPaperdoll
    {
        get=>ownPaperdoll;
        set
        {
            if(ownPaperdoll==value)return;
            ownPaperdoll=value;CancelDrag();
            foreach(var icon in icons){icon.UserInteractionEnabled=true;icon.AccessibilityHint=value?"Tap for item details; double-tap or drag outside to return to bag":"Tap for item details";}
        }
    }
    private UIImageView? draggedIcon;
    private UIImageView? draggedSource;
    private CGRect dragBounds;
    private ItemDescriptor? draggedItem;
    private EquipmentSlot draggedSlot;
    private void InspectItem(int index)
    {
        var id=equipment?.ItemId(SlotAt(index))??0;
        var item=catalog.Find(id);
        selection.Text=icons[index].AccessibilityLabel+(item?.BaseStatsText is {Length:>0} stats?"\nBase stats · "+stats:"");
        SetNeedsLayout();
    }
    private void Unequip(int index)
    {
        var slot=SlotAt(index);
        if(!IsOwnPaperdoll)return;
        if(equipment?.Descriptor(slot) is not {ItemId:>0} item)return;
        if(catalog.Find(item.ItemId)?.Cursed==true){selection.Text="Cursed equipment cannot be removed normally.";return;}
        if(CanUnequip?.Invoke(slot,item)!=true)return;
        UnequipRequested?.Invoke(slot,item);
    }
    private void DragEquipment(int index,UIPanGestureRecognizer gesture)
    {
        if(gesture.State==UIGestureRecognizerState.Began)
        {
            CancelDrag();var slot=SlotAt(index);
            if(!IsOwnPaperdoll)return;
            if(equipment?.Descriptor(slot) is not {ItemId:>0} item)return;
            if(catalog.Find(item.ItemId)?.Cursed==true){selection.Text="Cursed equipment cannot be removed normally.";return;}
            if(CanUnequip?.Invoke(slot,item)!=true || Window is null)return;
            draggedItem=item;draggedSlot=slot;
#if MACCATALYST
            DesktopEquipmentDragBegan?.Invoke();
#endif
            draggedSource=icons[index];dragBounds=Bounds;
            // Keep the source image and touch recognizer intact for UIKit. Hide only
            // its layer while the window presentation carries the visible artwork.
            draggedIcon=new UIImageView(draggedSource.Image){Bounds=draggedSource.Bounds,UserInteractionEnabled=false,ContentMode=UIViewContentMode.ScaleAspectFit};
            draggedIcon.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
            draggedIcon.Layer.MinificationFilter=CoreAnimation.CALayer.FilterNearest;
            draggedSource.Layer.Opacity=0;
            Window.AddSubview(draggedIcon);
            selection.Text="Release outside the Paperdoll to return to bag";
        }
        if(draggedIcon is not null)draggedIcon.Center=gesture.LocationInView(Window);
        if(gesture.State==UIGestureRecognizerState.Ended)
        {
            var item=draggedItem;var slot=draggedSlot;
            var outside=!Bounds.Contains(gesture.LocationInView(this));
            CancelDrag();
            if(outside && item is not null && equipment?.Descriptor(slot)==item && CanUnequip?.Invoke(slot,item)==true)
                UnequipRequested?.Invoke(slot,item);
        }
        else if(gesture.State is UIGestureRecognizerState.Cancelled or UIGestureRecognizerState.Failed)CancelDrag();
    }
    public void CancelDrag()
    {
        if(draggedIcon is null)return;
        if(draggedSource is not null)draggedSource.Layer.Opacity=1;
        draggedSource=null;
        draggedIcon?.RemoveFromSuperview();draggedIcon?.Dispose();draggedIcon=null;draggedItem=null;
        selection.Text=equipment is null?"Waiting for equipment…":IsOwnPaperdoll?"Double-tap equipment or drag out to return to bag":"Equipment · read only";
    }
    public override void WillMoveToWindow(UIWindow? window){if(window is null)CancelDrag();base.WillMoveToWindow(window);}


    public CharacterDetailsView(string root, ItemCatalog catalog)
    {
        this.catalog=catalog;classes=ClientAssets.For(root).Store.Classes;itemArt=new(root,catalog);
        var art=new DesktopHudArt(root);
#if MACCATALYST
        backgrounds=[art.Crop(90,0,0,405,290),art.Crop(90,0,290,405,290)];
        profileBackgrounds=[art.Crop(90,405,0,405,290),art.Crop(90,405,290,405,290)];
#else
        backgrounds=[art.Crop(49,0,0,380,290),art.Crop(49,0,290,380,290)];
        profileBackgrounds=[art.Crop(49,220,0,160,290),art.Crop(49,220,290,160,290)];
#endif
        cosmeticWood=new DesktopLoginArt(root).CleanPanel();
        styleButtonArt=art.Button();
        AccessibilityIdentifier="paperdoll-equipment";
        AddSubview(board);board.AddSubviews(background,cosmeticProfile);
        cosmeticProfile.Layer.MinificationFilter=cosmeticProfile.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
        board.AddSubview(cosmeticBoard);cosmeticBoard.AddSubview(new UIImageView(cosmeticWood));cosmeticBoard.Hidden=true;
        var names=new[]{"Armor","Hat","Wings","Shoulder pet","Pet","Mount","Boots"};
        for(var i=0;i<cosmeticWells.Length;i++)
        {
            cosmeticWells[i]=new UIView{BackgroundColor=UIColor.FromRGBA(69,47,23,210),UserInteractionEnabled=false};
            cosmeticWells[i].Layer.BorderWidth=1;cosmeticWells[i].Layer.BorderColor=UIColor.FromRGB(185,139,67).CGColor;
            cosmeticNames[i]=new UILabel{Text=names[i],Font=EoTypography.Body(9),TextColor=UIColor.FromRGB(245,225,178),TextAlignment=UITextAlignment.Center};
            cosmeticBoard.AddSubview(cosmeticWells[i]);cosmeticBoard.AddSubview(cosmeticNames[i]);
        }
        background.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
        background.Layer.MinificationFilter=CoreAnimation.CALayer.FilterNearest;
        for(var i=0;i<fields.Length;i++)
        {
            fields[i]=new UILabel {Font=EoTypography.Body(11),TextColor=UIColor.FromRGB(245,225,178),Lines=1,LineBreakMode=UILineBreakMode.TailTruncation};
            board.AddSubview(fields[i]);
        }
        for(var i=0;i<icons.Length;i++)
        {
            var index=i;
            icons[i]=new SlotImage {ContentMode=UIViewContentMode.ScaleAspectFit,UserInteractionEnabled=true,IsAccessibilityElement=true};
            icons[i].Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
            icons[i].Layer.MinificationFilter=CoreAnimation.CALayer.FilterNearest;
            icons[i].AccessibilityIdentifier=$"paperdoll-slot-{SlotOrder[i]}";
            var doubleTap=new UITapGestureRecognizer(()=>Unequip(index)){NumberOfTapsRequired=2};
            var inspect=new UITapGestureRecognizer(()=>InspectItem(index));
            inspect.RequireGestureRecognizerToFail(doubleTap);
            icons[i].AddGestureRecognizer(doubleTap);icons[i].AddGestureRecognizer(inspect);
            // A drag starts with finger movement; a required hold discarded
            // ordinary swipes before the old long-press recognizer could begin.
            var drag=new UIPanGestureRecognizer(g=>DragEquipment(index,g)){MinimumNumberOfTouches=1,MaximumNumberOfTouches=1};
            icons[i].AddGestureRecognizer(drag);
            board.AddSubview(icons[i]);
        }
        close.TouchUpInside+=(_,_)=>CloseRequested?.Invoke();board.AddSubview(close);
        AddSubview(itemDetails);itemDetails.AddSubview(selection);AddSubview(style);
        style.SetBackgroundImage(styleButtonArt,UIControlState.Normal);style.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);
        style.Layer.BorderWidth=0; // The shared plaque already owns its bevel and outline.
        style.SetTitle("Style",UIControlState.Normal);EoTypography.StyleAction(style,14);
#if MACCATALYST
        SetupDesktopProfile(root);
#endif
#if !MACCATALYST
        AddSubview(loadouts);loadouts.SetBackgroundImage(styleButtonArt,UIControlState.Normal);
        loadouts.SetTitle("Loadouts",UIControlState.Normal);EoTypography.StyleAction(loadouts,14);
        loadouts.TouchUpInside+=(_,_)=>{CancelDrag();LoadoutsRequested?.Invoke();};
#endif
        style.TouchUpInside+=(_,_)=>{CancelDrag();cosmetic=!cosmetic;style.AccessibilityLabel=cosmetic?"Show equipment":"Show cosmetic equipment";style.SetTitle(cosmetic?"Equipment":"Style",UIControlState.Normal);Update(lastPlayer,equipment,profile);};
    }

    private WorldActor? lastPlayer;
#if DEBUG
    internal void VerifyAppearanceRefresh()
    {
        var items=new int[9];var actor=new WorldActor(42,"Fixture",1,1,0,0,0,1,0,100,100,items);
        Update(actor);var rebuilds=appearanceRebuilds;
        for(var i=0;i<100;i++)Update(actor with {Hp=50,X=i});
        if(appearanceRebuilds!=rebuilds)throw new InvalidOperationException("Runtime actor changes rebuilt identical paperdoll appearance.");
        items[0]=1;Update(actor);
        if(appearanceRebuilds!=rebuilds+1)throw new InvalidOperationException("Mutable equipment values failed to invalidate appearance.");
        var own=IsOwnPaperdoll;IsOwnPaperdoll=!own;Update(actor);IsOwnPaperdoll=own;
        if(appearanceRebuilds!=rebuilds+2)throw new InvalidOperationException("Ownership did not update paperdoll action presentation.");
    }
#endif
    public void Update(WorldActor? player, WorldEquipment? snapshot=null,WorldPaperdoll? details=null)
    {
#if !MACCATALYST
        loadouts.Hidden=!IsOwnPaperdoll;
#endif
        lastPlayer=player;
#if MACCATALYST
        snapshot=IsOwnPaperdoll?snapshot??details?.Equipment:details?.Equipment??snapshot;
#else
        snapshot=details?.Equipment??snapshot;
#endif
        var appearanceChanged=appearance.Changed((player?.Name,player?.Gender,IsOwnPaperdoll,cosmetic));
        var current=player?.Equipment;var sameEquipment=appearanceEquipment.Count==(current?.Count??0);
        for(var i=0;sameEquipment && i<appearanceEquipment.Count;i++)sameEquipment=appearanceEquipment[i]==current![i];
#if MACCATALYST
        UpdateDesktopVitals(player,details);
#endif
        if(!appearanceChanged && sameEquipment && ReferenceEquals(snapshot,equipment) && ReferenceEquals(details,profile))return;
        if(!sameEquipment){appearanceEquipment.Clear();if(current is not null)for(var i=0;i<current.Count;i++)appearanceEquipment.Add(current[i]);}
#if DEBUG
        appearanceRebuilds++;
#endif
        CancelDrag();cosmeticBoard.Hidden=!cosmetic;
        // These are mutually exclusive layouts. No equipment wells or silhouette
        // remain beneath the Style grid; profile fields retain their own artwork.
        background.Hidden=cosmetic;cosmeticProfile.Hidden=!cosmetic;
#if MACCATALYST
        cosmeticBoard.Hidden=true;
        UpdateDesktopGuildCard(details);
        UpdateDesktopBadges(details?.Badges);
        UpdateDesktopClassGlyph(details?.ClassId);
#endif
        profile=details;
        equipment=snapshot;
        var gender=(details?.Gender??player?.Gender)==1?1:0;
        background.Image=backgrounds[gender];cosmeticProfile.Image=profileBackgrounds[gender];
        fields[0].Text=player?.Name??"Unavailable";
        for(var i=1;i<fields.Length;i++)fields[i].Text="Unavailable";
        if(details is not null)
        {
            var values=new[]{details.Name,details.Home,classes.Find(details.ClassId)??"Unavailable",details.Partner,
                details.Title,details.Job,details.Guild,details.Rank};
            for(var i=0;i<fields.Length;i++)fields[i].Text=values[i].Length==0?"—":values[i];
            background.Image=backgrounds[details.Gender==1?1:0];
        }
        selection.Text=snapshot is null?"Waiting for equipment…":IsOwnPaperdoll?"Double-tap equipment or drag out to return to bag":"Equipment · read only";
        for(var i=0;i<icons.Length;i++)
        {
            icons[i].Hidden=cosmetic && i>=7;
            var slot=SlotAt(i);
            var id=icons[i].Hidden?0:snapshot?.ItemId(slot)??0;
            icons[i].AccessibilityIdentifier=$"paperdoll-slot-{slot}";
            var item=catalog.Find(id);
            var image=itemArt.Get(id);
            icons[i].Image=image;
            icons[i].AccessibilityLabel=$"{(cosmetic?new[]{"Style armor","Style hat","Wings","Shoulder pet","Pet","Mount","Style boots"}[i%7]:SlotNames[i])}: {(snapshot is null?"Unavailable":id==0?"Empty":item?.Name??"Unknown item")}{(item?.Cursed==true?" · Cursed":"")}";
        }
        SetNeedsLayout();
#if MACCATALYST
        DesktopSlotsChanged?.Invoke();
#endif
    }

    public void SetStatus(string? message)=>selection.Text=message??(equipment is null?"Waiting for equipment…":IsOwnPaperdoll?"Double-tap equipment or drag out to return to bag":"Equipment · read only");

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        if(draggedIcon is not null && dragBounds!=Bounds)CancelDrag();
#if MACCATALYST
        var scale=Math.Max(0,Math.Min((double)Bounds.Width/405,((double)Bounds.Height-DetailHeight)/290));
        board.Frame=new CGRect((Bounds.Width-405*scale)/2,0,405*scale,290*scale);
        background.Frame=cosmeticProfile.Frame=board.Bounds;
        LayoutDesktopProfile(scale);
#else
        var scale=Math.Max(0,Math.Min((double)Bounds.Width/380,((double)Bounds.Height-DetailHeight)/290));
        board.Frame=new CGRect((Bounds.Width-380*scale)/2,0,380*scale,290*scale);background.Frame=board.Bounds;
        cosmeticProfile.Frame=new CGRect(220*scale,0,160*scale,290*scale);
        cosmeticBoard.Frame=new CGRect(CosmeticArea.X*scale,CosmeticArea.Y*scale,CosmeticArea.Width*scale,CosmeticArea.Height*scale);cosmeticBoard.Subviews[0].Frame=cosmeticBoard.Bounds;
        for(var i=0;i<cosmeticWells.Length;i++)
        {
            var slot=CosmeticSlot(i);
            cosmeticWells[i].Frame=new CGRect(slot.X*scale,slot.Y*scale,slot.Width*scale,slot.Height*scale);
            cosmeticNames[i].Frame=new CGRect((slot.X+2)*scale,(slot.Bottom-20)*scale,(slot.Width-4)*scale,18*scale);
            cosmeticNames[i].Lines=2;
        }
        for(var i=0;i<fields.Length;i++)fields[i].Frame=new CGRect(229*scale,(19+i*30)*scale,132*scale,18*scale);
#endif
        for(var i=0;i<icons.Length;i++)
        {
            if(icons[i]==draggedSource)continue;
#if MACCATALYST
            if(icons[i].Hidden)continue;
            var r=cosmetic?DesktopCosmetics[i]:Slots[i];
            const int inset=0;
#else
            var slot=CosmeticSlot(i);
            var r=cosmetic?new CGRect(CosmeticArea.X+slot.X,CosmeticArea.Y+slot.Y,slot.Width,slot.Height):Slots[i];
            var inset=cosmetic?20:0;
#endif
            var image=icons[i].Image;
            var imageScale=image is null?1:Math.Min(scale,Math.Min((r.Width-4)*scale/image.Size.Width,(r.Height-inset-4)*scale/image.Size.Height));
            var width=image?.Size.Width*imageScale??r.Width*scale;
            var height=image?.Size.Height*imageScale??r.Height*scale;
            icons[i].Frame=new CGRect((r.X+r.Width/2)*scale-width/2,(r.Y+(r.Height-inset)/2)*scale-height/2,width,height);
            icons[i].TouchArea=new CGRect(r.X*scale-icons[i].Frame.X,r.Y*scale-icons[i].Frame.Y,r.Width*scale,r.Height*scale);
        }
#if MACCATALYST
        close.Hidden=true;
#else
        close.Frame=new CGRect(274*scale,247*scale,100*scale,43*scale);
#endif
        style.Frame=new CGRect(Bounds.Width-100,board.Frame.Bottom,96,44);
        var infoHeight=DetailHeight-4;
        #if MACCATALYST
        desktopInfo.Frame=new CGRect(Bounds.Width-206,board.Frame.Bottom,100,44);
        var infoWidth=Math.Max(1,Bounds.Width-214);
#else
        loadouts.Frame=new CGRect(Bounds.Width-204,board.Frame.Bottom,100,44);
        var infoWidth=Math.Max(1,Bounds.Width-(loadouts.Hidden?108:212));
#endif
        itemDetails.Frame=new CGRect(4,board.Frame.Bottom+4,infoWidth,infoHeight);
        var textHeight=Math.Max(infoHeight,selection.SizeThatFits(new CGSize(infoWidth,nfloat.MaxValue)).Height);
        selection.Frame=new CGRect(0,0,infoWidth,textHeight);itemDetails.ContentSize=selection.Frame.Size;
    }
    // Artwork can be a thin sword or tiny ring. The whole original equipment
    // well is the touch target, without stretching its visible icon.
    private sealed class SlotImage:UIImageView
    {
        public CGRect TouchArea {get;set;}
        public override bool PointInside(CGPoint point,UIEvent? uievent)=>TouchArea.Contains(point);
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing){CancelDrag();cosmeticWood.Dispose();styleButtonArt.Dispose();foreach(var image in backgrounds)image.Dispose();foreach(var image in profileBackgrounds)image.Dispose();itemArt.Dispose();}
#if MACCATALYST
        if(disposing)DisposeDesktopProfileArt();
#endif
        base.Dispose(disposing);
    }
}
