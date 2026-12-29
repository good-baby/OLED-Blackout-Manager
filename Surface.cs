using System;
using System.Drawing;
using System.Windows.Forms;

namespace Blackout {
// Both the preview and final masks use an opaque, uniform black GDI surface.
// The temporary input surface used to select a region is dimmed and clickable.
internal class Surface : NativeWindow, IDisposable {
    internal Rectangle Bounds {get;private set;}
    internal bool Visible;
    Glass glass;
    internal Action<Rectangle,bool> Dragged;
    internal Action<IntPtr> RequestMenu;
    const int LeftEdge=1,RightEdge=2,TopEdge=4,BottomEdge=8;
    int edges;
    Rectangle originBox;
    internal bool ResizePending {get;private set;}
    int Hit(Point p){
        int w=Bounds.Width,h=Bounds.Height;
        int x=Math.Min(10,w/3),y=Math.Min(10,h/3);
        return (p.X<x?LeftEdge:p.X>=w-x?RightEdge:0) |
               (p.Y<y?TopEdge:p.Y>=h-y?BottomEdge:0);
    }
    void ShowCursor(){
        Point p=Win.CursorPoint;p.Offset(-Bounds.X,-Bounds.Y);
        int hit=moving?edges:Hit(p);
        int id=hit==0?32646:(hit&3)==0?32645:(hit&12)==0?32644:
            hit==(LeftEdge|TopEdge)||hit==(RightEdge|BottomEdge)?32642:32643;
        Win.SetCursor(Win.LoadCursor(IntPtr.Zero,new IntPtr(id)));
    }
    Timer dragWatch;
    Point grab;
    bool moving,moved;
    static Point Local(Message m){
        long p=m.LParam.ToInt64();
        return new Point(unchecked((short)p),unchecked((short)(p>>16)));
    }
    void MoveGlass(Point p){
        int dx=p.X-grab.X,dy=p.Y-grab.Y;
        Rectangle next=originBox;
        if(edges==0)next.Offset(dx,dy);
        else{
            int l=next.Left,r=next.Right,t=next.Top,b=next.Bottom;
            int minW=Math.Min(24,next.Width),minH=Math.Min(24,next.Height);
            if((edges&LeftEdge)!=0)l=Math.Min(l+dx,r-minW);
            if((edges&RightEdge)!=0)r=Math.Max(r+dx,l+minW);
            if((edges&TopEdge)!=0)t=Math.Min(t+dy,b-minH);
            if((edges&BottomEdge)!=0)b=Math.Max(b+dy,t+minH);
            next=Rectangle.FromLTRB(l,t,r,b);
        }
        if(next==Bounds)return;
        if(!Win.SetWindowPos(Handle,IntPtr.Zero,next.X,next.Y,next.Width,next.Height,
            Win.NoActivate|Win.NoZ|Win.NoOwner|(edges==0?Win.NoSize:0)))return;
        Bounds=next;
        if(edges!=0&&glass!=null){
            ResizePending=true;
            glass.PreviewSize(next.Width,next.Height);
        }
        moved=true;
        if(Dragged!=null)Dragged(Bounds,false);
    }
    void EndDrag(){
        if(!moving)return;
        moving=false;dragWatch.Stop();
        if(Win.GetCapture()==Handle)Win.ReleaseCapture();
        if(moved&&Dragged!=null)Dragged(Bounds,true);
    }
    void StartDrag(Point p){
        if(dragWatch==null){
            // A non-activating window can lose mouse messages when the pointer outruns it.
            dragWatch=new Timer{Interval=16};
            dragWatch.Tick+=delegate{
                if(!moving)return;
                if((Win.GetAsyncKeyState(Win.GetSystemMetrics(23)!=0?2:1)&0x8000)==0){EndDrag();return;}
                Point cursor;if(Win.GetCursorPos(out cursor))MoveGlass(cursor);
            };
        }
        originBox=Bounds;edges=Hit(p);
        grab=p;grab.Offset(Bounds.Location);moved=false;moving=true;
        Win.SetCapture(Handle);dragWatch.Start();
    }
    internal bool Frosted {get;private set;}
    internal void Render(Rectangle box,Appearance style) {
        if(Frosted){
            if(glass==null)glass=new Glass(Handle);
            glass.Draw(box.Width,box.Height,style.Kind,style.Radius,style.Fade,style.Shade,style.Blur);
            ResizePending=false;
        }
        Put(box);
    }
    internal bool Through { get {return (Win.GetWindowLong(Handle,-20)&Win.Pass)!=0;} }
    internal Surface(bool pass,bool selector=false,IntPtr owner=default(IntPtr),bool frosted=false) {
        Frosted=frosted;
        CreateParams cp=new CreateParams();
        cp.Style=Win.Popup;
        // WS_POPUP uses this argument as its owner, never as a child-window parent.
        cp.Parent=owner;
        cp.ExStyle=Win.Tool|Win.Layer|Win.Top|(selector?0:Win.Inactive)|(pass?Win.Pass:0);
        if(frosted)cp.ExStyle|=0x200000; // WS_EX_NOREDIRECTIONBITMAP
        cp.Width=1; cp.Height=1;
        CreateHandle(cp);
        if(owner!=IntPtr.Zero&&Win.GetWindow(Handle,4)!=owner) {
            DestroyHandle();
            throw new InvalidOperationException("无法建立窗口从属关系。");
        }
        int on=1,off=0;
        Win.DwmSetWindowAttribute(Handle,3,ref on,4);  // Suppress transitions
        Win.DwmSetWindowAttribute(Handle,33,ref on,4); // Square corners on Windows 11
        Win.DwmSetWindowAttribute(Handle,34,ref off,4);
        Win.Check(Win.SetLayeredWindowAttributes(Handle,0,selector?(byte)36:(byte)255,2));
    }
    internal void SetThrough(bool value) {
        if(value)EndDrag();
        int old=Win.GetWindowLong(Handle,-20);
        int style=value?(old|Win.Pass):(old&~Win.Pass);
        if(old==style)return;
        Win.Check(Win.SetWindowLong(Handle,-20,style)!=0);
        Win.Check(Win.SetWindowPos(Handle,IntPtr.Zero,0,0,0,0,Win.NoActivate|Win.NoZ|Win.NoSize|Win.NoMove|32));
    }
    internal void Put(Rectangle r,bool activate=false) {
        if(r.Width<=0||r.Height<=0)return;
        Win.Check(Win.SetWindowPos(Handle,Win.Above,r.Left,r.Top,r.Width,r.Height,
                  Win.NoOwner|Win.Show|(activate?0:Win.NoActivate)));
        Bounds=r; Visible=true;
        Win.UpdateWindow(Handle);
    }
    internal void Hide() {
        EndDrag();
        Visible=false;
        Win.ShowWindow(Handle,0);
    }
    internal void Raise() {
        Win.SetWindowPos(Handle,Win.Above,0,0,0,0,Win.NoOwner|Win.NoActivate|Win.Show|Win.NoSize|Win.NoMove);
    }
    protected override void WndProc(ref Message m) {
        if(Frosted){
            if(m.Msg==Win.SetCursorMessage&&!Through){ShowCursor();m.Result=new IntPtr(1);return;}
            if(m.Msg==Win.RightUp&&!moving&&!Through&&RequestMenu!=null){RequestMenu(Handle);return;}
            if(m.Msg==Win.LeftDown&&!Through){StartDrag(Local(m));return;}
            if(moving){
                if(m.Msg==Win.Move||m.Msg==Win.LeftUp){
                    var p=Local(m);p.Offset(Bounds.Location);
                    if(m.Msg==Win.LeftUp||(m.WParam.ToInt64()&1)!=0)MoveGlass(p);
                    if(m.Msg==Win.LeftUp||(m.WParam.ToInt64()&1)==0)EndDrag();
                    return;
                }
                if(m.Msg==0x82)ResizePending=false;
                if(m.Msg==Win.Cancel||m.Msg==Win.CaptureChanged||m.Msg==0x82)EndDrag();
            }
        }
        switch(m.Msg) {
        case Win.Paint:
            Win.PaintInfo ps;
            IntPtr dc=Win.BeginPaint(Handle,out ps);
            if(!Frosted)Win.FillRect(dc,ref ps.rect,Win.GetStockObject(4));
            Win.EndPaint(Handle,ref ps); m.Result=IntPtr.Zero; return;
        case Win.Erase: m.Result=new IntPtr(1);return;
        case Win.MouseActivate: m.Result=new IntPtr(3);return;
        case Win.Close: return;
        case 0x84: m.Result=new IntPtr(1);return; // HTCLIENT
        }
        base.WndProc(ref m);
    }
    public virtual void Dispose() {
        ResizePending=false;
        EndDrag();
        if(dragWatch!=null){dragWatch.Dispose();dragWatch=null;}
        if(glass!=null){glass.Dispose();glass=null;}
        if(Handle!=IntPtr.Zero) DestroyHandle();
    }
}
internal sealed class Selection : Surface {
    private readonly Surface preview;
    private readonly Action<Rectangle> done;
    private Point origin;
    private bool dragging,ready,ended;
    internal Selection(Action<Rectangle> onDone):base(false,true) {
        preview=new Surface(true);
        done=onDone;
    }
    internal void Start() {
        Start(Win.Desktop,true);
    }
    internal void Start(Rectangle desktop,bool activate) {
        Put(desktop,activate);
        if(activate)Win.SetForegroundWindow(Handle);
        ready=true;
        if(activate)Crosshair();
    }
    Point FromMouseMessage(Message m) {
        // Mouse coordinates are signed client pixels, including monitors left of the primary.
        if(Bounds.Width>32767||Bounds.Height>32767)return Win.CursorPoint;
        long p=m.LParam.ToInt64();
        return new Point(Bounds.Left+unchecked((short)p),Bounds.Top+unchecked((short)(p>>16)));
    }
    static void Crosshair(){Win.SetCursor(Win.LoadCursor(IntPtr.Zero,new IntPtr(32515)));}
    static Rectangle Box(Point a,Point b) {
        return Rectangle.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X),Math.Max(a.Y,b.Y));
    }
    internal void Finish(Rectangle result) {
        if(ended)return;
        ended=true;
        if(Win.GetCapture()==Handle)Win.ReleaseCapture();
        Hide(); preview.Hide();
        done(result);
    }
    protected override void WndProc(ref Message m) {
        if(ready&&!ended) {
            switch(m.Msg) {
            case Win.SetCursorMessage: Crosshair();m.Result=new IntPtr(1);return;
            case Win.LeftDown:
                origin=FromMouseMessage(m);dragging=true;Win.SetCapture(Handle);return;
            case Win.Move:
                if(dragging) {
                    Rectangle area=Box(origin,FromMouseMessage(m));
                    if(area.Width>0&&area.Height>0)preview.Put(area);
                    else preview.Hide();
                }
                return;
            case Win.LeftUp:
                if(dragging) {
                    Rectangle area=Box(origin,FromMouseMessage(m));
                    Finish(area.Width>=2&&area.Height>=2?area:Rectangle.Empty);
                }
                return;
            case Win.RightDown: case Win.Cancel: case Win.Close: Finish(Rectangle.Empty);return;
            case Win.CaptureChanged: if(dragging){Finish(Rectangle.Empty);return;}break;
            case Win.Activate: if((m.WParam.ToInt64()&65535)==0){Finish(Rectangle.Empty);return;}break;
            }
        }
        base.WndProc(ref m);
    }
    public override void Dispose(){
        ended=true;
        if(Win.GetCapture()==Handle)Win.ReleaseCapture();
        preview.Dispose();base.Dispose();
    }
}
}
