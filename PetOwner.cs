using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Text;
using System.Runtime.InteropServices;

namespace Blackout {
internal sealed class PetOwner {
    const string PetClass="NekoTrakNativePetOverlay";
    delegate bool EnumProc(IntPtr h,IntPtr arg);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb,IntPtr arg);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder b,int len);
    internal readonly IntPtr Hwnd;
    internal readonly int pid,tid;
    PetOwner(IntPtr h,int p,int t) {Hwnd=h;pid=p;tid=t;}
    static bool IsOverlay(IntPtr h){
        var cls=new StringBuilder(128);
        return GetClassName(h,cls,cls.Capacity)>0&&cls.ToString()==PetClass;
    }
    internal bool Valid {
        get {
            int p;
            return Win.GetWindowThreadProcessId(Hwnd,out p)==tid&&pid==p&&IsOverlay(Hwnd);
        }
    }
    // Enumerate on startup or on the user's explicit reconnect command only.
    // Include the labels window even when no player names are currently visible.
    internal static List<PetOwner> Discover() {
        var hits=new List<PetOwner>();
        EnumWindows(delegate(IntPtr h,IntPtr unused){
            if(!IsOverlay(h))return true;
            int p;int t=Win.GetWindowThreadProcessId(h,out p);
            if(t==0)return true;
            try {
                using(var proc=Process.GetProcessById(p)){
                    if(string.Equals(proc.ProcessName,"NekoTrak",StringComparison.OrdinalIgnoreCase))
                        hits.Add(new PetOwner(h,p,t));
                }
            }catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
            return true;
        },IntPtr.Zero);
        // Prefer the interactive pet layer as owner over the click-through name tags.
        hits.Sort((a,b)=>(Win.GetWindowLong(a.Hwnd,-20)&Win.Pass).CompareTo(Win.GetWindowLong(b.Hwnd,-20)&Win.Pass));
        return hits;
    }
}
}
