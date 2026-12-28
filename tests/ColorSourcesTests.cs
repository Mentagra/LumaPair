using System;
using System.Text;

namespace LumaPair
{
    internal static partial class Tests
    {
        // Synthetic ICC bytes in big-endian order. The three curves deliberately
        // share one tag payload. No GDI, files, device handles or cursor access.
        sealed class IccFixture
        {
            internal const int White=228,Red=248,Green=268,Blue=288,Chad=308,Curve=352;
            internal readonly byte[] Data=new byte[392];

            internal void Code(int p,string value)
            {
                Encoding.ASCII.GetBytes(value,0,4,Data,p);
            }

            internal void Number(int p,int value)
            {
                for (int i=3; i>=0; --i) { Data[p+i]=(byte)(value&255); value>>=8; }
            }

            internal void Values(int p,params double[] values)
            {
                foreach (double v in values) { Number(p,(int)Math.Round(v*65536)); p+=4; }
            }

            internal void Tag(int index,string name,int offset,int size)
            {
                int p=132+index*12;
                Code(p,name); Number(p+4,offset); Number(p+8,size);
            }

            internal void Curves(int size)
            {
                Tag(4,"rTRC",Curve,size); Tag(5,"gTRC",Curve,size); Tag(6,"bTRC",Curve,size);
            }

            internal IccFixture()
            {
                Number(0,Data.Length); Data[8]=4;
                Code(12,"mntr"); Code(16,"RGB "); Code(20,"XYZ "); Code(36,"acsp");
                Values(68,.9642,1,.8249);
                Number(128,8);
                Tag(0,"wtpt",White,20); Tag(1,"rXYZ",Red,20);
                Tag(2,"gXYZ",Green,20); Tag(3,"bXYZ",Blue,20);
                foreach (int p in new[]{White,Red,Green,Blue}) Code(p,"XYZ ");
                Values(White+8,.9642,1,.8249);
                Values(Red+8,.43607,.22250,.01393);
                Values(Green+8,.38506,.71688,.09710);
                Values(Blue+8,.14307,.06062,.71417);
                Tag(7,"chad",Chad,44);
                Code(Chad,"sf32");
                Values(Chad+8,1.0478112,.0228866,-.0501270,.0295424,.9904844,-.0170491,
                    -.0092345,.0150436,.7521316);
                Curves(40); Code(Curve,"para"); Number(Curve+8,4<<16);
                Values(Curve+12,2.4,1/1.055,.055/1.055,1/12.92,.04045,0,0);
            }

            internal ColorProfile Read() { return ColorSources.Parse(Data); }
        }

        static void ColorSourcesTests()
        {
            var live=new Panel { Id=new string('A',64),DeviceName=@"\\.\DISPLAY3",
                Left=-2560,Top=-200,Width=2560,Height=1440 };
            var selected=live.Copy();
            selected.Left=-1920; selected.Width=1920;
            Expect(ColorSources.Matches(selected,live) && ColorSources.Contains(live,-2560,-200) &&
                ColorSources.Contains(live,-1,1239),"pick uses fresh physical bounds on a mixed-DPI desktop");
            Expect(!ColorSources.Contains(live,0,0) && !ColorSources.Contains(live,-2561,0) &&
                !ColorSources.Contains(live,-1,-201) && !ColorSources.Contains(live,-1,1240) &&
                !ColorSources.Contains(null,0,0) && !ColorSources.Contains(live,int.MaxValue,0),
                "no sampling outside half-open bounds or across an overflowing coordinate");
            live.Error="ambiguous";
            Expect(!ColorSources.Matches(selected,live),"reject a cloned output");
            live.Error=""; live.DeviceName=@"\\.\DISPLAY2";
            Expect(!ColorSources.Matches(selected,live),"stale GDI name");
            live.DeviceName=selected.DeviceName; live.Id=new string('B',64);
            Expect(!ColorSources.Matches(selected,live) && !ColorSources.Matches(selected,null),
                "a replacement panel cannot inherit a sample");
            var pixel=ColorSources.Pixel(0x0012abfe);
            Expect(pixel.Length==3 && pixel[0]==254 && pixel[1]==171 && pixel[2]==18 &&
                ColorSources.Pixel(0)[0]==0 && ColorSources.Pixel(0xffffff)[2]==255 &&
                ColorSources.Pixel(uint.MaxValue)==null,"decode BGR COLORREF, including true black and white");

            var srgb=new IccFixture().Read();
            Expect(srgb.Matrix && srgb.WhiteRgb!=null && srgb.WhiteRgb.Length==3 &&
                srgb.White.StartsWith("(0.312",StringComparison.Ordinal) &&
                srgb.Primaries.StartsWith("R (0.64",StringComparison.Ordinal),
                "undo a non-diagonal Bradford adaptation on both white and primaries");
            double peak=0;
            foreach (double channel in srgb.WhiteRgb) {
                Expect(channel>.995 && channel<=1,"D65 is neutral in relative linear sRGB");
                peak=Math.Max(peak,channel);
            }
            Expect(peak==1,"white is normalized by its strongest channel");
            var warm=new IccFixture();
            warm.Values(IccFixture.Chad+8,1,0,0,0,1,0,0,0,1.1);
            var estimated=warm.Read().WhiteRgb;
            Expect(estimated!=null && estimated[0]==1 && estimated[0]>estimated[1] && estimated[1]>estimated[2],
                "relative warm white preserves the direction of channel differences");

            foreach (Action<IccFixture> change in new Action<IccFixture>[] {
                f=>f.Number(128,7),
                f=>f.Code(IccFixture.Chad,"XYZ "),
                f=>f.Tag(7,"chad",IccFixture.Chad,40),
                f=>f.Values(IccFixture.Chad+8,1,0,0,0,1,0,0,0,1),
                f=>f.Values(IccFixture.Chad+8,1,0,0,1,0,0,0,0,1),
                f=>f.Values(IccFixture.Chad+8,1,0,0,0,.5,0,0,0,1),
                f=>{ f.Data[8]=2; f.Values(IccFixture.White+8,.9505,1,1.0888); }
            }) {
                var fixture=new IccFixture(); change(fixture);
                var result=fixture.Read();
                Expect(result.Matrix && result.White=="—" && result.WhiteRgb==null &&
                    result.Primaries.StartsWith("PCS D50",StringComparison.Ordinal),
                    "missing, singular or ambiguous adaptation cannot become a native white estimate");
            }

            var table=new IccFixture();
            int curve=IccFixture.Curve;
            table.Code(curve,"curv"); table.Curves(20); table.Number(curve+8,4);
            table.Number(curve+12,10000); table.Number(curve+16,unchecked((int)0x8000ffff));
            Expect(table.Read().Matrix,"shared monotonic sampled curves");
            table.Number(curve+16,100);
            Expect(!table.Read().Matrix,"reject decreasing samples");
            table.Curves(14); table.Number(curve+8,1); table.Number(curve+12,563<<16);
            Expect(table.Read().Matrix,"one-entry u8Fixed8 gamma");
            table.Number(curve+12,0);
            Expect(!table.Read().Matrix,"zero gamma");
            table.Curves(12); table.Number(curve+8,0);
            Expect(table.Read().Matrix,"zero entries denote an identity curve");

            Expect(!ColorSources.Parse(null).Matrix && !ColorSources.Parse(new byte[131]).Matrix,
                "no header or incomplete tag count");
            foreach (Action<IccFixture> change in new Action<IccFixture>[] {
                f=>f.Number(0,391), f=>f.Data[8]=3, f=>f.Code(36,"bad!"),
                f=>f.Code(12,"prtr"), f=>f.Code(16,"CMYK"), f=>f.Code(20,"Lab "),
                f=>f.Number(68,0), f=>f.Number(128,-1), f=>f.Number(128,int.MaxValue),
                f=>f.Number(128,26), f=>f.Number(136,132), f=>f.Number(136,-1),
                f=>f.Number(136,int.MaxValue), f=>f.Number(140,int.MaxValue),
                f=>f.Number(140,-1), f=>f.Number(136,IccFixture.White+1),
                f=>f.Tag(7,"chad",IccFixture.Blue+4,44),
                f=>f.Tag(7,"chad",IccFixture.Curve,20),
                f=>f.Tag(7,"chad",IccFixture.Curve,44),
                f=>f.Tag(6,"gTRC",curve,40), f=>f.Code(132,"none"),
                f=>f.Code(IccFixture.Blue,"bad!"), f=>f.Number(IccFixture.Green+4,1),
                f=>f.Number(IccFixture.White+8,0), f=>f.Values(IccFixture.Red+8,0,0,0),
                f=>f.Values(IccFixture.Red+8,.6,.2,.1),
                f=>f.Code(curve,"bad!"), f=>f.Number(curve+8,5<<16),
                f=>f.Number(curve+8,1), f=>f.Number(curve+12,0),
                f=>f.Number(curve+16,0), f=>f.Curves(36),
                f=>{ f.Code(curve,"curv"); f.Number(curve+8,int.MaxValue); }
            }) {
                var fixture=new IccFixture(); change(fixture);
                var result=fixture.Read();
                Expect(!result.Matrix && result.WhiteRgb==null && result.White=="—" && result.Primaries=="",
                    "ignore unsupported or corrupt RGB display data");
            }
        }
    }
}
