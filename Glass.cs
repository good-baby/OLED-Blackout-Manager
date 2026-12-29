using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using Windows.Graphics.Effects;
namespace Blackout {
[ComImport,Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IDesktop {
    void CreateDesktopWindowTarget(IntPtr hwnd,[MarshalAs(UnmanagedType.Bool)]bool top,out IntPtr target);
}
internal class Glass:IDisposable {
    [DllImport("CoreMessaging.dll")]static extern int CreateDispatcherQueueController(QueueOptions options,out IntPtr controller);
    [StructLayout(LayoutKind.Sequential)]struct QueueOptions{public int size,thread,apartment;}
    static IntPtr dispatcher;
    static Compositor comp;
    DesktopWindowTarget target;
    SpriteVisual root;
    internal Glass(IntPtr hwnd){
        if(comp==null){
            var opts=new QueueOptions{size=12,thread=2,apartment=2};
            if(dispatcher==IntPtr.Zero)Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(opts,out dispatcher));
            comp=new Compositor();
        }
        int enabled=1;
        Marshal.ThrowExceptionForHR(Win.DwmSetWindowAttribute(hwnd,17,ref enabled,4));
        IntPtr ptr;
        ((IDesktop)(object)comp).CreateDesktopWindowTarget(hwnd,true,out ptr);
        try{target=(DesktopWindowTarget)Marshal.GetObjectForIUnknown(ptr);}finally{Marshal.Release(ptr);}
    }
    internal void PreviewSize(int width,int height){
        var size=root.Size;
        root.Scale=new Vector3(width/size.X,height/size.Y,1);
    }
    internal void Draw(int width,int height,int type,int corner,int feather,int tint,int strength=24){
        int half=Math.Min(width,height)/2;
        corner=Math.Min(corner,half);
        feather=Math.Min(feather,half);
        var v=comp.CreateSpriteVisual();
        v.Size=new Vector2(width,height);
        var mask=Mask(width,height,corner,feather);
        if(type==4) {
            v.Brush=Blurred(mask,1,1);
            var center=comp.CreateSpriteVisual();center.Size=v.Size;
            center.Brush=Blurred(Mask(width,height,corner,half),1,strength);
            v.Children.InsertAtTop(center);
        }else v.Brush=Blurred(mask,type,strength);
        if(tint>0){
            var wash=comp.CreateSpriteVisual();wash.Size=v.Size;
            var shade=comp.CreateMaskBrush();
            shade.Source=comp.CreateColorBrush(Windows.UI.Color.FromArgb((byte)(tint*255/100),6,10,16));
            shade.Mask=mask;wash.Brush=shade;v.Children.InsertAtTop(wash);
        }
        target.Root=v;
        if(root!=null)root.Dispose();root=v;
    }
    static CompositionBrush Blurred(CompositionBrush mask,int type,int strength){
        var c=comp;
        var blurred=c.CreateMaskBrush();
        using(var factory=c.CreateEffectFactory(new BlurGraph(type,strength))){
            var brush=factory.CreateBrush();brush.SetSourceParameter("Background",c.CreateHostBackdropBrush());
            blurred.Source=brush;blurred.Mask=mask;
        }
        return blurred;
    }
    static CompositionBrush Mask(int width,int height,int corner,int feather){
        var c=comp;
        var geometry=c.CreateShapeVisual();geometry.Size=new Vector2(width,height);
        int steps=Math.Min(feather,48);
        double previous=0;
        for(int i=0;i<=steps;i++){
            float d=steps==0?0:feather*(i+0.5f)/(steps+1);
            float w=width-2*d,h=height-2*d;
            if(w<=0||h<=0)break;
            float radius=Math.Max(0,Math.Min(corner-d,Math.Min(w,h)*0.5f));
            var rect=c.CreateRoundedRectangleGeometry();
            rect.Size=new Vector2(w,h);rect.CornerRadius=new Vector2(radius,radius);
            rect.Offset=new Vector2(d,d);
            var shape=c.CreateSpriteShape(rect);
            double t=(double)(i+1)/(steps+1),alpha=t*t*(3-2*t);
            byte opacity=(byte)Math.Round(255*(alpha-previous)/(1-previous));
            shape.FillBrush=c.CreateColorBrush(Windows.UI.Color.FromArgb(opacity,255,255,255));
            geometry.Shapes.Add(shape);previous=alpha;
        }
        var surface=c.CreateVisualSurface();surface.SourceVisual=geometry;surface.SourceSize=geometry.Size;
        return c.CreateSurfaceBrush(surface);
    }
    public void Dispose(){
        if(target!=null){target.Root=null;target.Dispose();target=null;}
        if(root!=null){root.Dispose();root=null;}
    }
}
}
