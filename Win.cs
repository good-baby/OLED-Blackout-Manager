using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.ComponentModel;

namespace Blackout {
internal static class Win {
    internal const int Popup=unchecked((int)0x80000000), Tool=0x80, Layer=0x80000,
        Pass=0x20, Inactive=0x08000000, Top=8, NoActivate=16, NoMove=2, NoSize=1,
        Show=64, Hide=128, NoZ=4, NoOwner=512;
    internal static readonly IntPtr Above=new IntPtr(-1);
    internal const int Paint=0x0F, Erase=0x14, MouseActivate=0x21, SetCursorMessage=0x20,
        Move=0x200, LeftDown=0x201, LeftUp=0x202, RightDown=0x204, RightUp=0x205,
        Cancel=0x1f, CaptureChanged=0x215, Close=0x10, Activate=6, DisplayChanged=0x7E,
        TrayMsg=0x8001, RaiseMenu=0x8002, EndSession=0x16, Recheck=0x8003;

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect {
        internal int L,T,R,B;
        public Rectangle Box { get { return Rectangle.FromLTRB(L,T,R,B); } }
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct PaintInfo {
        public IntPtr hdc; public int erase; public Rect rect;
        public int restore,incUpdate; public long r1,r2,r3,r4;
    }
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    internal struct IconData {
        public int size; public IntPtr window; public int id, flags, callback;
        public IntPtr icon;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string tip;
        public int state,mask;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)] public string info;
        public int version;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)] public string title;
        public int infoFlags; public Guid guid; public IntPtr balloon;
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)] internal static extern bool Shell_NotifyIcon(int action,ref IconData data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern int RegisterWindowMessage(string name);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern IntPtr FindWindow(string cls,string title);
    [DllImport("user32.dll")] internal static extern bool PostMessage(IntPtr h,int m,IntPtr w,IntPtr l);
    [DllImport("user32.dll")] internal static extern bool AllowSetForegroundWindow(int pid);
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] internal static extern int GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll")] internal static extern IntPtr GetWindow(IntPtr h,int cmd);
    [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr h,out Rect r);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] internal static extern bool ShowWindow(IntPtr h,int how);
    [DllImport("user32.dll")] internal static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] internal static extern IntPtr LoadCursor(IntPtr h,IntPtr name);
    [DllImport("user32.dll")] internal static extern IntPtr SetCursor(IntPtr h);
    [DllImport("user32.dll")] internal static extern IntPtr SetCapture(IntPtr h);
    [DllImport("user32.dll")] internal static extern IntPtr GetCapture();
    [DllImport("user32.dll")] internal static extern bool ReleaseCapture();
    [DllImport("user32.dll",SetLastError=true)] internal static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,int flags);
    [DllImport("user32.dll",SetLastError=true)] internal static extern bool SetLayeredWindowAttributes(IntPtr h,int rgb,byte alpha,int flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern int GetWindowLong(IntPtr h,int index);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)] internal static extern int SetWindowLong(IntPtr h,int index,int val);
    [DllImport("user32.dll")] internal static extern IntPtr BeginPaint(IntPtr h,out PaintInfo ps);
    [DllImport("user32.dll")] internal static extern bool EndPaint(IntPtr h,ref PaintInfo ps);
    [DllImport("user32.dll")] internal static extern bool UpdateWindow(IntPtr h);
    [DllImport("gdi32.dll")] internal static extern IntPtr GetStockObject(int id);
    [DllImport("user32.dll")] internal static extern int FillRect(IntPtr dc, ref Rect r,IntPtr brush);
    [DllImport("dwmapi.dll")] internal static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int value,int size);
    [DllImport("user32.dll")] internal static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll")] internal static extern bool DestroyMenu(IntPtr menu);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern bool AppendMenu(IntPtr menu,int flags,IntPtr command,string text);
    [DllImport("user32.dll")] internal static extern int TrackPopupMenuEx(IntPtr menu,int flags,int x,int y,IntPtr owner,IntPtr info);
    internal delegate void EventProc(IntPtr hook,uint ev,IntPtr wnd,int obj,int child,uint thread,uint time);
    [DllImport("user32.dll")] internal static extern IntPtr SetWinEventHook(uint from,uint to,IntPtr module,EventProc proc,uint process,uint thread,uint flags);
    [DllImport("user32.dll")] internal static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] internal static extern int GetSystemMetrics(int index);
    internal static Rectangle Desktop {
        get {return new Rectangle(GetSystemMetrics(76),GetSystemMetrics(77),GetSystemMetrics(78),GetSystemMetrics(79));}
    }
    internal static Point CursorPoint {
        get {Point p; GetCursorPos(out p);return p;}
    }
    internal static void Check(bool ok) { if(!ok)throw new Win32Exception(Marshal.GetLastWin32Error()); }
}
}
