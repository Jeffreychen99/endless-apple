#if MACCATALYST
using Endless.Apple.Protocol;
using Foundation;
using UniformTypeIdentifiers;
using UIKit;
namespace Endless.Apple.iOS;

internal sealed partial class DesktopSocialView
{
    private readonly UIButton import=Button("Import…");
    private UIDocumentPickerViewController? filePicker;

    internal void ChooseImportFile()
    {
        if(World is not {} session || Window?.RootViewController is not {} host || filePicker is not null)return;
        var picker=new UIDocumentPickerViewController([UTTypes.Data],true);
        filePicker=picker;picker.AllowsMultipleSelection=false;
        picker.WasCancelled+=(_,_)=>filePicker=null;
        picker.DidPickDocumentAtUrls+=(_,args)=>
        {
            filePicker=null;
            if(args.Urls.FirstOrDefault() is not {} url || url.Path is not {} path || Hidden || !ReferenceEquals(session,World))return;
            try
            {
                using var file=File.OpenRead(path);
                if(file.Length>1024*1024)throw new InvalidDataException("This file is too large for a character list.");
                using var reader=new StreamReader(file,System.Text.Encoding.Latin1,true);
                var preview=SocialImportPreview.Read(path,reader);
                var names=session.SocialDirectory.Names(preview.Kind);
                if(names is null){status.Text="Wait for your server list before importing.";return;}
                preview=new(preview.Kind,preview.Names.Except(names,StringComparer.OrdinalIgnoreCase).ToArray());
                int count=preview.Names.Count;
                if(count==0){status.Text="There are no new character names in this file.";return;}
                var list=preview.Kind==SocialListKind.Friends?"Friends":"Ignore";
                var confirm=new DesktopConfirmation(null,"Import "+list,$"Add {count} new names from {Path.GetFileName(path)} to your {list} list?","Import",()=>
                {
                    if(Hidden || !ReferenceEquals(session,World))return;
                    Select(preview.Kind);
                    if(!session.RequestSocialImport(preview))status.Text="The list changed. Reopen the file to review it.";
                    else Update();
                },()=>{});
                void Review(){if(!Hidden && ReferenceEquals(World,session) && host.PresentedViewController is null)confirm.Open(host);}
                if(picker.PresentingViewController is not null)picker.DismissViewController(true,Review);else Review();
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {status.Text=ex is InvalidDataException?ex.Message:"Could not read the selected file.";}
        };
        host.PresentViewController(picker,true,null);
    }
}
#endif
