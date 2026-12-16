#if MACCATALYST
using CoreGraphics;
using UIKit;

namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private enum DesktopMapMode { Cycle,Overlay,Radar }
    private static readonly string[] MapModeLabels=["Cycle","Overlay only","Radar only"];
    private static readonly string[] RadarCornerLabels=["Lower left","Lower right","Upper left","Upper right"];
    private DesktopMapMode desktopMapMode=(DesktopMapMode)DesktopInputSettings.ReadChoice(DesktopInputSettings.MapModeKey,3,0);
    private int radarCorner=DesktopInputSettings.ReadChoice(DesktopInputSettings.RadarCornerKey,4,3);
    private bool desktopOverlayOpen;
    private bool radarCoordinates=DesktopInputSettings.Read(DesktopInputSettings.RadarCoordsKey),radarOpen;

    private void SetDesktopOverlay(bool open)
    {
        desktopOverlayOpen=open;RefreshPanel();
        if(open){StopControls();MapOpened?.Invoke();}
    }
    private void CycleDesktopMap()
    {
        if(!mapOverview.Hidden)
        {
            SetDesktopOverlay(false);radarOpen=desktopMapMode==DesktopMapMode.Cycle;
        }
        else if(radarOpen || desktopMapMode==DesktopMapMode.Radar)radarOpen=!radarOpen;
        else SetDesktopOverlay(true);
        SetNeedsLayout();
    }
#if DEBUG
    internal void PreviewRadar()
    {
        string drawerBefore=selected;bool expandedBefore=expanded;
        desktopMapMode=DesktopMapMode.Cycle;
        CycleDesktopMap();
        if(mapOverview.Hidden)throw new InvalidOperationException("Map button did not open the overlay.");
        CycleDesktopMap();
        if(!mapOverview.Hidden || !radarOpen)throw new InvalidOperationException("Map button did not open the radar.");
        CycleDesktopMap();
        if(radarOpen || !mapOverview.Hidden || selected!=drawerBefore || expanded!=expandedBefore)throw new InvalidOperationException("Map button did not close the radar.");
        desktopMapMode=DesktopMapMode.Radar;CycleDesktopMap();
        SetNeedsLayout();LayoutIfNeeded();
    }
#endif
    private void ChangeDesktopMapMode()
    {
        desktopMapMode=(DesktopMapMode)DesktopInputSettings.CycleChoice(DesktopInputSettings.MapModeKey,3,0);
        if(desktopMapMode==DesktopMapMode.Radar && !mapOverview.Hidden){SetDesktopOverlay(false);radarOpen=true;}
        else if(desktopMapMode==DesktopMapMode.Overlay && radarOpen){radarOpen=false;SetDesktopOverlay(true);}
        UpdateRadarOptionLabels();SetNeedsLayout();
    }
    private void ChangeRadarCorner()
    {
        radarCorner=DesktopInputSettings.CycleChoice(DesktopInputSettings.RadarCornerKey,4,3);
        UpdateRadarOptionLabels();SetNeedsLayout();
    }
    private void ToggleRadarCoordinates()
    {
        DesktopInputSettings.Toggle(DesktopInputSettings.RadarCoordsKey);
        radarCoordinates=DesktopInputSettings.Read(DesktopInputSettings.RadarCoordsKey);
        UpdateRadarOptionLabels();SetNeedsLayout();
    }
    private void UpdateRadarOptionLabels()
    {
        void Label(string key,string title,string value)
        {
            if(moreMenu.ActionButton(key) is not {} button)return;
            button.SetTitle($"{title} · {value}",UIControlState.Normal);button.AccessibilityValue=value;
        }
        Label(DesktopInputSettings.MapModeKey,"Map button",MapModeLabels[(int)desktopMapMode]);
        Label(DesktopInputSettings.RadarCornerKey,"Radar position",RadarCornerLabels[radarCorner]);
        Label(DesktopInputSettings.RadarCoordsKey,"Radar coordinates",radarCoordinates?"On":"Off");
    }
    private void LayoutRadar()
    {
        bool visible=radarOpen && mapOverview.Hidden && !sceneLocked && mapLoading.Hidden;
        if(!visible){mapOverview.HideRadar();return;}
        var bounds=World.Bounds;
        var width=Math.Min(bounds.Width*.30,180);var height=Math.Min(bounds.Height*.40,width*.72);
        if(width<=0 || height<=0)return;
        var x=radarCorner%2==1?bounds.Width-width-5:5;
        var y=radarCorner>=2?5:bounds.Height-height-5;
        mapOverview.DisplayRadar(World,new CGRect(x,y,width,height),radarCoordinates);
    }
}
#endif
