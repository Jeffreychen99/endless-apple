#if MACCATALYST
using Foundation;
using UIKit;
namespace Endless.Apple.iOS;

internal sealed partial class DesktopSocialView
{
    internal void ExportLists()
    {
        if(World?.SocialDirectory is not {Friends:{} friends,Ignored:{} ignored})
        {status.Text="Wait for both server lists before exporting.";return;}
        if(filePicker is not null || Window?.RootViewController is not {} host)return;
        string folder=Path.Combine(Path.GetTempPath(),"eo-contacts-"+Guid.NewGuid());
        try
        {
            System.IO.Directory.CreateDirectory(folder);
            NSUrl Write(string filename,IReadOnlyList<string> names)
            {
                string path=Path.Combine(folder,filename);
                File.WriteAllText(path,string.Join("\r\n",names)+"\r\n",System.Text.Encoding.Latin1);
                return NSUrl.FromFilename(path);
            }
            var picker=new UIDocumentPickerViewController([Write("friends.ini",friends),Write("ignore.ini",ignored)],true);
            filePicker=picker;
            void Finish(){filePicker=null;System.IO.Directory.Delete(folder,true);}
            picker.WasCancelled+=(_,_)=>Finish();
            picker.DidPickDocumentAtUrls+=(_,_)=>Finish();
            host.PresentViewController(picker,true,null);
        }
        catch(IOException){filePicker=null;if(System.IO.Directory.Exists(folder))System.IO.Directory.Delete(folder,true);status.Text="Could not export contacts.";}
    }
}
#endif
