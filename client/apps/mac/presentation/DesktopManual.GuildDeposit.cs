#if MACCATALYST
using Endless.Apple.Protocol;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed partial class DesktopManual
{
    private readonly UIButton deposit=new HudButton();
    private DesktopGuildInput? depositDialog;
    private WorldGuildWelcome? bankMaster;
    private string? bankTag;
    private int? availableEons,bankBalance;
    private bool depositsAvailable;
    internal Func<WorldGuildWelcome,string,int,int,bool>? DepositEons {get;set;}

    internal void UpdateDeposit(bool available,int? wallet,int? balance)
    {
        SetControlVisible(deposit,showingGuild && leaveTarget is not null);
        deposit.Enabled=!deposit.Hidden;
        bool newVisit=!ReferenceEquals(bankMaster,leaveTarget?.Master) || bankTag!=leaveTarget?.Tag;
        if(newVisit)CloseDepositDialog();
        bankMaster=leaveTarget?.Master;bankTag=leaveTarget?.Tag;
        if(depositsAvailable==available && availableEons==wallet && bankBalance==balance)return;
        bool walletChanged=availableEons!=wallet;
        availableEons=wallet;bankBalance=balance;depositsAvailable=available;
        depositDialog?.Refresh(clear:walletChanged);
    }

    internal void ReviewDeposit()
    {
        if(deposit.Hidden || leaveTarget is not {} target || Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        depositDialog=new(labels,$"Guild bank [{target.Tag.Trim()}]","Deposit amount","Deposit Eons",
            (value,_)=>DepositReview(value),(value,_)=>
            {
                if(!int.TryParse(value,out var amount) || availableEons is not int reviewed ||
                    DepositEons?.Invoke(target.Master,target.Tag,amount,reviewed)!=true)
                    feedback.Text="Your wallet or guild visit changed. Review the deposit again.";
            },()=>depositDialog=null,UIKeyboardType.NumberPad);
        depositDialog.Open(host);
    }

    private (string Detail,bool Editable,bool CanSubmit) DepositReview(string value)
    {
        var editable=depositsAvailable && availableEons>=RechargedWorldState.MinimumGuildDeposit;
        var amount=0;
        var canSubmit=editable && int.TryParse(value,out amount) &&
            amount>=RechargedWorldState.MinimumGuildDeposit && amount<=availableEons;
        var bank=bankBalance is int known?$"{known:N0} Eons":"Not reported yet";
        var wallet=availableEons is int cash?$"{cash:N0} Eons":"Unavailable";
        var detail=canSubmit?$"After deposit: {availableEons-amount:N0} Eons in your wallet.":
            $"Minimum deposit: {RechargedWorldState.MinimumGuildDeposit:N0} Eons.";
        return ($"Guild bank: {bank}\nWallet: {wallet}\n\n{detail}",editable,canSubmit);
    }
    private void CloseDepositDialog()=>depositDialog?.Close();
#if DEBUG
    internal void VerifyDepositReview()
    {
        var dialog=depositDialog??throw new InvalidOperationException("Missing deposit review.");
        var field=dialog.Field;var submit=dialog.Submit;
        var starting=availableEons;var startingBank=bankBalance;
        UpdateDeposit(false,500,null);
        if(!dialog.Detail.Text!.Contains("Not reported yet") || field.Enabled)throw new InvalidOperationException("Missing bank balance or low wallet mishandled.");
        UpdateDeposit(true,starting,0);
        if(!dialog.Detail.Text!.Contains("Guild bank: 0 Eons"))throw new InvalidOperationException("Server-confirmed zero not displayed.");
        foreach(var amount in new[]{"999","4501","1200"})
        {
            field.Text=amount;field.SendActionForControlEvents(UIControlEvent.EditingChanged);
            if(submit.Enabled!=(amount=="1200"))throw new InvalidOperationException("Invalid guild deposit bounds.");
        }
        UpdateDeposit(true,starting,12001);
        if(field.Text!="1200" || !submit.Enabled)throw new InvalidOperationException("Bank update lost the deposit entry.");
        UpdateDeposit(true,2000,startingBank);
        if(!string.IsNullOrEmpty(field.Text) || submit.Enabled)throw new InvalidOperationException("Wallet change retained old spending review.");
        UpdateDeposit(true,starting,startingBank);
        dialog.VerifyServicePreview("guild-deposit");
    }
#endif
}
#endif
