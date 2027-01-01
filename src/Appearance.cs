using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PearlLite
{
    internal static class Ui
    {
        // 所有布局从同一份 96 DPI 基准重算，跨屏来回移动不会累积取整误差。
        internal static float Scale = 1;
        internal static readonly string Chinese=Installed("HarmonyOS Sans SC","Noto Sans SC","Microsoft YaHei UI");
        internal static readonly string Latin=Installed("Inter","Bahnschrift","Segoe UI");
        static string Installed(params string[] candidates) {
            foreach(string name in candidates)try {using(var font=new FontFamily(name))return font.Name;} catch(ArgumentException){}
            return candidates[candidates.Length-1];
        }
        internal static int Px(int value) { return (int)Math.Round(value * Scale, MidpointRounding.AwayFromZero); }
        internal static Padding Insets(Padding p) { return new Padding(Px(p.Left),Px(p.Top),Px(p.Right),Px(p.Bottom)); }
        internal static bool Light;
        internal static readonly string[] Colors={"red","ice","jade","amber","violet"};
        internal static readonly string[] ColorNames={"焰红","冰蓝","薄荷","琥珀","紫晶"};
        static readonly int[] Night={0xff1b29,0x55baff,0x36e6ba,0xffb638,0xb395ff};
        static readonly int[] Day={0xc41327,0x0064ae,0x007458,0x975400,0x6739bd};
        internal static int Tone;
        internal static Color Hex(int rgb){return Color.FromArgb(rgb>>16,(rgb>>8)&255,rgb&255);}
        internal static Color Swatch(int i){return Hex((Light?Day:Night)[i]);}
        internal static Color Accent {get{return Swatch(Tone);}}
        internal static Color Ink { get {return Accent;} }
        internal static Color StartupColor(Config c) {
            bool light=c.Theme=="light"||(c.Theme=="system"&&WindowsLight());
            return Hex((light?Day:Night)[Math.Max(0,Array.IndexOf(Colors,c.Accent))]);
        }
        internal static Color Alert {get{return Accent;}}
        internal static Color Selection {get{return Mix(Bar,Accent,Light?0.1:0.14);}}
        internal static Color Bar {get{return Hex(Light?0xffffff:0x020202);}}
        internal static Color Hover {get{return Mix(Bar,Accent,0.12);}}
        internal static Color OnAccent {get{return Accent;}}
        internal static Color Mix(Color a,Color b,double f) {
            return Color.FromArgb((int)(a.R+(b.R-a.R)*f),(int)(a.G+(b.G-a.G)*f),(int)(a.B+(b.B-a.B)*f));
        }
        internal static bool WindowsLight()
        {
            try { return Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1)) != 0; }
            catch { return false; }
        }
        internal static Color Resolve(Color dark)
        {
            // 也接受首次捕获布局时已经换算的暗色值。
            switch(dark.ToArgb()&0xffffff) {
                case 0x080e19: case 0x020202: return Bar;
                case 0x0b1321: case 0x101013: return Bar;
                case 0x0f192a: return Mix(Bar,Accent,Light?0.046:0.065);
                case 0x24364e: return Mix(Bar,Accent,Light?0.23:0.24);
                case 0x91a8c2: case 0xa4cee5: return Mix(Bar,Accent,Light?0.9:0.78);
                case 0x41e3da: case 0xff1b29: return Accent;
                case 0xe4effd: case 0xddedfb: return Ink;
                case 0x04212c: return OnAccent;
                case 0xf5a199: return Ink;
                case 0xe6be7e: return Alert;
                default: return dark;
            }
        }
    }

    // 同一显示比例下复用字体，切屏后统一释放上一组。
    internal sealed class DisplayFonts : IDisposable
    {
        readonly Dictionary<Tuple<string,float,FontStyle>,Font> items = new Dictionary<Tuple<string,float,FontStyle>,Font>();
        public Font Get(string face, float points, FontStyle style)
        {
            if(face=="Microsoft YaHei UI")face=Ui.Chinese;
            if(face=="Segoe UI")face=Ui.Latin;
            var key = Tuple.Create(face,points,style);
            Font font;
            if (!items.TryGetValue(key, out font))
                items.Add(key, font = new Font(face, points * Ui.Scale * 96f / 72, style, GraphicsUnit.Pixel));
            return font;
        }
        public void Dispose() { foreach (var f in items.Values) f.Dispose(); items.Clear(); }
    }

    internal sealed class LayoutItem
    {
        public readonly Control Target;
        readonly Color background, foreground;
        readonly Padding padding, margin;
        readonly Rectangle bounds;
        readonly string face;
        readonly float points;
        readonly FontStyle style;
        readonly int rowHeight, headerHeight;
        readonly List<Action> sizeTracks = new List<Action>();

        public LayoutItem(Control c)
        {
            Target=c; background=Token(c.BackColor); foreground=Token(c.ForeColor);
            padding=c.Padding; margin=c.Margin; bounds=c.Bounds;
            face=c.Font.Name; points=c.Font.Size; style=c.Font.Style;
            var grid=c as DataGridView;
            if(grid!=null) { rowHeight=grid.RowTemplate.Height; headerHeight=grid.ColumnHeadersHeight; }
            var table=c as TableLayoutPanel;
            if(table==null) return;
            foreach(RowStyle row in table.RowStyles) if(row.SizeType==SizeType.Absolute) {
                RowStyle track=row; int height=(int)row.Height; sizeTracks.Add(delegate { track.Height=Ui.Px(height); });
            }
            foreach(ColumnStyle column in table.ColumnStyles) if(column.SizeType==SizeType.Absolute) {
                ColumnStyle track=column; int width=(int)column.Width; sizeTracks.Add(delegate { track.Width=Ui.Px(width); });
            }
        }
        static Color Token(Color c) {
            if(c==MainWindow.Muted)return Color.FromArgb(145,168,194);
            if(c==MainWindow.Surface)return Color.FromArgb(15,25,42);
            if(c==MainWindow.Border)return Color.FromArgb(36,54,78);
            if(c==Ui.Accent)return Color.FromArgb(65,227,218);
            return c;
        }
        public void Recolor()
        {
            var c=Target;
            c.BackColor=Ui.Resolve(background); c.ForeColor=Ui.Resolve(foreground);
            var grid=c as DataGridView;
            if(grid==null)return;
            grid.BackgroundColor=MainWindow.Surface; grid.GridColor=MainWindow.Border;
            var header=grid.ColumnHeadersDefaultCellStyle;
            header.BackColor=header.SelectionBackColor=Ui.Mix(MainWindow.Surface,Ui.Ink,0.055);
            header.ForeColor=header.SelectionForeColor=MainWindow.Muted;
            grid.AlternatingRowsDefaultCellStyle.BackColor=Ui.Mix(MainWindow.Surface,Ui.Ink,0.025);
            var data=grid.DefaultCellStyle;
            data.BackColor=MainWindow.Surface; data.ForeColor=Ui.Ink;
            data.SelectionBackColor=Ui.Selection; data.SelectionForeColor=MainWindow.Mint;
        }
        public void Resize(DisplayFonts fonts)
        {
            var c=Target;
            c.Font=fonts.Get(face,points,style);
            c.Padding=Ui.Insets(padding); c.Margin=Ui.Insets(margin);
            foreach(var update in sizeTracks) update();
            if(c.Dock==DockStyle.Left || c.Dock==DockStyle.Right) c.Width=Ui.Px(bounds.Width);
            else if(c.Dock==DockStyle.Top || c.Dock==DockStyle.Bottom) { if(!c.AutoSize)c.Height=Ui.Px(bounds.Height); }
            else if(c.Dock==DockStyle.None && !(c is Form) && !(c.Parent is TableLayoutPanel)) {
                if(!c.AutoSize)c.Size=new Size(Ui.Px(bounds.Width),Ui.Px(bounds.Height));
                if(!(c.Parent is FlowLayoutPanel)) c.Location=new Point(Ui.Px(bounds.X),Ui.Px(bounds.Y));
            }
            var grid=c as DataGridView;
            if(grid==null)return;
            grid.ColumnHeadersDefaultCellStyle.Font=grid.DefaultCellStyle.Font=c.Font;
            grid.ColumnHeadersHeight=Ui.Px(headerHeight); grid.ColumnHeadersDefaultCellStyle.Padding=Ui.Insets(new Padding(8,0,0,0));
            grid.DefaultCellStyle.Padding=Ui.Insets(new Padding(6,2,2,2));
            grid.RowTemplate.Height=Ui.Px(rowHeight);
            foreach(DataGridViewRow row in grid.Rows)row.Height=grid.RowTemplate.Height;
            foreach(DataGridViewColumn col in grid.Columns)col.MinimumWidth=Ui.Px(65);
        }
    }

    internal sealed partial class MainWindow
    {
        [StructLayout(LayoutKind.Sequential)] struct DpiRect { public int Left,Top,Right,Bottom; }
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr handle);
        readonly List<LayoutItem> layoutItems = new List<LayoutItem>();
        readonly List<Button> themeButtons = new List<Button>();
        DisplayFonts fonts;
        internal DisplayFonts Typefaces { get { return fonts; } }
        string themeMode;
        bool scaling, queuedTheme, ready;
        int currentDpi;
        Rectangle workArea;
        Size normalUnits = new Size(1240,820);
        Size fittedSize;
        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            if(!ready || scaling || WindowState==FormWindowState.Minimized)return;
            ApplyDisplay(WindowDpi(),Screen.FromHandle(Handle).WorkingArea,Bounds);
            QueueThemeUpdate();
        }

        Icon windowMark;
        void AddAppearanceButtons(Panel bar)
        {
            var choices = new FlowLayoutPanel { Dock=DockStyle.Fill, WrapContents=false, Margin=Padding.Empty,Padding=new Padding(0,6,0,0) };
            string[] names={"跟随系统","深色","浅色"};
            string[] modes={"system","dark","light"};
            for(int i=0;i<modes.Length;i++) {
                string mode=modes[i];
                var b=new SoftButton { Text=names[i], Name="Theme_"+mode, Tag=mode, AccessibleName="主题："+names[i],
                    Size=new Size(i==0?92:54,33), Margin=new Padding(0,0,i==2?32:6,0), CausesValidation=false, UseVisualStyleBackColor=false };
                b.Click+=delegate { if(mode!=themeMode) Execute(delegate { app.SaveTheme(mode,Ui.Colors[Ui.Tone]); ApplyTheme(mode); }); };
                themeButtons.Add(b); choices.Controls.Add(b);
            }
            for(int j=0;j<Ui.Colors.Length;j++) {
                int index=j;
                var chip=new SoftButton {Name="Accent_"+Ui.Colors[j], Text=Ui.ColorNames[j],Tag=Ui.Colors[j],Size=new Size(73,33),Margin=new Padding(0,0,6,0), CausesValidation=false};
                chip.Click+=delegate {if(Ui.Tone!=index) Execute(delegate { app.SaveTheme(themeMode,Ui.Colors[index]); ApplyTheme(themeMode); });};
                themeButtons.Add(chip);choices.Controls.Add(chip);
            }
            bar.Controls.Add(choices);
        }
        void CaptureLayout(Control c)
        {
            layoutItems.Add(new LayoutItem(c));
            if(c is Panel || c is Form)foreach(Control child in c.Controls)CaptureLayout(child);
        }
        void ApplyTheme(string mode)
        {
            bool light=mode=="light" || (mode=="system" && Ui.WindowsLight());
            int tone=Math.Max(0,Array.IndexOf(Ui.Colors,app.ViewConfiguration().Accent));
            if(themeMode==mode && Ui.Light==light && Ui.Tone==tone)return;
            Ui.Tone=tone;
            themeMode=mode; Ui.Light=light;
            foreach(var item in layoutItems)item.Recolor();
            ApplyLogTheme();
            foreach(var b in themeButtons) {
                bool selected=(string)b.Tag==mode || (string)b.Tag==Ui.Colors[Ui.Tone];
                b.BackColor=selected ? Ui.Selection : Ui.Bar;
                b.ForeColor=selected ? Ui.Resolve(Color.FromArgb(4,33,44)) : Muted;
                b.AccessibleDescription=selected ? "当前主题" : "切换主题";
            }
            gpuGrid.Columns[1].DefaultCellStyle.ForeColor=Mint;
            gpuGrid.Columns[3].DefaultCellStyle.ForeColor=Palette.Blue;
            gpuGrid.Columns[4].DefaultCellStyle.ForeColor=Palette.Gold;
            var previous=windowMark; Icon=windowMark=PearlMark.Create(Ui.Accent,64);app.SetTrayMark(Ui.Accent);
            if(previous!=null)previous.Dispose();
            UpdateViewButtons();
            lastEvent=null;
            foreach(DataGridViewRow row in eventGrid.Rows)row.Cells[2].Style.ForeColor=(string)row.Cells[2].Value=="离线" ? Ui.Alert : Mint;
            try { int dark=light?0:1; DwmSetWindowAttribute(Handle,20,ref dark,sizeof(int)); } catch(EntryPointNotFoundException) { }
            RefreshState(); Invalidate(true);
        }
        void QueueThemeUpdate()
        {
            if(!ready || queuedTheme || themeMode!="system" || Disposing || IsDisposed)return;
            queuedTheme=true;
            BeginInvoke((Action)delegate { queuedTheme=false; if(!IsDisposed && themeMode=="system")ApplyTheme("system"); });
        }
        int WindowDpi()
        {
            try { var dpi=GetDpiForWindow(Handle); if(dpi>0)return (int)dpi; } catch(EntryPointNotFoundException) { }
            using(var g=CreateGraphics())return (int)Math.Round(g.DpiX);
        }
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            var screen=Screen.FromHandle(Handle);
            ApplyDisplay(WindowDpi(),screen.WorkingArea,Rectangle.Empty);
            ApplyTheme(app.ViewConfiguration().Theme);
            ready=true;
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing) { ready=false; refresh.Dispose(); if(windowMark!=null)windowMark.Dispose(); }
            base.Dispose(disposing);
            if(disposing && fonts!=null) { fonts.Dispose(); fonts=null; }
        }
        void ApplyDisplay(int dpi,Rectangle area,Rectangle suggested)
        {
            if(scaling || area.Width<1 || area.Height<1 || dpi<=0)return;
            float factor=Math.Min(dpi/96f,Math.Min(area.Width/1070f,area.Height/690f));
            if(fonts!=null && currentDpi==dpi && area==workArea && factor==Ui.Scale)return;
            scaling=true;
            var previous=fonts;
            float oldScale=Ui.Scale;
            if(previous!=null && WindowState==FormWindowState.Normal && Size!=fittedSize)
                normalUnits=new Size((int)Math.Round(Width/oldScale),(int)Math.Round(Height/oldScale));
            try {
                currentDpi=dpi; workArea=area;
                foreach(var item in layoutItems)item.Target.SuspendLayout();
                MinimumSize=Size.Empty;
                Ui.Scale=factor;
                fonts=new DisplayFonts();
                foreach(var item in layoutItems)item.Resize(fonts);
                maximize.Parent.Width=3*Ui.Px(46);
                frame.RowStyles[0].Height=tabs.SelectedIndex==0?0:Ui.Px(60);
                if(tabs.SelectedIndex==0)message.Width=Ui.Px(192);
                UpdateViewButtons();transition.End();
                var min=new Size(Ui.Px(1070),Ui.Px(690));
                MinimumSize=min;
                if(WindowState==FormWindowState.Normal) {
                    bool first=previous==null;
                    int w=Math.Max(min.Width,Math.Min(area.Width,Ui.Px(normalUnits.Width)));
                    int h=Math.Max(min.Height,Math.Min(area.Height,Ui.Px(normalUnits.Height)));
                    int x=first ? area.Left+(area.Width-w)/2 : suggested.Left;
                    int y=first ? area.Top+(area.Height-h)/2 : suggested.Top;
                    Bounds=new Rectangle(Math.Max(area.Left,Math.Min(x,area.Right-w)),Math.Max(area.Top,Math.Min(y,area.Bottom-h)),w,h);
                    fittedSize=Size;
                }
            } finally {
                for(int i=layoutItems.Count-1;i>=0;i--)layoutItems[i].Target.ResumeLayout(true);
                scaling=false;
                if(previous!=null)previous.Dispose();
            }
            Invalidate(true);
        }
        bool HandleDisplayMessage(ref Message m)
        {
            if(!ready || scaling)return false;
            // Windows 会给出目标屏幕及建议位置，避免让框架再次放大子控件。
            if(m.Msg==0x02e0 && m.LParam!=IntPtr.Zero) {
                var r=(DpiRect)Marshal.PtrToStructure(m.LParam,typeof(DpiRect));
                var bounds=Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom);
                ApplyDisplay((int)(m.WParam.ToInt64()&0xffff),Screen.FromRectangle(bounds).WorkingArea,bounds);
                m.Result=IntPtr.Zero; return true;
            }
            if(m.Msg==0x001a)MenuAnimations=SystemInformation.IsMenuAnimationEnabled;
            if(m.Msg==0x001a || m.Msg==0x031a)QueueThemeUpdate();
            if(m.Msg==0x007e || m.Msg==0x0232 || (m.Msg==0x001a && m.WParam.ToInt64()==47)) {
                BeginInvoke((Action)delegate {
                    if(ready && WindowState!=FormWindowState.Minimized)ApplyDisplay(WindowDpi(),Screen.FromHandle(Handle).WorkingArea,Bounds);
                });
            }
            return false;
        }
    }
}
