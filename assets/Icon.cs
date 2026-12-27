using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

// Design-time only. A rising sun, with the same two ridgelines as the window.
internal static class IconBuilder
{
    static Color C(string rgb) { return ColorTranslator.FromHtml("#" + rgb); }
    static byte[] Draw(int size)
    {
        using (var bmp = new Bitmap(size,size,PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(bmp))
        using (var output = new MemoryStream()) {
            g.ScaleTransform(size/100f,size/100f);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = new GraphicsPath()) {
                path.AddArc(1,1,44,44,180,90); path.AddArc(55,1,44,44,270,90);
                path.AddArc(55,55,44,44,0,90); path.AddArc(1,55,44,44,90,90);
                path.CloseFigure();
                using (var bg = new LinearGradientBrush(new Point(0,0),new Point(90,94),C("7257D4"),C("302482"))) g.FillPath(bg,path);
            }
            using (var sun = new LinearGradientBrush(new Point(50,15),new Point(50,64),C("FFBC32"),C("FF6B16"))) {
                using (var rind = new SolidBrush(C("FFE99E"))) g.FillEllipse(rind,17,13,66,66);
                g.FillEllipse(sun,21,17,58,58);
            }
            using (var pith = new Pen(C("FFF1BA"),size<=16?4:3)) {
                g.DrawLine(pith,50,46,50,15);
                g.DrawLine(pith,28,24,50,46);
                g.DrawLine(pith,72,24,50,46);
                g.DrawLine(pith,20,46,80,46);
            }
            using (var hill=new GraphicsPath()) {
                hill.AddBezier(10,55,40,35,55,70,90,46);
                hill.AddBezier(90,46,82,103,26,92,10,55);
                using (var b=new SolidBrush(C("6653CC"))) g.FillPath(b,hill);
            }
            using (var line=new Pen(Color.White,7)) {
                line.StartCap=line.EndCap=LineCap.Round;
                g.DrawBezier(line,16,71,41,87,59,52,84,66);
            }
            if (size==32) {
                var w = new BinaryWriter(output);
                w.Write(40); w.Write(size); w.Write(size*2); w.Write((short)1); w.Write((short)32);
                w.Write(0); w.Write(size*size*4); w.Write(new byte[16]);
                for (int y=size-1;y>=0;y--) for(int x=0;x<size;x++) w.Write(bmp.GetPixel(x,y).ToArgb());
                w.Write(new byte[4*size]);
            } else bmp.Save(output,ImageFormat.Png);
            return output.ToArray();
        }
    }
    static void Save(string filename, byte[] sizes)
    {
        using (var w = new BinaryWriter(File.Create(filename))) {
            w.Write((short)0);w.Write((short)1);w.Write((short)sizes.Length);
            int pos = 6+sizes.Length*16;
            var images = new byte[sizes.Length][];
            for(int i=0;i<sizes.Length;i++) {
                images[i]=Draw(sizes[i]);
                w.Write(sizes[i]); w.Write(sizes[i]); w.Write((short)0);
                w.Write((short)1); w.Write((short)32); w.Write(images[i].Length);
                w.Write(pos); pos+=images[i].Length;
            }
            foreach(var image in images) w.Write(image);
        }
    }
    static void Main(string[] args)
    {
        Save(args[0],new byte[] { 32,16,64 });
        Save(args[1],new byte[] { 32 });
    }
}
