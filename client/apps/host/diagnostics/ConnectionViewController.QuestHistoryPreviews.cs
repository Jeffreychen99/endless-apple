#if DEBUG
using Foundation;
using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

public sealed partial class ConnectionViewController
{
    private static void ConfigureQuestHistoryPreview(GameHudView hud)
    {
        WorldQuestHistory? history=null;var requests=0;
        hud.QuestHistoryRequested+=async ()=>
        {
            var request=++requests;hud.UpdateQuestHistory(history,true,"Loading completed quests…");await Task.Delay(700);
            if(request>1 && NSProcessInfo.ProcessInfo.Arguments.Contains("--quest-history-failure-preview"))
            {hud.UpdateQuestHistory(history,false,"Completed quests unavailable. Refresh to retry.");return;}
            byte[] header=[38,57,..EoWire.Number(2,1),1,1,1,1,1,1,1,1,255,255];
            int[] ids=NSProcessInfo.ProcessInfo.Arguments.Contains("--quest-history-empty-preview")?[]:[7,85,46,64000,7];
            history=WorldQuestHistory.Parse([..header,..ids.SelectMany(id=>EoWire.Number(id,2))]);hud.UpdateQuestHistory(history,false,null);
        };
    }
}
#endif
