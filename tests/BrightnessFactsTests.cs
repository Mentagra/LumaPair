using System;
using System.Collections.Generic;
using System.Linq;
using Output = System.Tuple<long,uint>;

namespace LumaPair
{
    internal static class BrightnessFactsTests
    {
        internal static void Run(Action<bool,string> expect)
        {
            var a=new Panel { Id=new string('a',64), DeviceName="one", BuiltIn=true };
            var b=new Panel { Id=new string('b',64), DeviceName="two" };
            var first=Tuple.Create(1L,7u);
            var other=Tuple.Create(-2L,7u);
            var routes=new Dictionary<string,Output>(StringComparer.OrdinalIgnoreCase) { {"TWO",other},{"ONE",first} };
            var ratings=new Dictionary<Output,double> { {first,500},{other,282.8555} };
            var neutral=GpuColor.Ramp(new RgbLevels(100,100,100,100,100,100,5));
            var adjusted=GpuColor.Ramp(new RgbLevels(92,85,93,100,100,100,11));
            Func<Panel,ushort[]> read=p=>p==a ? neutral : adjusted;
            Func<BrightnessFacts> collect=()=>BrightnessFacts.Collect(a,b,()=>routes,()=>ratings,read);
            var facts=collect();
            expect(facts!=null && facts.SourceNits==500 && facts.TargetNits==282.8555 &&
                facts.SourceRgb.SequenceEqual(new[]{100,100,100}) && facts.TargetRgb.SequenceEqual(new[]{92,85,93}),
                "full-frame ratings use adapter and target together, independently of enumeration order");
            var reverse=BrightnessFacts.Collect(b,a,()=>routes,()=>ratings,read);
            expect(reverse!=null && reverse.SourceNits==facts.TargetNits && reverse.TargetNits==facts.SourceNits &&
                reverse.SourceRgb.SequenceEqual(facts.TargetRgb),"reversed pair keeps each output's own ramp");
            expect(BrightnessFacts.IsSdr(0,0) && BrightnessFacts.IsSdr(1,0) &&
                !BrightnessFacts.IsSdr(2,0) && !BrightnessFacts.IsSdr(4,0) &&
                !BrightnessFacts.IsSdr(0,1) && !BrightnessFacts.IsSdr(1,2),
                "reject active HDR and wide gamut, including legacy flags");
            routes["two"]=first;
            expect(collect()==null,"duplicate output on two sources");
            routes["two"]=other;
            b.DeviceName="ONE";
            expect(collect()==null,"clone on one GDI source");
            b.DeviceName="two";
            b.Id=a.Id.ToUpperInvariant();
            expect(collect()==null,"same physical panel");
            b.Id=new string('b',64);
            ratings.Remove(other);
            expect(collect()==null,"never use the other adapter's rating for an unknown target");
            foreach (double invalid in new[]{0,-1,Double.NaN,Double.PositiveInfinity,10001}) {
                ratings[other]=invalid;
                expect(collect()==null,"missing or implausible luminance");
            }
            ratings[other]=282.8555;
            neutral[1]++;
            expect(collect()==null,"foreign laptop ramp");
            neutral[1]--;
            adjusted[400]--;
            expect(collect()==null,"foreign receiver ramp");
            adjusted[400]++;
            int reads=0;
            expect(BrightnessFacts.Collect(a,b,()=>routes,()=>ratings,p=>++reads==4 ? neutral : read(p))==null,
                "a correction changed during the read");
            int scans=0;
            var swapped=new Dictionary<string,Output> { {"one",other},{"two",first} };
            expect(BrightnessFacts.Collect(a,b,()=>++scans==1 ? routes : swapped,()=>ratings,read)==null,
                "reject a reconnected pair before returning the proposal");
        }
    }
}
