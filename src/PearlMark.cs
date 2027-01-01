using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace PearlLite
{
    // 任务栏、窗口、托盘和风扇轴心共用一条轮廓。
    internal static class PearlMark
    {
        public static void Draw(Graphics g, float x, float y, float size, Color ink)
        {
            var state=g.Save(); g.TranslateTransform(x,y); g.ScaleTransform(size/72,size/72); g.TranslateTransform(-13,-14);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var fill=new SolidBrush(ink)) using(var p=new GraphicsPath()) {
                p.StartFigure(); p.AddBezier(38,24,9,24,9,58,38,58); p.CloseFigure();
                p.StartFigure(); p.AddLine(47,24,56,24); p.AddBezier(56,24,92,24,91,56,61,58);
                p.AddLine(61,58,61,54); p.AddBezier(61,54,79,51,78,28,56,28);
                p.AddLine(56,28,56,73); p.AddLine(56,73,66,73); p.AddLine(66,73,66,77);
                p.AddLine(66,77,37,77); p.AddLine(37,77,37,73); p.AddLine(37,73,47,73); p.CloseFigure();
                g.FillPath(fill,p);
            }
            g.Restore(state);
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr handle);
        internal static Icon Create(Color ink,int size) {
            using(var image=new Bitmap(size,size)) {
                using(var g=Graphics.FromImage(image))Draw(g,0,0,size,ink);
                IntPtr handle=image.GetHicon();
                try {using(var ico=Icon.FromHandle(handle))return (Icon)ico.Clone();}
                finally {DestroyIcon(handle);}
            }
        }
#if CREATE_ICON
        static void Main(string[] args)
        {
            int[] sizes={16,20,24,32,40,48,64,96,128,256};
            using(var output=new BinaryWriter(File.Create(args[0]))) {
                output.Write((short)0); output.Write((short)1); output.Write((short)sizes.Length);
                int offset=6+16*sizes.Length;
                foreach(int size in sizes) using(var image=new Bitmap(size,size)) using(var g=Graphics.FromImage(image)) using(var data=new MemoryStream()) {
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    Draw(g,0,0,size,Color.FromArgb(246,29,37));
                    image.Save(data,ImageFormat.Png);
                    output.Write((byte)size);output.Write((byte)size);output.Write((short)0);output.Write((short)1);output.Write((short)32);
                    output.Write((int)data.Length);output.Write(offset);
                    long header=output.BaseStream.Position; output.BaseStream.Position=offset;
                    output.Write(data.ToArray()); offset+=(int)data.Length; output.BaseStream.Position=header;
                }
            }
        }
#endif
    }
}
