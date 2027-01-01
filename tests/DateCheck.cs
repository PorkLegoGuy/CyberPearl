using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// 只构造日期控件与离屏日历，不创建应用实例，不读取本机配置。
class DateCheck
{
    const BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
    static object Call(object value,string name,params object[] args){return value.GetType().GetMethod(name,Flags).Invoke(value,args);}
    static object Field(object value,string name){return value.GetType().GetField(name,Flags).GetValue(value);}
    static DateTime Value(Control picker){return (DateTime)picker.GetType().GetProperty("Value").GetValue(picker,null);}
    static void Set(Control picker,string name,DateTime date){picker.GetType().GetProperty(name).SetValue(picker,date,null);}
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    static Control Calendar(Control picker){return (Control)Activator.CreateInstance(picker.GetType().GetNestedType("CalendarSurface",BindingFlags.NonPublic),Flags,null,new object[]{picker,Value(picker)},null);}
    static void Paint(Control control,string path){using(var bitmap=new Bitmap(control.Width,control.Height))using(var graphics=Graphics.FromImage(bitmap)){Call(control,"OnPaint",new PaintEventArgs(graphics,new Rectangle(Point.Empty,control.Size)));bitmap.Save(path);}}
    [STAThread] static int Main(string[] args){
        try{
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            var assembly=Assembly.LoadFrom(args[0]);string output=args[1];Directory.CreateDirectory(output);
            using(var picker=(Control)Activator.CreateInstance(assembly.GetType("PearlLite.ThemeDatePicker"),true)){
                int changes=0;EventHandler changed=delegate {changes++;};picker.GetType().GetEvent("ValueChanged").AddEventHandler(picker,changed);
                var edit=(TextBox)Field(picker,"edit");
                Set(picker,"MaxDate",new DateTime(2024,3,31));Set(picker,"Value",new DateTime(2024,1,31));int before=changes;
                edit.Text="2024-02-29";Call(picker,"Commit");Check(Value(picker)==new DateTime(2024,2,29)&&changes==before+1,"闰日录入或变化事件错误");
                edit.Text="2024-02-30";Call(picker,"Commit");Check(edit.Text=="2024-02-29"&&changes==before+1,"无效日期未恢复或重复触发事件");
                Call(picker,"EditKey",edit,new KeyEventArgs(Keys.Up));Check(Value(picker)==new DateTime(2024,3,1),"上下键增减日期失败");
                Call(picker,"EditKey",edit,new KeyEventArgs(Keys.PageDown));Check(Value(picker)==new DateTime(2024,3,31),"翻页键未切月或越过上限");
                Set(picker,"Value",new DateTime(2024,1,31));
                using(var calendar=Calendar(picker)){
                    Call(calendar,"MoveMonth",1);Check((DateTime)Field(calendar,"cursor")==new DateTime(2024,2,29),"鼠标切月后的键盘日期仍在旧月份");
                    Call(calendar,"OnKeyDown",new KeyEventArgs(Keys.Enter));Check(Value(picker)==new DateTime(2024,2,29),"切月后回车选中了旧日期");
                }
                Set(picker,"Value",DateTime.MinValue);Check(Value(picker)==new DateTime(1900,1,1),"日期下界失效");
                Call(picker,"EditKey",edit,new KeyEventArgs(Keys.Down));Check(Value(picker)==new DateTime(1900,1,1),"键盘可越过日期下界");
                Set(picker,"MaxDate",DateTime.MaxValue);Set(picker,"Value",DateTime.MaxValue);
                using(var calendar=Calendar(picker)){Paint(calendar,Path.Combine(output,"最晚日期.png"));Call(calendar,"MoveMonth",1);Check(((DateTime)Field(calendar,"month")).Year==9999,"月份上界处理错误");}
                Set(picker,"MaxDate",new DateTime(2024,3,10));Check(Value(picker)==new DateTime(2024,3,10),"修改上界后没有收敛当前日期");
                using(var oldFont=new Font("Segoe UI",9))using(var nextFont=new Font("Segoe UI",14)){
                    picker.Font=oldFont;var popup=new ToolStripDropDown();
                    popup.Items.Add(new ToolStripControlHost(Calendar(picker)){Font=oldFont});
                    picker.GetType().GetField("popup",Flags).SetValue(picker,popup);picker.Font=nextFont;
                    Check(popup.IsDisposed&&Field(picker,"popup")==null,"切换字体未释放独立弹层");
                    Check(edit.Font==nextFont,"内部输入字体未跟随外部字体");picker.Font=Control.DefaultFont;
                }
                var ui=assembly.GetType("PearlLite.Ui");var scale=ui.GetField("Scale",BindingFlags.Static|BindingFlags.NonPublic);
                foreach(float factor in new[]{1f,1.5f,2.5f,1f}){
                    scale.SetValue(null,factor);using(var font=new Font("Segoe UI",12*factor,GraphicsUnit.Pixel)){
                        picker.Font=font;picker.Width=(int)(140*factor);
                        Check(picker.Height>=edit.Height+4&&edit.Right<((Control)Field(picker,"expand")).Left,"高缩放日期输入内容重叠");
                        using(var calendar=Calendar(picker))Paint(calendar,Path.Combine(output,"日历-"+factor.ToString("0.0",System.Globalization.CultureInfo.InvariantCulture)+".png"));
                        picker.Font=Control.DefaultFont;
                    }
                }
                scale.SetValue(null,1f);
            }
            Console.WriteLine("日期录入、闰日、上下界、切月后回车、字体释放与缩放绘制通过。");return 0;
        }catch(Exception ex){for(;ex!=null;ex=ex.InnerException)Console.Error.WriteLine(ex.GetType().Name+"："+ex.Message);return 1;}
    }
}
