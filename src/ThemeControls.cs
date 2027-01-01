using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PearlLite
{
    // 仅替换绘制，保留输入框、增减按钮和复选框的原生交互。
    internal static class NativeTheme
    {
        [DllImport("uxtheme.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern int SetWindowTheme(IntPtr handle,string theme,string classes);
        [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr handle,IntPtr area,IntPtr region,uint flags);
        internal static void Apply(Control c) {
            if(!c.IsHandleCreated)return;
            SetWindowTheme(c.Handle,SystemInformation.HighContrast?null:Ui.Light?"Explorer":"DarkMode_Explorer",null);
            RedrawWindow(c.Handle,IntPtr.Zero,IntPtr.Zero,0x0001|0x0080|0x0400);
        }
        internal static void RefreshTree(Control c) {
            if(c is ScrollableControl || c is TextBoxBase || c is DataGridView)Apply(c);
            c.Invalidate();
            foreach(Control child in c.Controls)RefreshTree(child);
        }
    }

    internal sealed class ThemeCheckBox : CheckBox
    {
        bool hover;
        public ThemeCheckBox() {
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            FlatStyle=FlatStyle.Flat;UseVisualStyleBackColor=false;
        }
        public override Size GetPreferredSize(Size proposedSize) {
            var size=TextRenderer.MeasureText(Text,Font,Size.Empty,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine);
            return new Size(size.Width+Ui.Px(26),Math.Max(size.Height,Ui.Px(15))+Ui.Px(6));
        }
        protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){hover=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
        protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
        protected override void OnCheckedChanged(EventArgs e){base.OnCheckedChanged(e);Invalidate();}
        protected override void OnPaint(PaintEventArgs e) {
            var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
            int side=Math.Max(12,Ui.Px(14)),x=Ui.Px(2),y=Math.Max(1,(Height-side)/2);
            var box=new Rectangle(x,y,side,side);
            Color ink=Enabled?Ui.Accent:MainWindow.Border;
            using(var fill=new SolidBrush(Checked||hover?Ui.Selection:MainWindow.Surface))g.FillRectangle(fill,box);
            using(var pen=new Pen(hover||Focused?ink:MainWindow.Border,Math.Max(1,Ui.Scale)))g.DrawRectangle(pen,box);
            using(var pen=new Pen(ink,Math.Max(1.4f,Ui.Scale*1.6f)) {StartCap=LineCap.Square,EndCap=LineCap.Square}) {
                if(CheckState==CheckState.Indeterminate)g.DrawLine(pen,x+side*.25f,y+side*.5f,x+side*.75f,y+side*.5f);
                else if(Checked)g.DrawLines(pen,new[]{new PointF(x+side*.22f,y+side*.5f),new PointF(x+side*.43f,y+side*.72f),new PointF(x+side*.8f,y+side*.27f)});
            }
            var text=new Rectangle(box.Right+Ui.Px(8),0,Math.Max(0,Width-box.Right-Ui.Px(8)),Height);
            var flags=TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding;
            if(!ShowKeyboardCues)flags|=TextFormatFlags.HidePrefix;
            TextRenderer.DrawText(g,Text,Font,text,Enabled?ForeColor:MainWindow.Border,flags);
            if(Focused&&ShowFocusCues)using(var pen=new Pen(MainWindow.Muted){DashStyle=DashStyle.Dot})g.DrawRectangle(pen,text.Left,1,Math.Max(0,text.Width-1),Math.Max(0,Height-3));
        }
    }

    // 非客户区边框也随主题更新，输入文字和选择行为仍由系统编辑控件负责。
    internal sealed class InputFrame : NativeWindow
    {
        readonly Control owner;
        [DllImport("user32.dll")] static extern IntPtr GetWindowDC(IntPtr handle);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr handle,IntPtr dc);
        public InputFrame(Control c) {
            owner=c;c.HandleCreated+=delegate {AssignHandle(c.Handle);};c.HandleDestroyed+=delegate {ReleaseHandle();};
            c.GotFocus+=delegate {Draw();};c.LostFocus+=delegate {Draw();};
            c.EnabledChanged+=delegate {Draw();};
            if(c.IsHandleCreated)AssignHandle(c.Handle);
        }
        void Draw() {
            if(Handle==IntPtr.Zero || owner.IsDisposed)return;
            var dc=GetWindowDC(Handle);if(dc==IntPtr.Zero)return;
            try {using(var g=Graphics.FromHdc(dc))using(var pen=new Pen(owner.ContainsFocus?Ui.Accent:MainWindow.Border))
                g.DrawRectangle(pen,0,0,Math.Max(0,owner.Width-1),Math.Max(0,owner.Height-1));}
            finally {ReleaseDC(Handle,dc);}
        }
        protected override void WndProc(ref Message m) {
            base.WndProc(ref m);
            if(m.Msg==0x85||m.Msg==0x0f||m.Msg==0x86||m.Msg==0x317||m.Msg==0x318)Draw();
        }
    }

    internal sealed class ThemeTextBox : TextBox
    {
        readonly InputFrame frame;
        public ThemeTextBox(){BorderStyle=BorderStyle.FixedSingle;frame=new InputFrame(this);}
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);NativeTheme.Apply(this);}
    }

    internal sealed class ThemeNumber : NumericUpDown
    {
        readonly InputFrame frame;
        public ThemeNumber() {
            BorderStyle=BorderStyle.FixedSingle;frame=new InputFrame(this);
            foreach(Control child in Controls)if(!(child is TextBoxBase))new NumberButtons(child,this);
        }
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);NativeTheme.Apply(this);}
        protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);using(var p=new Pen(ContainsFocus?Ui.Accent:MainWindow.Border))e.Graphics.DrawRectangle(p,0,0,Width-1,Height-1);}
        sealed class NumberButtons : NativeWindow
        {
            readonly Control buttons;readonly NumericUpDown owner;
            [StructLayout(LayoutKind.Sequential)] struct PaintData {
                public IntPtr Dc;public int Erase;public Rectangle Area;public int Restore,Update;
                [MarshalAs(UnmanagedType.ByValArray,SizeConst=32)] public byte[] Reserved;
            }
            [DllImport("user32.dll")] static extern IntPtr BeginPaint(IntPtr handle,out PaintData paint);
            [DllImport("user32.dll")] static extern bool EndPaint(IntPtr handle,ref PaintData paint);
            public NumberButtons(Control c,NumericUpDown parent) {
                buttons=c;owner=parent;
                c.HandleCreated+=delegate {AssignHandle(c.Handle);};c.HandleDestroyed+=delegate {ReleaseHandle();};
                c.MouseEnter+=delegate {c.Invalidate();};c.MouseLeave+=delegate {c.Invalidate();};
                c.MouseMove+=delegate {c.Invalidate();};c.MouseDown+=delegate {c.Invalidate();};c.MouseUp+=delegate {c.Invalidate();};
                if(c.IsHandleCreated)AssignHandle(c.Handle);
            }
            void Draw(Graphics g){
                var area=buttons.ClientRectangle;g.Clear(owner.BackColor);
                int mid=area.Height/2;var at=buttons.PointToClient(Control.MousePosition);
                bool inside=area.Contains(at);
                if(inside&&owner.Enabled)using(var fill=new SolidBrush(buttons.Capture?Ui.Selection:Ui.Hover))
                    g.FillRectangle(fill,0,at.Y<mid?0:mid,area.Width,at.Y<mid?mid:area.Height-mid);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                using(var line=new Pen(MainWindow.Border)) {g.DrawLine(line,0,0,0,area.Height);g.DrawLine(line,0,mid,area.Width,mid);}
                int size=Math.Max(2,Math.Min(Ui.Px(3),mid/3)),cx=area.Width/2;
                using(var p=new Pen(owner.Enabled?Ui.Accent:MainWindow.Border,Math.Max(1,Ui.Scale))){
                    int top=mid/2,bottom=mid+(area.Height-mid)/2;
                    g.DrawLines(p,new[]{new Point(cx-size,top+size/2),new Point(cx,top-size/2),new Point(cx+size,top+size/2)});
                    g.DrawLines(p,new[]{new Point(cx-size,bottom-size/2),new Point(cx,bottom+size/2),new Point(cx+size,bottom-size/2)});
                }
            }
            protected override void WndProc(ref Message m){
                if(m.Msg==0x0f){
                    PaintData data;var dc=BeginPaint(Handle,out data);
                    try {if(dc!=IntPtr.Zero)using(var g=Graphics.FromHdc(dc))Draw(g);}
                    finally {EndPaint(Handle,ref data);}m.Result=IntPtr.Zero;return;
                }
                if((m.Msg==0x317||m.Msg==0x318)&&m.WParam!=IntPtr.Zero){using(var g=Graphics.FromHdc(m.WParam))Draw(g);m.Result=IntPtr.Zero;return;}
                base.WndProc(ref m);
            }
        }
    }

    internal sealed class ThemeScrollPanel : Panel
    {
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);NativeTheme.Apply(this);}
    }
}
