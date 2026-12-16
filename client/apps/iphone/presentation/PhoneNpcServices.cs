using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using Foundation;
using UIKit;
namespace Endless.Apple.iOS;

internal sealed class PhoneSpawnRegistration(RechargedWorldState world,WorldSpawnRegistration offer):PhoneServiceForm(null)
{
    internal WorldSpawnRegistration Offer=>offer;
    private UIButton? register;
    protected override void Draw()
    {
        Label("Wayfarer point · "+offer.Name,true);
        if(offer.NewlyDiscovered)Label("New waypoint discovered.");
        if(offer.IsCurrent)Label("This is your respawn location.");
        else
        {
            Label("Type: "+(offer.Kind switch{0=>"Home",1=>"Respawn",2=>"Inn",_=>"Unknown"}));
            Label(offer.Fee==0?"Registration is free.":$"Registration: {offer.Fee:N0} Eons");
            register=Button("Register",()=>
            {
                if(PresentedViewController is not null || !world.CanRegisterSpawn(offer))return;
                new PhoneConfirmation(null,"Change respawn location",$"Make {offer.Name} your respawn location?\nCost: {offer.Fee:N0} Eons.","Register",()=>
                {world.RegisterSpawn(offer);Refresh();},()=>{}).Open(this);
            });
        }
        DismissButton("Close",()=>{world.CloseSpawnRegistration();DismissViewController(false,null);});Refresh();
    }
    internal void Refresh(){if(register is not null)register.Enabled=!world.SpawnRegistrationPending && world.CanRegisterSpawn(offer);}
}

internal sealed class PhoneWeddingChecklist(string root,DialogCatalog? labels,WeddingPrompt prompt,
    Func<int,bool> affordable,Func<int,bool> submit,Action close):PhoneServiceForm(labels)
{
    private int flags=WeddingOptions.Default;
    private UILabel? total;
    private UIButton? proceed;
    private PhoneConfirmation? review;
    protected override void Draw()
    {
        _=root;Label("Wedding options · "+prompt.Partner,true);
        for(int i=0;i<WeddingOptions.Choices.Count;i++)
        {
            var option=WeddingOptions.Choices[i];int bit=1<<i;
            var caption=option.Label==0?option.Name:Caption(option.Label,option.Name);
            UIButton? row=null;
            void Show(){row!.SetTitle(((flags&bit)!=0?"[X] ":"[ ] ")+caption+(option.Eons>0?$" · {option.Eons:N0}":""),UIControlState.Normal);row.AccessibilityValue=(flags&bit)!=0?"On":"Off";}
            row=DataButton("",()=>{flags^=bit;Show();Refresh();});Show();
        }
        total=Label("");proceed=Button("Review wedding",Review);
        DismissButton("Close",()=>{close();DismissViewController(false,null);});Refresh();
    }
    internal void Refresh()
    {
        if(total is null || proceed is null)return;
        total.Text=$"Total: {WeddingOptions.Price(flags):N0} Eons";proceed.Enabled=affordable(flags);
    }
    private void Review()
    {
        if(review is not null || !affordable(flags))return;
        var selected=flags;
        review=new PhoneConfirmation(null,"Start wedding",$"Start the wedding with {prompt.Partner}?\nTotal: {WeddingOptions.Price(selected):N0} Eons.","Start wedding",()=>{submit(selected);Refresh();},()=>review=null);
        review.Open(this);
    }
    internal void CloseReview()=>review?.Close();
}

internal sealed class PhoneBarber(RechargedWorldState world,BarberOffer offer,WorldArtwork artwork,WorldActor actor):PhoneServiceForm(null)
{
    internal BarberOffer Offer=>offer;
    private int style=Math.Clamp(actor.HairStyle,0,offer.Styles),color=Math.Clamp(actor.HairColor,0,11);
    private readonly UIImageView portrait=new(){ContentMode=UIViewContentMode.ScaleAspectFit};
    private UIImage? image;
    private UILabel? description,price;
    private UIButton? buy;
    protected override void Draw()
    {
        Label("Barber",true);
        portrait.HeightAnchor.ConstraintEqualTo(140).Active=true;
        portrait.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;content.AddArrangedSubview(portrait);
        description=Label("");
        var row=new UIStackView{Axis=UILayoutConstraintAxis.Horizontal,Distribution=UIStackViewDistribution.FillEqually,Spacing=8};content.AddArrangedSubview(row);
        Button("Previous style",()=>ChangeStyle(-1),row);Button("Next style",()=>ChangeStyle(1),row);
        Button("No hair",()=>{style=0;Render();});
        var colors=new UIStackView{Axis=UILayoutConstraintAxis.Horizontal,Distribution=UIStackViewDistribution.FillEqually,Spacing=8};content.AddArrangedSubview(colors);
        Button("Previous color",()=>{color=(color+11)%12;Render();},colors);
        Button("Next color",()=>{color=(color+1)%12;Render();},colors);
        price=Label("");buy=Button("Review haircut",()=>
        {
            if(PresentedViewController is not null || !world.CanBuyHaircut(offer,style,color) || offer.Price(world.PlayerLevel) is not {} cost)return;
            var reviewedStyle=style;var reviewedColor=color;
            new PhoneConfirmation(null,"Buy haircut",$"Apply hair style {style}, color {color+1}?\nCost: {cost:N0} Eons.","Buy",()=>
            {world.RequestHaircut(offer,reviewedStyle,reviewedColor);Refresh();},()=>{}).Open(this);
        });
        DismissButton("Close",()=>{world.CloseBarber();DismissViewController(false,null);});Render();
    }
    private void ChangeStyle(int delta)
    {
        for(int i=0;i<=offer.Styles;i++)
        {
            style=(style+delta+offer.Styles+1)%(offer.Styles+1);
            if(style==0 || WorldRenderer.HairSample(artwork,actor.Gender,style,color) is not null)break;
        }
        Render();
    }
    private void Render()
    {
        using var data=NSData.FromArray(WorldRenderer.Png(WorldRenderer.Portrait(actor with{HairStyle=style,HairColor=color},artwork)));
        var previous=image;portrait.Image=image=UIImage.LoadFromData(data);previous?.Dispose();
        description!.Text=(style==0?"No hair":$"Hair style {style}")+$" · Color {color+1}";Refresh();
    }
    internal void Refresh()
    {
        if(buy is null || price is null)return;
        buy.Enabled=world.CanBuyHaircut(offer,style,color);
        var text=world.BarberStatus??(world.HaircutPending?"Waiting for the server…":offer.Price(world.PlayerLevel) is {} cost?$"{cost:N0} Eons":"Waiting for level…");
        if(price.Text!=text)price.Text=text;
    }
    protected override void Dispose(bool disposing){if(disposing){portrait.Image=null;image?.Dispose();}base.Dispose(disposing);}
}

// The offline Mac diagnostic reuses the forms, not phone HUD coordination.
#if !MACCATALYST
public sealed partial class GameHudView
{
    private PhoneSpawnRegistration? phoneSpawn;
    private PhoneBarber? phoneBarber;
    private string? lastSpawnNotice;
    internal void UpdateSpawnRegistration(RechargedWorldState world)
    {
        if(lastSpawnNotice!=world.SpawnRegistrationNotice)
        {lastSpawnNotice=world.SpawnRegistrationNotice;if(lastSpawnNotice is {} notice)UpdateWorldMessage(notice);}
        var offer=sceneLocked || world.HumanVerificationRequired?null:world.SpawnRegistration;
        if(phoneSpawn is {} current)
        {
            if(ReferenceEquals(current.Offer,offer)){current.Refresh();return;}
            phoneSpawn=null;current.DismissViewController(false,current.Dispose);
        }
        if(offer is null || world.SpawnRegistrationPending || !CanPresentPhoneService)return;
        var panel=new PhoneSpawnRegistration(world,offer);if(PresentPhoneService(panel))phoneSpawn=panel;else panel.Dispose();
    }
    internal void UpdateBarber(RechargedWorldState world,WorldArtwork artwork)
    {
        var offer=sceneLocked || world.HumanVerificationRequired?null:world.HaircutOffer;
        if(phoneBarber is {} current)
        {
            if(ReferenceEquals(current.Offer,offer)){current.Refresh();return;}
            phoneBarber=null;current.DismissViewController(false,current.Dispose);
        }
        if(offer is null || world.Player is not {} actor || !CanPresentPhoneService)return;
        var panel=new PhoneBarber(world,offer,artwork,actor);if(PresentPhoneService(panel))phoneBarber=panel;else panel.Dispose();
    }
}

#endif
