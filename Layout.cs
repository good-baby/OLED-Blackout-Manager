using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Win32;

namespace Blackout {
internal sealed class Appearance {
    internal static readonly string[] Names={"纯黑矩形","高斯模糊","黑白磨砂","鲜彩玻璃","渐进模糊"};
    internal int Kind,Radius=22,Fade=12,Blur=20,Shade=35;
    internal Appearance Copy(){return (Appearance)MemberwiseClone();}
}
internal sealed class Mask : IDisposable {
    internal int Id;
    internal Rectangle Area;
    internal bool Enabled, Pass;
    internal Surface Window;
    internal Action<Rectangle,bool> Dragged;
    internal Action<IntPtr> RequestMenu;
    internal Appearance Style=new Appearance();
    internal bool GlassFailed;
    internal Mask(int id,Rectangle rect,bool pass,bool enabled) {
        Id=id;Area=rect;Pass=pass;Enabled=enabled;
    }
    internal void Apply(IntPtr owner) {
        bool glass=Style.Kind!=0;
        if(Window!=null&&(Window.Handle==IntPtr.Zero||Window.Frosted!=glass||Win.GetWindow(Window.Handle,4)!=owner))Dispose();
        if(!Enabled) { if(Window!=null)Window.Hide(); return; }
        if(Window==null){
            try{Window=new Surface(Pass,false,owner,glass);}
            catch(InvalidOperationException){Window=new Surface(Pass,false,IntPtr.Zero,glass);}
            catch(System.ComponentModel.Win32Exception){Window=new Surface(Pass,false,IntPtr.Zero,glass);}
        }
        Window.Dragged=Dragged;
        Window.RequestMenu=RequestMenu;
        Window.SetThrough(Pass);
        Rectangle area=Area;
        // Preserve saved coordinates if a monitor was temporarily disconnected.
        if(!Array.Exists(Screen.AllScreens,s=>s.Bounds.IntersectsWith(area))) {
            Rectangle screen=Screen.FromRectangle(area).WorkingArea;
            area.Width=Math.Min(area.Width,screen.Width);
            area.Height=Math.Min(area.Height,screen.Height);
            area.X=screen.Left+(screen.Width-area.Width)/2;
            area.Y=screen.Top+(screen.Height-area.Height)/2;
        }
        GlassFailed=false;
        try{Window.Render(area,Style);}
        catch(Exception){
            if(!glass)throw;
            Dispose();GlassFailed=true;
            Window=new Surface(Pass);Window.Put(area);
        }
    }
    public void Dispose(){if(Window!=null){Window.Dispose();Window=null;}}
}
internal sealed class Layout {
    readonly string file;
    internal bool ClipEnabled=true;
    internal Layout(string directory) { file=Path.Combine(directory,"masks.txt"); }
    internal List<Mask> Load() {
        var list=new List<Mask>();
        if(!File.Exists(file))return list;
        foreach(string row in File.ReadAllLines(file)) {
            if(row=="# clip=off"){ClipEnabled=false;continue;}
            if(row=="# clip=on"){ClipEnabled=true;continue;}
            string[] cols=row.Split(',');
            int[] n=new int[7];bool valid=cols.Length==7||cols.Length==12;
            for(int i=0;valid&&i<n.Length;i++)
                valid=int.TryParse(cols[i],NumberStyles.Integer,CultureInfo.InvariantCulture,out n[i]);
            if(!valid||n[0]<1||n[0]>999999||list.Exists(m=>m.Id==n[0])||
                n[1]<-100000||n[1]>100000||n[2]<-100000||n[2]>100000||
                n[3]<2||n[3]>65535||n[4]<2||n[4]>65535)continue;
            var mask=new Mask(n[0],new Rectangle(n[1],n[2],n[3],n[4]),n[5]!=0,n[6]!=0);
            if(cols.Length==12){
                int k,r,f,b,s;
                if(int.TryParse(cols[7],out k)&&k>=0&&k<Appearance.Names.Length&&
                   int.TryParse(cols[8],out r)&&r>=0&&r<=32767&&int.TryParse(cols[9],out f)&&f>=0&&f<=32767&&
                   int.TryParse(cols[10],out b)&&b>=1&&b<=64&&int.TryParse(cols[11],out s)&&s>=0&&s<=95)
                    mask.Style=new Appearance{Kind=k,Radius=r,Fade=f,Blur=b,Shade=s};
            }
            list.Add(mask);
        }
        return list;
    }
    internal void Store(IEnumerable<Mask> masks) {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string tmp=file+".new";
        using(var w=new StreamWriter(tmp,false)){
            w.WriteLine("# OLED Blackout Manager 2 | id,x,y,width,height,click-through,visible,type,radius,feather,blur,shade");
            w.WriteLine(ClipEnabled?"# clip=on":"# clip=off");
            foreach(Mask m in masks)w.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "{0},{1},{2},{3},{4},{5},{6},{7},{8},{9},{10},{11}",m.Id,m.Area.X,m.Area.Y,m.Area.Width,m.Area.Height,
                m.Pass?1:0,m.Enabled?1:0,m.Style.Kind,m.Style.Radius,m.Style.Fade,m.Style.Blur,m.Style.Shade));
        }
        if(File.Exists(file)) File.Replace(tmp,file,null);
        else File.Move(tmp,file);
    }
}
internal static class Startup {
    internal const string Name="OLED Blackout Manager";
    const string Key=@"Software\Microsoft\Windows\CurrentVersion\Run";
    internal static string Command {get{return "\""+Application.ExecutablePath+"\" /startup";}}
    internal static bool Enabled {
        get {
            using(RegistryKey k=Registry.CurrentUser.OpenSubKey(Key))
                return k!=null&&string.Equals(k.GetValue(Name) as string,Command,StringComparison.OrdinalIgnoreCase);
        }
        set {
            using(RegistryKey k=Registry.CurrentUser.CreateSubKey(Key)) {
                if(value)k.SetValue(Name,Command,RegistryValueKind.String);
                else k.DeleteValue(Name,false);
            }
        }
    }
}
}
