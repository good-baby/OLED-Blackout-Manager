using System;
using System.Runtime.InteropServices;
using Windows.Graphics.Effects;
using Windows.UI.Composition;
namespace Blackout {
[ComVisible(true),Guid("2FC57384-A068-44D7-A331-30982FCF7177"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IEffectInterop {
    void GetEffectId(out Guid id);
    [PreserveSig]int GetNamedPropertyMapping(IntPtr name,out uint i,out uint m);
    void GetPropertyCount(out uint count);
    void GetProperty(uint index,out IntPtr property);
    void GetSource(uint index,out IntPtr source);
    void GetSourceCount(out uint count);
}
[ComVisible(true),ClassInterface(ClassInterfaceType.None)]
public sealed class BlurGraph : IGraphicsEffect, IGraphicsEffectSource, IEffectInterop {
    public string Name {get;set;}
    readonly bool color;
    readonly object[] options;
    readonly IGraphicsEffectSource input;
    internal BlurGraph(int type,float strength){
        color=type==2||type==3;
        if(color){
            Name="Color";input=new BlurGraph(1,strength);
            options=new object[]{type==2?0f:1.8f};
        }else{
            Name="Soft";input=new CompositionEffectSourceParameter("Background");
            options=new object[]{strength,1u,1u};
        }
    }
    public void GetEffectId(out Guid id){id=new Guid(color?"5CB2D9CF-327D-459F-A0CE-40C0B2086BF7":"1FEB6D69-2FE6-4AC9-8C58-1D7F93E7A6A5");}
    public int GetNamedPropertyMapping(IntPtr name,out uint i,out uint m){i=m=0;return unchecked((int)0x80070057);}
    public void GetPropertyCount(out uint count){count=(uint)options.Length;}
    static readonly Guid Values=new Guid("629BDBC8-D932-4FF4-96B9-8D96C5C1E858");
    [DllImport("combase.dll")] static extern int WindowsCreateString([MarshalAs(UnmanagedType.LPWStr)]string s,int length,out IntPtr result);
    [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr s);
    [DllImport("combase.dll")] static extern int RoGetActivationFactory(IntPtr name,ref Guid iid,out IntPtr result);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int MakeF(IntPtr p,float f,out IntPtr result);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int MakeU(IntPtr p,uint u,out IntPtr result);
    public void GetProperty(uint i,out IntPtr property){
        IntPtr name,p;
        string cls="Windows.Foundation.PropertyValue";Guid iid=Values;
        Marshal.ThrowExceptionForHR(WindowsCreateString(cls,cls.Length,out name));
        try{Marshal.ThrowExceptionForHR(RoGetActivationFactory(name,ref iid,out p));}finally{WindowsDeleteString(name);}
        try{
            IntPtr table=Marshal.ReadIntPtr(p);
            // IPropertyValueStatics returns IInspectable. D2D requires the IPropertyValue interface.
            IntPtr box;
            if(options[i] is float)
                Marshal.ThrowExceptionForHR(((MakeF)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(table,14*IntPtr.Size),typeof(MakeF)))(p,(float)options[i],out box));
            else
                Marshal.ThrowExceptionForHR(((MakeU)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(table,11*IntPtr.Size),typeof(MakeU)))(p,(uint)options[i],out box));
            Guid valueId=new Guid("4BD682DD-7554-40E9-9A9B-82654EDE7E62");
            try{Marshal.ThrowExceptionForHR(Marshal.QueryInterface(box,ref valueId,out property));}finally{Marshal.Release(box);}
        }finally{Marshal.Release(p);}
    }
    public void GetSource(uint i,out IntPtr source){source=Marshal.GetComInterfaceForObject(input,typeof(IGraphicsEffectSource));}
    public void GetSourceCount(out uint count){count=1;}
}
}
