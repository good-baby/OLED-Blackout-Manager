using System;
using System.Drawing;
using System.Collections.Generic;
using System.Runtime.InteropServices;
namespace Blackout {
// Only borrow a window with no existing region. Never discard an app-defined shape.
internal sealed class LayerClip : IDisposable {
    [DllImport("user32.dll",SetLastError=true)] static extern int SetWindowRgn(IntPtr window,IntPtr rgn,bool redraw);
    [DllImport("user32.dll")] static extern int GetWindowRgn(IntPtr window,IntPtr rgn);
    [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int x,int y,int r,int b);
    [DllImport("gdi32.dll")] static extern int CombineRgn(IntPtr d,IntPtr a,IntPtr b,int op);
    [DllImport("gdi32.dll")] static extern bool EqualRgn(IntPtr a,IntPtr b);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr g);
    internal readonly PetOwner Target;
    IntPtr owned,read;
    Rectangle last;
    bool updating;
    internal int Writes,Error;
    internal bool Active {get{return owned!=IntPtr.Zero;}}
    internal LayerClip(PetOwner target){Target=target;read=CreateRectRgn(0,0,0,0);}
    internal bool Matches(){
        return Active&&GetWindowRgn(Target.Hwnd,read)!=0&&EqualRgn(owned,read);
    }
    bool Release() {
        if(!Active)return true;
        if(Target.Valid&&Matches()&&SetWindowRgn(Target.Hwnd,IntPtr.Zero,true)==0) {
            Error=Marshal.GetLastWin32Error();return false;
        }
        DeleteObject(owned);owned=IntPtr.Zero;return true;
    }
    internal void Update(List<Rectangle> holes,bool force){
        if(updating||read==IntPtr.Zero)return;
        updating=true;
        try {
            Win.Rect bounds;
            if(holes.Count==0||!Win.GetWindowRect(Target.Hwnd,out bounds)||!Win.IsWindowVisible(Target.Hwnd)){
                last=Rectangle.Empty;Release();return;
            }
            Rectangle r=bounds.Box;
            if(!force&&r==last)return;
            last=r;
            if(!Target.Valid)return;
            bool needed=false;
            foreach(var h in holes)if(r.IntersectsWith(h)){needed=true;break;}
            if(!needed){Release();return;}
            bool present=GetWindowRgn(Target.Hwnd,read)!=0;
            if(present&&(!Active||!EqualRgn(owned,read))){Release();Error=-1;return;}
            IntPtr shape=CreateRectRgn(0,0,r.Width,r.Height),copy=IntPtr.Zero;
            if(shape==IntPtr.Zero){Error=-2;return;}
            try {
                foreach(var h in holes){
                    Rectangle x=Rectangle.Intersect(h,r);
                    if(x.Width<=0||x.Height<=0)continue;
                    IntPtr cut=CreateRectRgn(x.Left-r.Left,x.Top-r.Top,x.Right-r.Left,x.Bottom-r.Top);
                    if(cut==IntPtr.Zero){Error=-2;return;}
                    try{if(CombineRgn(shape,shape,cut,4)==0){Error=-2;return;}}
                    finally{DeleteObject(cut);}
                }
                if(present&&EqualRgn(shape,read)){Error=0;return;}
                copy=CreateRectRgn(0,0,0,0);
                if(copy==IntPtr.Zero||CombineRgn(copy,shape,IntPtr.Zero,5)==0){Error=-2;return;}
                if(SetWindowRgn(Target.Hwnd,shape,true)==0){Error=Marshal.GetLastWin32Error();return;}
                shape=IntPtr.Zero; // USER owns it now.
                if(Active)DeleteObject(owned);
                owned=copy;copy=IntPtr.Zero;Writes++;Error=0;
            }finally{
                if(shape!=IntPtr.Zero)DeleteObject(shape);
                if(copy!=IntPtr.Zero)DeleteObject(copy);
            }
        }finally{updating=false;}
    }
    public void Dispose(){
        updating=true;
        if(!Release())Release();
        if(Active){DeleteObject(owned);owned=IntPtr.Zero;}
        if(read!=IntPtr.Zero){DeleteObject(read);read=IntPtr.Zero;}
    }
}
internal sealed class Clipping : IDisposable {
    internal readonly List<LayerClip> layers=new List<LayerClip>();
    readonly List<IntPtr> hooks=new List<IntPtr>();
    readonly Win.EventProc moved;
    List<Rectangle> holes=new List<Rectangle>();
    bool closed;
    internal int Events;
    internal Clipping(List<PetOwner> targets) {
        moved=OnMove;
        var seen=new HashSet<int>();
        foreach(var target in targets)if(target.Valid){
            if(!seen.Contains(target.tid)){
                IntPtr h=Win.SetWinEventHook(0x800B,0x800B,IntPtr.Zero,moved,(uint)target.pid,(uint)target.tid,2);
                if(h==IntPtr.Zero)continue;
                seen.Add(target.tid);hooks.Add(h);
            }
            layers.Add(new LayerClip(target));
        }
    }
    internal void Set(List<Rectangle> areas){
        holes=areas;Refresh();
    }
    internal void Refresh(){
        if(!closed)foreach(var c in layers)c.Update(holes,true);
    }
    void OnMove(IntPtr h,uint kind,IntPtr hwnd,int obj,int child,uint thread,uint time){
        if(closed||obj!=0||child!=0)return;
        Events++;
        foreach(var c in layers)if(c.Target.Hwnd==hwnd)c.Update(holes,false);
    }
    public void Dispose(){
        if(closed)return;
        closed=true;
        foreach(var hook in hooks)Win.UnhookWinEvent(hook);
        foreach(var c in layers)c.Dispose();
    }
}
}
