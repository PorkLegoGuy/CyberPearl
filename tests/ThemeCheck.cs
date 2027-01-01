using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// 使用隔离数据和无桌面父窗口，检查应用自己的输入控件，不接触运行中的配置。
class ThemeCheck
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static object Call(object value,string name,params object[] args){return value.GetType().GetMethod(name,Flags).Invoke(value,args);}
    static Control Part(Form f,string name){return (Control)f.GetType().GetField(name,Flags).GetValue(f);}
    static void Check(bool ok,string error){if(!ok)throw new Exception(error);}
    static void Raster(Control c,string path){
        using(var b=new Bitmap(c.Width,c.Height)){c.DrawToBitmap(b,new Rectangle(Point.Empty,c.Size));b.Save(path);}
    }
    static void SaveTheme(ApplicationContext app,Form f,string mode){Call(app,"SaveTheme",mode,"red");Call(f,"ApplyTheme",mode);}
    static Control Buttons(NumericUpDown number){foreach(Control c in number.Controls)if(!(c is TextBoxBase))return c;throw new Exception("没有数字按钮");}
    static void ClickNumber(NumericUpDown number,bool up){
        var buttons=Buttons(number);
        var mouse=new MouseEventArgs(MouseButtons.Left,1,buttons.Width/2,buttons.Height*(up?1:3)/4,0);
        Call(buttons,"OnMouseDown",mouse);Call(buttons,"OnMouseUp",mouse);buttons.Capture=false;
    }
    static void Inputs(Form f,ApplicationContext app,string output,string mode){
        Console.WriteLine("切换设置与主题 "+mode);SaveTheme(app,f,mode);Call(f,"SelectPage",1);f.PerformLayout();Console.WriteLine("设置布局成功");
        var edit=(TextBox)Part(f,"worker");
        var check=(CheckBox)Part(f,"autoRestart");
        var number=(NumericUpDown)Part(f,"poolPort");
        Check(edit.GetType().Name=="ThemeTextBox"&&check.GetType().Name=="ThemeCheckBox"&&number.GetType().Name=="ThemeNumber","输入控件没有接入主题");
        edit.Text="未保存的测试矿工";number.Value=3360;
        Console.WriteLine("点上箭头");ClickNumber(number,true);Check(number.Value==3361,"点击上箭头未增加");
        ClickNumber(number,false);Check(number.Value==3360,"点击下箭头未减少");
        number.Value=number.Maximum;ClickNumber(number,true);Check(number.Value==number.Maximum,"增量越过上限");
        number.Value=number.Minimum;ClickNumber(number,false);Check(number.Value==number.Minimum,"减量越过下限");
        number.Value=3360;
        bool before=check.Checked;Call(check,"OnClick",EventArgs.Empty);Check(check.Checked!=before,"复选框无法切换");
        check.Checked=before;
        var scroll=f.Controls.Find("SettingsScroll",true)[0];
        Check(scroll.GetType().Name=="ThemeScrollPanel","设置滚动区未接入主题");
        Console.WriteLine("绘制设置");scroll.CreateControl();scroll.PerformLayout();Application.DoEvents();
        Check((bool)f.GetType().Assembly.GetType("PearlLite.Ui").GetField("Light",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null)==(mode=="light"),"主题切换未实际生效");
        Raster(scroll,Path.Combine(output,"设置控件-"+mode+".png"));
        Raster(number,Path.Combine(output,"数字框-"+mode+".png"));
        Raster(check,Path.Combine(output,"复选框-"+mode+".png"));
        Call(f,"SelectPage",4);Application.DoEvents();
        var date=Part(f,"receiptDate");
        date.GetType().GetProperty("Value").SetValue(date,DateTime.Today.AddDays(-1),null);
        Check(((DateTime)date.GetType().GetProperty("Value").GetValue(date,null)).Date==DateTime.Today.AddDays(-1),"日期输入失效");
        Raster(date,Path.Combine(output,"日期框-"+mode+".png"));
        Check(edit.Text=="未保存的测试矿工","切换主题或页面丢失草稿");
        Console.WriteLine("{0}：主题输入、原生加减与边界、复选切换、日期编辑和草稿保留通过。",mode);
    }
    [STAThread] static int Main(string[] args){
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException+=delegate(object sender,System.Threading.ThreadExceptionEventArgs e){Console.Error.WriteLine("消息异常："+e.Exception.GetType().FullName+" / "+e.Exception.Message+Environment.NewLine+e.Exception.StackTrace);Environment.Exit(2);};
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        var assembly=Assembly.LoadFrom(args[0]);string output=args[1];Directory.CreateDirectory(output);
        Console.WriteLine("构造隔离应用");
        var app=(ApplicationContext)Activator.CreateInstance(assembly.GetType("PearlLite.App"),Flags,null,new object[]{Path.Combine(output,"隔离数据"),true,true},null);
        Console.WriteLine("构造测试窗体");
        try{
            using(var f=(Form)Activator.CreateInstance(assembly.GetType("PearlLite.MainWindow"),app,true))
            using(var host=new Panel()){
                Console.WriteLine("构造成功");
                f.GetType().GetProperty("MenuAnimations",Flags).SetValue(f,false,null);
                f.TopLevel=false;host.Controls.Add(f);Console.WriteLine("显示离屏控件");f.Visible=true;Console.WriteLine("显示成功");
                var timer=(Timer)f.GetType().GetField("refresh",Flags).GetValue(f);timer.Stop();
                Call(f,"ApplyDisplay",96,new Rectangle(0,0,1240,850),Rectangle.Empty);
                Inputs(f,app,output,"dark");Inputs(f,app,output,"light");
                SaveTheme(app,f,"dark");
                foreach(int dpi in new[]{120,144,192,240,96}){
                    Call(f,"ApplyDisplay",dpi,new Rectangle(0,0,3840,2200),Rectangle.Empty);
                    Call(f,"SelectPage",1);f.PerformLayout();Application.DoEvents();
                    var check=Part(f,"autoRestart");var number=Part(f,"poolPort");
                    Check(check.Height>=check.Font.Height&&number.Height>=number.Font.Height,"高缩放输入控件裁切");
                }
                f.Visible=false;host.Controls.Remove(f);
            }
            Console.WriteLine("输入控件 100%—250% 缩放往返通过。");return 0;
        }catch(Exception ex){for(int i=0;ex!=null&&i<8;i++,ex=ex.InnerException){Console.Error.WriteLine(ex.GetType().FullName);try{Console.Error.WriteLine(ex.Message);}catch{}}return 1;}
        finally{app.ExitThread();app.Dispose();}
    }
}
