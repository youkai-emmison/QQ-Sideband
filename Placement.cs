using System;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Forms=System.Windows.Forms;

namespace Sideband {
internal sealed partial class App {
    static string PositionFile => Path.Combine(Path.GetDirectoryName(Config),"position.txt");
    Point? anchor;
    bool dragging;

    static Point? ReadPosition(string file) {
        try {
            if(!File.Exists(file))return null;
            string[] parts=File.ReadAllText(file).Split(',');
            if(parts.Length==2 && int.TryParse(parts[0],out int x) && int.TryParse(parts[1],out int y)
                && Math.Abs((long)x)<1000000 && Math.Abs((long)y)<1000000) return new Point(x,y);
        } catch(IOException) { }
          catch(UnauthorizedAccessException) { }
        return null;
    }
    static void WritePosition(string file,Point? point) {
        if(!point.HasValue){File.Delete(file);return;}
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file,$"{Math.Round(point.Value.X)},{Math.Round(point.Value.Y)}");
    }
    static Point Fit(Point desired,Rect bounds,double width,double height) {
        return new Point(Math.Max(bounds.Left,Math.Min(desired.X,bounds.Right-width)),
                         Math.Max(bounds.Top,Math.Min(desired.Y,bounds.Bottom-height)));
    }
    void Position() {
        if(dragging)return;
        var bounds=SystemParameters.WorkArea;
        var desired=anchor??new Point(bounds.Right-window.Width-24,bounds.Top+bounds.Height*0.21);
        if(anchor.HasValue) {
            // WPF uses logical units, Screen uses virtual desktop pixel coordinates.
            var dpi=VisualTreeHelper.GetDpi(window);
            var center=new System.Drawing.Point(
                (int)Math.Round((desired.X+window.Width/2)*dpi.DpiScaleX),
                (int)Math.Round((desired.Y+Math.Min(80,window.ActualHeight/2))*dpi.DpiScaleY));
            var area=Forms.Screen.FromPoint(center).WorkingArea;
            bounds=new Rect(area.Left/dpi.DpiScaleX,area.Top/dpi.DpiScaleY,
                            area.Width/dpi.DpiScaleX,area.Height/dpi.DpiScaleY);
        }
        var fitted=Fit(desired,bounds,window.Width,window.ActualHeight+(anchor.HasValue?0:16));
        window.Left=fitted.X;
        window.Top=fitted.Y;
    }
    void RememberPosition(Point? point) {
        anchor=point;
        Position();
        try {WritePosition(PositionFile,anchor);}
        catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException) {
            MessageBox.Show("窗口已移动，但无法保存位置。请检查本机配置目录的写入权限。");
        }
    }
    void DragPanel(object sender,MouseButtonEventArgs e) {
        if(e.ButtonState!=MouseButtonState.Pressed || dragging || active==null)return;
        e.Handled=true;
        var before=new Point(window.Left,window.Top);
        dragging=true;
        try {window.DragMove();}
        finally {dragging=false;}
        if(!window.IsVisible)return;
        var after=new Point(window.Left,window.Top);
        if((after-before).Length>0.5)RememberPosition(after);
        active?.Touch();
    }
}
}
