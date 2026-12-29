using System;
using System.Drawing;
using System.IO;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using Timer=System.Windows.Forms.Timer;

[assembly:AssemblyTitle("OLED Blackout Manager")]
[assembly:AssemblyProduct("OLED Blackout Manager")]
[assembly:AssemblyDescription("Windows 纯黑遮罩管理器")]
[assembly:AssemblyVersion("1.3.2.0")]
[assembly:AssemblyFileVersion("1.3.2.0")]
namespace Blackout {
internal sealed class MenuSet : IDisposable {
    internal readonly IntPtr Root=Win.CreatePopupMenu();
    readonly List<Action> actions=new List<Action>();
    internal void Item(IntPtr menu,string title,Action action,bool tick=false,bool disabled=false) {
        actions.Add(action);
        Win.AppendMenu(menu,(tick?8:0)|(disabled?3:0),new IntPtr(actions.Count),title);
    }
    internal void Rule(IntPtr menu) { Win.AppendMenu(menu,0x800,IntPtr.Zero,null); }
    internal IntPtr Sub(string title) {
        IntPtr menu=Win.CreatePopupMenu();
        Win.AppendMenu(Root,16,menu,title);return menu;
    }
    internal Action Choose(IntPtr owner) {
        Point p=Win.CursorPoint;
        int cmd=Win.TrackPopupMenuEx(Root,0x100|0x4000|2,p.X,p.Y,owner,IntPtr.Zero);
        return cmd>0&&cmd<=actions.Count?actions[cmd-1]:null;
    }
    public void Dispose(){Win.DestroyMenu(Root);}
}
internal sealed class Manager : NativeWindow, IDisposable {
    internal const string Host="OLED Blackout Manager / Tray / 68DFD681";
    readonly int taskbarCreated=Win.RegisterWindowMessage("TaskbarCreated");
    readonly Timer watch=new Timer{Interval=1600}, sooner=new Timer{Interval=120},
                   revive=new Timer{Interval=3000}, displays=new Timer{Interval=550};
    readonly Layout layout;
    readonly Icon icon;
    Win.IconData data;
    readonly Win.EventProc changed, reordered;
    readonly List<IntPtr> orderHooks=new List<IntPtr>();
    List<PetOwner> targets;
    Clipping clip;
    internal Clipping CurrentClip {get{return clip;}}
    bool repairing;
    internal int Repairs {get;private set;}
    internal int Signals {get;private set;}
    internal int BindCount {get{return targets.Count;}}
    internal int HookCount {get{return orderHooks.Count;}}
    internal IntPtr OwnerWindow {
        get {foreach(var t in targets)if(t.Valid)return t.Hwnd;return IntPtr.Zero;}
    }
    IntPtr foreground,show;
    bool busy,writingError,quitting,trayPresent;
    internal readonly List<Mask> Masks;
    internal Selection Current;
    internal Manager(string dir,string name) {
        layout=new Layout(dir); Masks=layout.Load();
        foreach(var mask in Masks)EnableMove(mask);
        CreateHandle(new CreateParams{Caption=name,Style=Win.Popup,ExStyle=Win.Tool});
        changed=OnWindowEvent;
        reordered=OnReorder;
        targets=PetOwner.Discover();
        icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        data=new Win.IconData{size=Marshal.SizeOf(typeof(Win.IconData)),icon=icon.Handle,
            window=Handle,id=1,callback=Win.TrayMsg,flags=7,tip=Startup.Name+"  ·  右键管理黑框"};
        revive.Tick+=delegate { RegisterIcon(); };
        displays.Tick+=delegate {displays.Stop();if(Current==null)ApplyAll();};
        sooner.Tick+=delegate {sooner.Stop();CheckOrder();};
        watch.Tick+=delegate {CheckOrder();};
        RegisterIcon();
        if(trayPresent)ApplyAll();
    }
    void RegisterIcon() {
        trayPresent=Win.Shell_NotifyIcon(0,ref data)||Win.Shell_NotifyIcon(1,ref data);
        revive.Enabled=!trayPresent;
        if(trayPresent&&revive.Tag!=null){revive.Tag=null;ApplyAll();}
        if(!trayPresent)revive.Tag=this;
    }
    internal void ApplyAll() {
        IntPtr owner=OwnerWindow;
        foreach(Mask m in Masks)m.Apply(owner);
        MonitorOrder();
    }
    internal void Reconnect(bool connect) {
        watch.Stop();StopHooks();
        targets=connect?PetOwner.Discover():new List<PetOwner>();
        ApplyAll();
    }
    void ReleaseRegions(){
        if(clip!=null){clip.Dispose();clip=null;}
    }
    internal void ToggleClipping(){
        layout.ClipEnabled=!layout.ClipEnabled;
        SyncRegions();Save();CheckOrder();
    }
    void SyncRegions(){
        if(!layout.ClipEnabled||targets.Count==0||quitting){ReleaseRegions();return;}
        var areas=new List<Rectangle>();
        foreach(var m in Masks)
            if(m.Enabled&&m.Window!=null&&m.Window.Visible&&m.Window.Handle!=IntPtr.Zero)
                areas.Add(m.Window.Bounds);
        if(areas.Count==0){ReleaseRegions();return;}
        if(clip==null)clip=new Clipping(targets);
        clip.Set(areas);
    }
    void Save() {
        try{layout.Store(Masks);writingError=false;}
        catch(Exception e){
            if(!writingError){writingError=true;Notice("未能保存黑框布局。\n"+e.Message);}
        }
    }
    void MonitorOrder() {
        SyncRegions();
        bool active=Masks.Exists(m=>m.Enabled);
        if(watch.Enabled==active)return;
        watch.Enabled=active;
        if(active) {
            // Subscribe only to foreground changes and newly shown windows.
            foreground=Win.SetWinEventHook(3,3,IntPtr.Zero,changed,0,0,2);
            show=Win.SetWinEventHook(0x8002,0x8002,IntPtr.Zero,changed,0,0,2);
            // LayerClip independently handles geometry changes for the existing overlays.
            HashSet<int> hooked=new HashSet<int>();
            foreach(var t in targets)if(t.Valid&&hooked.Add(t.tid)){
                IntPtr token=Win.SetWinEventHook(0x8004,0x8004,IntPtr.Zero,reordered,(uint)t.pid,(uint)t.tid,2);
                if(token!=IntPtr.Zero)orderHooks.Add(token);
            }
        }else StopHooks();
    }
    void StopHooks(){
        ReleaseRegions();
        foreach(IntPtr h in orderHooks)Win.UnhookWinEvent(h);
        orderHooks.Clear();
        if(foreground!=IntPtr.Zero)Win.UnhookWinEvent(foreground);
        if(show!=IntPtr.Zero)Win.UnhookWinEvent(show);
        foreground=show=IntPtr.Zero;sooner.Stop();
    }
    void OnReorder(IntPtr hook,uint ev,IntPtr w,int obj,int child,uint thread,uint time) {
        if(quitting||busy||Current!=null||repairing||!orderHooks.Contains(hook))return;
        Signals++;
        repairing=true;
        try {
            // Reorders can refer to the desktop rather than an overlay.
            // Only repair masks if a known overlay is actually ahead of them.
            foreach(Mask m in Masks) {
                if(!m.Enabled||m.Window==null)continue;
                IntPtr h=m.Window.Handle;
                for(int i=0;i<160&&h!=IntPtr.Zero;i++){
                    h=Win.GetWindow(h,3);
                    if(h==IntPtr.Zero)break;
                    bool match=false;
                    foreach(PetOwner t in targets)if(h==t.Hwnd){match=true;break;}
                    if(match&&Win.IsWindowVisible(h)){
                        m.Window.Raise();Repairs++;break;
                    }
                }
            }
        }finally{repairing=false;}
    }
    void OnWindowEvent(IntPtr hook,uint ev,IntPtr w,int obj,int child,uint thread,uint time) {
        if(quitting||busy||Current!=null||obj!=0||child!=0||w==IntPtr.Zero||sooner.Enabled)return;
        if(ev==0x8002&&(Win.GetWindowLong(w,-16)&0x40000000)!=0)return;
        if(watch.Enabled)sooner.Start();
    }
    bool IsMine(IntPtr h) {
        foreach(Mask m in Masks)if(m.Window!=null&&m.Window.Handle==h)return true;
        return h==Handle;
    }
    internal void CheckOrder() {
        if(busy||Current!=null||quitting)return;
        if(clip!=null)clip.Refresh();
        foreach(Mask m in Masks) {
            if(!m.Enabled||m.Window==null)continue;
            Surface s=m.Window;
            // Windows can destroy a popup when its owner closes. Rebuild from
            // our saved rectangle, without launching or looking for a process.
            if(s.Handle==IntPtr.Zero) {m.Apply(OwnerWindow);SyncRegions();continue;}
            if(!Win.IsWindowVisible(s.Handle)||(Win.GetWindowLong(s.Handle,-20)&Win.Top)==0) {
                s.Raise();continue;
            }
            IntPtr h=s.Handle;
            // Ignore our other masks so overlapping regions never reorder each other.
            for(int i=0;i<160;i++){
                h=Win.GetWindow(h,3); // GW_HWNDPREV
                if(h==IntPtr.Zero)break;
                if(IsMine(h)||!Win.IsWindowVisible(h)||Win.IsIconic(h))continue;
                Win.Rect r;
                if(Win.GetWindowRect(h,out r)&&s.Bounds.IntersectsWith(r.Box)) {
                    s.Raise();break;
                }
            }
        }
    }
    void EnableMove(Mask mask) {
        mask.RequestMenu=delegate(IntPtr hwnd){Win.PostMessage(Handle,Win.RaiseMenu,hwnd,IntPtr.Zero);};
        mask.Dragged=delegate(Rectangle area,bool finished){
            if(quitting)return;
            mask.Area=area;
            if(finished){
                Save();
                if(mask.Window!=null&&mask.Window.ResizePending&&mask.Enabled&&mask.Window.Handle!=IntPtr.Zero)
                    mask.Apply(OwnerWindow);
            }
            else SyncRegions();
        };
    }
    internal Mask Add(Rectangle r,bool glass=false) {
        int id=1;foreach(Mask x in Masks)id=Math.Max(id,x.Id+1);
        Mask m=new Mask(id,r,!glass,true);
        EnableMove(m);
        if(glass)m.Style.Kind=1;
        Masks.Add(m);
        m.Apply(OwnerWindow);MonitorOrder();Save();return m;
    }
    internal void Change(Mask m,Rectangle area,bool pass,bool visible) {
        m.Area=area;m.Pass=pass;m.Enabled=visible;m.Apply(OwnerWindow);MonitorOrder();Save();
    }
    internal void Delete(Mask m){Masks.Remove(m);m.Dispose();MonitorOrder();Save();}
    internal void SetAll(bool visible) {
        foreach(Mask m in Masks)m.Enabled=visible;ApplyAll();Save();
    }
    internal void SelectRegion(Mask edit,bool glass=false) {
        if(Current!=null)return;
        if(edit!=null&&edit.Window!=null){edit.Window.Hide();SyncRegions();}
        try{
            Current=new Selection(delegate(Rectangle area){
                Selection previous=Current;Current=null;
                previous.Dispose();
                if(quitting)return;
                if(area.IsEmpty){if(edit!=null)edit.Apply(OwnerWindow);SyncRegions();}
                else if(edit!=null)Change(edit,area,edit.Pass,true);
                else Add(area,glass);
                CheckOrder();
            });
            Current.Start();
        }catch{
            if(Current!=null)Current.Dispose();Current=null;
            if(edit!=null)edit.Apply(OwnerWindow);
            SyncRegions();
            throw;
        }
    }
    void AppearanceFor(Mask m){
        var original=m.Style.Copy();
        bool visible=m.Enabled,accepted=false;
        try{
            using(var dialog=new StyleDialog(m,delegate(Appearance a){
                m.Style=a;m.Enabled=true;m.Apply(OwnerWindow);SyncRegions();return !m.GlassFailed;
            })){
                accepted=dialog.ShowDialog()==DialogResult.OK;
                if(accepted){
                    m.Style=dialog.Value;
                    if((original.Kind==0)!=(m.Style.Kind==0))m.Pass=m.Style.Kind==0;
                }
            }
        }finally{
            if(!accepted)m.Style=original;
            m.Enabled=visible;m.Apply(OwnerWindow);MonitorOrder();
            if(accepted)Save();
        }
    }
    void MaskMenu(MenuSet menu,IntPtr sub,Mask m){
        menu.Item(sub,"外观与模糊…",delegate{AppearanceFor(m);});
        menu.Rule(sub);
        menu.Item(sub,m.Enabled?"隐藏":"显示",delegate{Change(m,m.Area,m.Pass,!m.Enabled);});
        menu.Item(sub,m.Style.Kind==0?"鼠标穿透":"鼠标穿透（关闭可拖动和缩放）",delegate{Change(m,m.Area,!m.Pass,m.Enabled);},m.Pass);
        menu.Item(sub,"重新框选…",delegate{SelectRegion(m);});
        menu.Rule(sub);
        menu.Item(sub,m.Style.Kind==0?"删除黑框":"删除毛玻璃",delegate{Delete(m);});
    }
    internal MenuSet BuildMenu(Mask selected=null) {
        MenuSet menu=new MenuSet();IntPtr root=menu.Root;
        if(selected!=null){MaskMenu(menu,root,selected);return menu;}
        menu.Item(root,"新建黑框…",delegate{SelectRegion(null);});
        menu.Item(root,"新建毛玻璃…",delegate{SelectRegion(null,true);});
        menu.Rule(root);
        if(Masks.Count==0)menu.Item(root,"拖动框选区域，右键取消",null,false,true);
        foreach(Mask current in Masks) {
            Mask m=current;
            string label=string.Format((m.GlassFailed?"纯黑回退":m.Style.Kind==0?"黑框":Appearance.Names[m.Style.Kind])+" {0}    {1} × {2}    ({3}, {4}){5}",m.Id,m.Area.Width,
                        m.Area.Height,m.Area.Left,m.Area.Top,m.Enabled?"":"    已隐藏");
            MaskMenu(menu,menu.Sub(label),m);
        }
        if(Masks.Count>0) {
            menu.Rule(root);
            menu.Item(root,"全部显示",delegate{SetAll(true);},false,!Masks.Exists(m=>!m.Enabled));
            menu.Item(root,"全部隐藏",delegate{SetAll(false);},false,!Masks.Exists(m=>m.Enabled));
        }
        menu.Rule(root);
        bool connected=OwnerWindow!=IntPtr.Zero;
        string status=connected?"NekoTrak  ·  已连接":"NekoTrak  ·  未连接";
        if(connected&&Masks.Exists(m=>m.Enabled)&&(orderHooks.Count==0||Masks.Exists(m=>m.Enabled&&m.Window!=null&&Win.GetWindow(m.Window.Handle,4)==IntPtr.Zero)||
            (clip!=null&&(clip.layers.Count!=targets.Count||clip.layers.Exists(c=>c.Error!=0)))))
            status="NekoTrak  ·  部分连接";
        IntPtr link=menu.Sub(status);
        menu.Item(link,"区域裁剪",ToggleClipping,layout.ClipEnabled);
        menu.Rule(link);
        menu.Item(link,"重新连接",delegate{
            Reconnect(true);
            if(OwnerWindow==IntPtr.Zero)Notice("未找到 NekoTrak 宠物窗口。请先显示猫猫，再选择「重新连接」。当前使用普通置顶。");
        });
        menu.Item(link,"仅用普通置顶",delegate{Reconnect(false);},false,!connected);
        bool enabled=false;
        try{enabled=Startup.Enabled;}catch{}
        menu.Item(root,"开机自动启动",delegate{
            try {
                Startup.Enabled=!enabled;
                if(Startup.Enabled==enabled)Notice("请检查 Windows 的启动应用设置。");
            }catch(Exception ex){Notice("启动设置未能更改。\n"+ex.Message);}
        },enabled);
        menu.Rule(root);
        menu.Item(root,"退出",delegate{quitting=true;Application.ExitThread();});
        return menu;
    }
    void OpenMenu(Mask selected=null) {
        if(busy||quitting)return;
        if(Current!=null)Current.Finish(Rectangle.Empty);
        busy=true;
        try {
            Action action;
            using(MenuSet menu=BuildMenu(selected)){
                Win.SetForegroundWindow(Handle);
                action=menu.Choose(Handle);
                Win.PostMessage(Handle,0,IntPtr.Zero,IntPtr.Zero);
            }
            if(action!=null)action();
        }finally {busy=false;}
        if(!quitting&&Current==null)CheckOrder();
    }
    internal static void Notice(string message){
        MessageBox.Show(message,Startup.Name,MessageBoxButtons.OK,MessageBoxIcon.Warning);
    }
    protected override void WndProc(ref Message msg) {
        if(msg.Msg==Win.TrayMsg){
            int e=(int)(msg.LParam.ToInt64()&65535);
            if(e==Win.RightUp||e==Win.LeftUp||e==0x400||e==0x401)
                Win.PostMessage(Handle,Win.RaiseMenu,IntPtr.Zero,IntPtr.Zero);
            return;
        }
        if(msg.Msg==Win.RaiseMenu){
            IntPtr hwnd=msg.WParam;
            if(hwnd==IntPtr.Zero)OpenMenu();
            else{
                Mask selected=Masks.Find(m=>m.Enabled&&!m.Pass&&m.Window!=null&&m.Window.Frosted&&m.Window.Handle==hwnd);
                if(selected!=null&&Current==null)OpenMenu(selected);
            }
            return;
        }
        if(msg.Msg==taskbarCreated&&taskbarCreated!=0&&icon!=null&&!quitting){RegisterIcon();return;}
        if(msg.Msg==Win.DisplayChanged&&!quitting){
            if(Current!=null)Current.Finish(Rectangle.Empty);
            displays.Stop();displays.Start();
        }
        if(msg.Msg==Win.Close||(msg.Msg==Win.EndSession&&msg.WParam!=IntPtr.Zero)){
            quitting=true;Application.ExitThread();return;
        }
        base.WndProc(ref msg);
    }
    public void Dispose(){
        quitting=true;StopHooks();
        watch.Dispose();sooner.Dispose();displays.Dispose();revive.Dispose();
        if(Current!=null)Current.Dispose();
        foreach(Mask m in Masks)m.Dispose();
        Win.Shell_NotifyIcon(2,ref data);
        icon.Dispose();DestroyHandle();
    }
}
internal static class Program {
    [STAThread] static void Main(string[] args) {
        bool first;
        using(var single=new Mutex(true,@"Local\OLED.Blackout.Manager.68DFD681",out first)){
            if(!first) {
                if(args.Length==0){
                    IntPtr other=Win.FindWindow(null,Manager.Host);
                    if(other!=IntPtr.Zero){
                        int pid;Win.GetWindowThreadProcessId(other,out pid);
                        Win.AllowSetForegroundWindow(pid);
                        Win.PostMessage(other,Win.RaiseMenu,IntPtr.Zero,IntPtr.Zero);
                    }
                }
                return;
            }
            try{
                Application.EnableVisualStyles();
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OLED Blackout Manager");
                using(var mgr=new Manager(dir,Manager.Host)){Application.Run();}
            }catch(Exception ex){Manager.Notice("程序已停止，所有黑框已关闭。\n"+ex.Message);}
            finally{single.ReleaseMutex();}
        }
    }
}
}
