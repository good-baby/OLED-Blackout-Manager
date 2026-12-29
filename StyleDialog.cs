using System;
using System.Windows.Forms;
using System.Drawing;
using System.Collections.Generic;

namespace Blackout {
internal sealed class StyleDialog:Form {
    readonly ComboBox kind=new ComboBox();
    readonly Label note=new Label();
    readonly Label status=new Label();
    readonly List<TrackBar> tracks=new List<TrackBar>();
    readonly List<NumericUpDown> numbers=new List<NumericUpDown>();
    readonly Timer preview=new Timer{Interval=75};
    readonly Func<Appearance,bool> apply;
    readonly float scale;
    readonly int half;
    bool loading=true;
    int S(int n){return (int)Math.Round(n*scale);}
    T Put<T>(T c,int x,int y,int w,int h) where T:Control{
        c.SetBounds(S(x),S(y),S(w),S(h));Controls.Add(c);return c;
    }
    Label Caption(string s,int x,int y,int w,int h){
        return Put(new Label{Text=s,TextAlign=ContentAlignment.MiddleLeft},x,y,w,h);
    }
    Button Command(string s,int x,int w){
        var b=Put(new Button{Text=s,FlatStyle=FlatStyle.Flat,BackColor=Color.White,Cursor=Cursors.Hand},x,366,w,36);
        b.FlatAppearance.BorderColor=Color.FromArgb(194,205,218);return b;
    }
    void Row(string name,string unit,int y,int min,int max){
        Caption(name,22,y,80,30);
        var slider=Put(new TrackBar{AutoSize=false,TickStyle=TickStyle.None,Minimum=min,Maximum=max,SmallChange=1,
            LargeChange=Math.Max(1,max/10),TabStop=true},102,y,214,32);
        var num=Put(new NumericUpDown{Minimum=min,Maximum=max,TextAlign=HorizontalAlignment.Center},325,y+2,69,29);
        Caption(unit,400,y,32,30).ForeColor=Color.DimGray;
        slider.ValueChanged+=delegate{num.Value=slider.Value;Changed();};
        num.ValueChanged+=delegate{slider.Value=(int)num.Value;};
        tracks.Add(slider);numbers.Add(num);
    }
    void Changed(){
        if(loading)return;
        bool glass=kind.SelectedIndex>0;
        foreach(var t in tracks)t.Enabled=glass;
        foreach(var n in numbers)n.Enabled=glass;
        note.Text=new[]{"完全不透明的直角黑框，适合 OLED 长时间遮挡。","均匀柔化背景，保留原本的色彩。","去掉背景颜色，保留柔和的明暗变化。","增强背景色彩，适合有颜色的壁纸。","中央模糊更强，向四周逐渐变清晰。"}[kind.SelectedIndex];
        preview.Stop();preview.Start();
    }
    internal Appearance Value{
        get {return new Appearance{Kind=kind.SelectedIndex,Radius=tracks[0].Value,Fade=tracks[1].Value,Blur=tracks[2].Value,Shade=tracks[3].Value};}
    }
    void SetValues(Appearance a){
        loading=true;kind.SelectedIndex=a.Kind;
        var vals=new[]{a.Radius,a.Fade,a.Blur,a.Shade};
        for(int i=0;i<4;i++){int val=Math.Min(vals[i],tracks[i].Maximum);tracks[i].Value=val;numbers[i].Value=val;}
        loading=false;Changed();
    }
    void Render(){
        preview.Stop();
        bool ok=apply(Value);
        status.Text=ok?(kind.SelectedIndex==0?"当前区域保持纯黑。":"实时预览中。毛玻璃会透出背景亮度。"):"毛玻璃不可用，已临时退回纯黑。";
        status.ForeColor=ok?Color.FromArgb(53,85,103):Color.Firebrick;
        Win.SetWindowPos(Handle,Win.Above,0,0,0,0,Win.NoMove|Win.NoSize|Win.NoActivate);
    }
    internal StyleDialog(Mask m,Func<Appearance,bool> update) {
        apply=update;
        AutoScaleMode=AutoScaleMode.None;
        Point cursor=Win.CursorPoint;
        Rectangle work=Screen.FromPoint(cursor).WorkingArea;
        StartPosition=FormStartPosition.Manual;
        Location=work.Location;
        using(Graphics g=CreateGraphics())scale=Math.Min(g.DpiX/96f,Math.Min((work.Height-55)/424f,(work.Width-15)/450f));
        Text="遮罩外观  ·  OLED Blackout Manager";
        Font=new Font("Microsoft YaHei UI",S(14),FontStyle.Regular,GraphicsUnit.Pixel);
        ForeColor=Color.FromArgb(29,43,58);BackColor=Color.FromArgb(247,249,252);
        FormBorderStyle=FormBorderStyle.FixedDialog;ShowInTaskbar=false;
        MinimizeBox=MaximizeBox=ShowIcon=false;TopMost=true;
        ClientSize=new Size(S(450),S(424));
        int x=work.Right-Width-S(20),y=work.Bottom-Height-S(20);
        if(m.Area.IntersectsWith(new Rectangle(x,y,Width,Height)))x=work.Left+S(20);
        Location=new Point(Math.Max(work.Left,x),Math.Max(work.Top,y));
        half=Math.Max(1,Math.Min(m.Area.Width,m.Area.Height)/2);
        Caption("遮罩 "+m.Id,22,12,180,37).Font=new Font(Font.FontFamily,S(20),FontStyle.Bold,GraphicsUnit.Pixel);
        var size=Caption(m.Area.Width+" × "+m.Area.Height+" px",210,16,215,30);
        size.TextAlign=ContentAlignment.MiddleRight;size.ForeColor=Color.SlateGray;
        Caption("显示效果",22,62,80,30);
        kind.DropDownStyle=ComboBoxStyle.DropDownList;kind.Items.AddRange(Appearance.Names);
        Put(kind,110,62,316,30);
        note.ForeColor=Color.FromArgb(79,99,116);note.TextAlign=ContentAlignment.MiddleLeft;
        Put(note,22,100,412,30);
        Row("圆角半径","px",146,0,half);
        Row("边缘羽化","px",189,0,half);
        Row("模糊强度","",232,1,64);
        Row("暗色浓度","%",275,0,95);
        status.TextAlign=ContentAlignment.MiddleLeft;Put(status,22,316,410,31);
        var reset=Command("重置",22,80);
        reset.Click+=delegate{SetValues(new Appearance{Kind=kind.SelectedIndex});};
        var cancel=Command("取消",242,84);cancel.DialogResult=DialogResult.Cancel;
        var save=Command("保存",338,88);save.BackColor=Color.FromArgb(15,90,132);
        save.ForeColor=Color.White;save.FlatAppearance.BorderSize=0;
        save.DialogResult=DialogResult.OK;
        preview.Tick+=delegate{Render();};
        kind.SelectedIndexChanged+=delegate{Changed();};
        SetValues(m.Style);
    }
    protected override void Dispose(bool disposing){
        if(disposing)preview.Dispose();base.Dispose(disposing);
    }
}
}
