using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace PearlLite
{
    // 输入与日历均随主题绘制，仅展开时创建弹层，不增加后台计时器。
    internal sealed class ThemeDatePicker : UserControl
    {
        readonly TextBox edit = new TextBox();
        readonly Button expand = new CalendarButton();
        static readonly DateTime Earliest = new DateTime(1900, 1, 1);
        DateTime selected = DateTime.Today, maximum = DateTime.Today;
        ToolStripDropDown popup;
        public event EventHandler ValueChanged;
        public ThemeDatePicker() {
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            AutoScaleMode=AutoScaleMode.None;
            Size=new Size(120,27); Margin=new Padding(3);
            edit.BorderStyle=BorderStyle.None; edit.MaxLength=10; edit.AccessibleName="实收日期";
            edit.AccessibleDescription="输入年-月-日；上下键增减一天，翻页键切换月份，Alt 加下键展开日历。";
            expand.TabStop=false; expand.AccessibleName="选择实收日期";
            Controls.Add(edit); Controls.Add(expand);
            expand.Click+=delegate {if(popup!=null&&popup.Visible)popup.Close();else OpenCalendar();};
            edit.Validating+=delegate {Commit();}; edit.KeyDown+=EditKey;
            edit.GotFocus+=delegate {Invalidate();}; edit.LostFocus+=delegate {Invalidate();};
            SyncText(); PaintColors(); Arrange();
        }
        public DateTime Value {
            get{return selected;}
            set {DateTime next=Clamp(value); bool changed=next!=selected; selected=next; SyncText(); if(changed&&ValueChanged!=null)ValueChanged(this,EventArgs.Empty);}
        }
        public DateTime MaxDate {
            get{return maximum;}
            set {DismissCalendar();maximum=value.Date<Earliest?Earliest:value.Date; Value=selected;}
        }
        DateTime Clamp(DateTime value){return value.Date<Earliest?Earliest:value.Date>maximum?maximum:value.Date;}
        void SyncText(){edit.Text=selected.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);}
        void Commit(){DateTime parsed; if(DateTime.TryParseExact(edit.Text.Trim(),"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out parsed))Value=parsed;else SyncText();}
        void Shift(int amount,bool month){Commit();try{Value=month?selected.AddMonths(amount):selected.AddDays(amount);}catch(ArgumentOutOfRangeException){}edit.SelectAll();}
        void EditKey(object sender,KeyEventArgs e){
            if(e.Alt&&e.KeyCode==Keys.Down){OpenCalendar();e.SuppressKeyPress=true;}
            else if(e.KeyCode==Keys.Enter){Commit();edit.SelectAll();e.SuppressKeyPress=true;}
            else if(e.KeyCode==Keys.Escape){SyncText();edit.SelectAll();e.SuppressKeyPress=true;}
            else if(e.KeyCode==Keys.Up||e.KeyCode==Keys.Down){Shift(e.KeyCode==Keys.Up?1:-1,false);e.SuppressKeyPress=true;}
            else if(e.KeyCode==Keys.PageUp||e.KeyCode==Keys.PageDown){Shift(e.KeyCode==Keys.PageUp?-1:1,true);e.SuppressKeyPress=true;}
        }
        void Arrange(){
            if(edit==null)return;
            int edge=Math.Max(3,Ui.Px(5)),arrow=Ui.Px(24);
            Height=Math.Max(Ui.Px(26),Font.Height+Ui.Px(10));
            expand.Bounds=new Rectangle(Math.Max(0,Width-arrow-1),1,arrow,Math.Max(1,Height-2));
            edit.Bounds=new Rectangle(edge,Math.Max(1,(Height-edit.PreferredHeight)/2),Math.Max(1,Width-arrow-edge-3),edit.PreferredHeight);
        }
        void PaintColors(){if(edit==null)return;edit.BackColor=BackColor;edit.ForeColor=ForeColor;expand.BackColor=BackColor;expand.ForeColor=ForeColor;Invalidate(true);}
        protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);Arrange();}
        // 弹层不在主窗布局树内，换主题或缩放时释放它，避免持有上一组已释放的字体。
        protected override void OnFontChanged(EventArgs e){DismissCalendar();base.OnFontChanged(e);Arrange();}
        protected override void OnBackColorChanged(EventArgs e){DismissCalendar();base.OnBackColorChanged(e);PaintColors();}
        protected override void OnForeColorChanged(EventArgs e){DismissCalendar();base.OnForeColorChanged(e);PaintColors();}
        protected override void OnVisibleChanged(EventArgs e){if(!Visible)DismissCalendar();base.OnVisibleChanged(e);}
        protected override void OnEnabledChanged(EventArgs e){if(!Enabled)DismissCalendar();base.OnEnabledChanged(e);}
        protected override void OnEnter(EventArgs e){base.OnEnter(e);if(!edit.Focused)edit.Focus();}
        protected override void OnPaint(PaintEventArgs e){e.Graphics.Clear(BackColor);using(var p=new Pen(ContainsFocus?Ui.Accent:MainWindow.Border))e.Graphics.DrawRectangle(p,0,0,Math.Max(0,Width-1),Math.Max(0,Height-1));}
        void OpenCalendar(){
            if(!Enabled)return; Commit();
            if(popup==null){popup=new ToolStripDropDown{Padding=Padding.Empty,Margin=Padding.Empty,AutoClose=true,DropShadowEnabled=false,Renderer=new CalendarRenderer()};popup.Closed+=delegate {Invalidate();};}
            // 上次弹层的控件立即释放，避免反复展开积累句柄。
            while(popup.Items.Count>0){var old=popup.Items[0];popup.Items.RemoveAt(0);old.Dispose();}
            var calendar=new CalendarSurface(this,selected){Font=Font};
            popup.Items.Add(new ToolStripControlHost(calendar){Padding=Padding.Empty,Margin=Padding.Empty,AutoSize=false,Size=calendar.Size});
            popup.BackColor=Ui.Bar;popup.Show(this,new Point(0,Height+Ui.Px(3)));calendar.Focus();
        }
        void Pick(DateTime date){Value=date;if(popup!=null)popup.Close();edit.Focus();edit.SelectAll();}
        void DismissCalendar(){if(popup==null)return;var old=popup;popup=null;old.Dispose();}
        protected override void Dispose(bool disposing){if(disposing)DismissCalendar();base.Dispose(disposing);}
        sealed class CalendarButton:Button {
            public CalendarButton(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);}
            protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;using(var p=new Pen(Enabled?Ui.Accent:MainWindow.Border,Math.Max(1,Ui.Scale))){float x=Width*.5f,y=Height*.5f,d=Ui.Px(3);g.DrawLines(p,new[]{new PointF(x-d,y-d*.5f),new PointF(x,y+d*.5f),new PointF(x+d,y-d*.5f)});}}
        }
        sealed class CalendarRenderer:ToolStripProfessionalRenderer {
            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){}
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){e.Graphics.Clear(Ui.Bar);}
        }
        sealed class CalendarSurface:Control
        {
            readonly ThemeDatePicker owner;
            DateTime month,cursor;int hover=-1;
            int Header{get{return Ui.Px(36);}}int Week{get{return Ui.Px(24);}}int Cell{get{return Ui.Px(30);}}int Pad{get{return Ui.Px(7);}}
            public CalendarSurface(ThemeDatePicker picker,DateTime value){
                owner=picker;cursor=value;month=new DateTime(value.Year,value.Month,1);
                SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.Selectable,true);
                Size=new Size(Ui.Px(252),Header+Week+Cell*6+Pad);TabStop=true;AccessibleName="日期日历";
            }
            DateTime First{get{return month.AddDays(-(int)month.DayOfWeek);}}
            Rectangle DayRect(int i){int a=Pad+(Width-Pad*2)*(i%7)/7,b=Pad+(Width-Pad*2)*(i%7+1)/7;return new Rectangle(a,Header+Week+(i/7)*Cell,b-a,Cell);}
            int Hit(Point p){if(p.Y<Header)return p.X<Header?42:p.X>Width-Header?43:-1;for(int i=0;i<42;i++)if(DayRect(i).Contains(p))return i;return -1;}
            bool DayAt(int index,out DateTime date){
                DateTime first=First;
                if(index<0||index>41||index>(DateTime.MaxValue.Date-first).Days){date=DateTime.MinValue;return false;}
                date=first.AddDays(index);return true;
            }
            void MoveMonth(int offset){try{var next=month.AddMonths(offset);var limit=owner.maximum;if(next>=new DateTime(Earliest.Year,Earliest.Month,1)&&next<=new DateTime(limit.Year,limit.Month,1)){month=next;cursor=owner.Clamp(new DateTime(next.Year,next.Month,Math.Min(cursor.Day,DateTime.DaysInMonth(next.Year,next.Month))));hover=-1;Invalidate();}}catch(ArgumentOutOfRangeException){}}
            void MoveCursor(int days,bool byMonth){try{cursor=owner.Clamp(byMonth?cursor.AddMonths(days):cursor.AddDays(days));month=new DateTime(cursor.Year,cursor.Month,1);Invalidate();}catch(ArgumentOutOfRangeException){}}
            protected override bool IsInputKey(Keys keyData){Keys key=keyData&Keys.KeyCode;return key==Keys.Left||key==Keys.Right||key==Keys.Up||key==Keys.Down||base.IsInputKey(keyData);}
            protected override void OnKeyDown(KeyEventArgs e){
                if(e.KeyCode==Keys.Escape){if(owner.popup!=null)owner.popup.Close();owner.edit.Focus();}
                else if(e.KeyCode==Keys.Enter||e.KeyCode==Keys.Space)owner.Pick(cursor);
                else if(e.KeyCode==Keys.Left||e.KeyCode==Keys.Right)MoveCursor(e.KeyCode==Keys.Left?-1:1,false);
                else if(e.KeyCode==Keys.Up||e.KeyCode==Keys.Down)MoveCursor(e.KeyCode==Keys.Up?-7:7,false);
                else if(e.KeyCode==Keys.PageUp||e.KeyCode==Keys.PageDown)MoveCursor(e.KeyCode==Keys.PageUp?-1:1,true);
                else{base.OnKeyDown(e);return;}e.Handled=true;e.SuppressKeyPress=true;
            }
            protected override void OnMouseMove(MouseEventArgs e){int next=Hit(e.Location);if(hover!=next){hover=next;Cursor=next>=0?Cursors.Hand:Cursors.Default;Invalidate();}base.OnMouseMove(e);}
            protected override void OnMouseLeave(EventArgs e){hover=-1;Invalidate();base.OnMouseLeave(e);}
            protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button!=MouseButtons.Left)return;int hit=Hit(e.Location);if(hit==42||hit==43)MoveMonth(hit==42?-1:1);else if(hit>=0){DateTime date;if(DayAt(hit,out date)&&date>=Earliest&&date<=owner.maximum)owner.Pick(date);}}
            protected override void OnPaint(PaintEventArgs e){
                var g=e.Graphics;g.Clear(Ui.Bar);using(var p=new Pen(MainWindow.Border))g.DrawRectangle(p,0,0,Width-1,Height-1);
                var flags=TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding;
                TextRenderer.DrawText(g,month.ToString("yyyy 年 MM 月",CultureInfo.InvariantCulture),Font,new Rectangle(Header,0,Width-Header*2,Header),Ui.Accent,flags);
                using(var p=new Pen(Ui.Accent,Math.Max(1,Ui.Scale))){int y=Header/2,x=Header/2,d=Ui.Px(3);g.DrawLines(p,new[]{new Point(x+d,y-d),new Point(x-d,y),new Point(x+d,y+d)});x=Width-Header/2;g.DrawLines(p,new[]{new Point(x-d,y-d),new Point(x+d,y),new Point(x-d,y+d)});}
                string[] names={"日","一","二","三","四","五","六"};for(int i=0;i<7;i++){var r=DayRect(i);r.Y=Header;r.Height=Week;TextRenderer.DrawText(g,names[i],Font,r,MainWindow.Muted,flags);}
                for(int i=0;i<42;i++){
                    DateTime date;if(!DayAt(i,out date))continue;var r=DayRect(i);r.Inflate(-Ui.Px(2),-Ui.Px(2));bool valid=date>=Earliest&&date<=owner.maximum;
                    if(valid&&(date==cursor||i==hover))using(var b=new SolidBrush(Ui.Selection))g.FillRectangle(b,r);
                    if(date==owner.selected||(Focused&&date==cursor))using(var p=new Pen(Ui.Accent))g.DrawRectangle(p,r);
                    Color color=valid?(date.Month==month.Month?Ui.Accent:MainWindow.Muted):MainWindow.Border;
                    TextRenderer.DrawText(g,date.Day.ToString(CultureInfo.InvariantCulture),Font,r,color,flags);
                }
            }
        }
    }
}
