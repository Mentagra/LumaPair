using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace LumaPair
{
    internal static class MeasuredCurveTests
    {
        static readonly string Laptop=new string('A',64), Desk=new string('B',64), Other=new string('C',64);
        static readonly int[] Basis={0,15,33,62,100};
        static int[] Blank() { return Enumerable.Repeat(-1,101).ToArray(); }

        static bool Valid(int[] table,int[] points)
        {
            if (table==null || table.Length!=101) return false;
            for (int i=0;i<=100;i++)
                if (table[i]<0 || table[i]>100 || (i>0 && table[i]<table[i-1]) ||
                    (points[i]>=0 && points[i]!=table[i])) return false;
            return true;
        }

        internal static void Run(Action<bool,string> expect)
        {
            var points=Blank();
            points[67]=90;
            foreach (var basis in new[]{Basis,new[]{0,15,58,100,100},new int[5]}) {
                var table=Config.FitMeasured(basis,points);
                expect(Valid(table,points) && table[75]==92 && table[90]==97 &&
                    table[99]==99 && table[100]==100,"reserve upper range above a single observation");
            }
            var left=Blank();
            left[50]=65;
            expect(Config.FitMeasured(new[]{0,12,40,80,100},left)[25]==20 &&
                Config.FitMeasured(new int[5],left)[25]==33,"scaled lower curve and zero-prefix fallback");
            var multi=Blank();
            multi[0]=4; multi[7]=4; multi[24]=22; multi[53]=34; multi[67]=90; multi[100]=96;
            var fitted=Config.FitMeasured(Basis,multi);
            expect(Valid(fitted,multi) && fitted[15]==12 && fitted[60]==62 && fitted[100]==96,
                "interpolate between arbitrary measurements and respect measured endpoints");
            multi[67]=100; multi[100]=-1;
            fitted=Config.FitMeasured(Basis,multi);
            expect(fitted[66]<100 && fitted.Skip(67).All(v=>v==100),"confirmed saturation takes precedence");
            var top=Blank();
            top[80]=99; top[100]=100;
            expect(Config.FitMeasured(Basis,top)[90]==100,"round between explicit endpoints without a synthetic cap");
            foreach (var basis in new[]{Basis,new int[5],new[]{0,0,95,100,100}}) {
                bool valid=true;
                for (int x=0;x<=100;x++) {
                    var single=Blank();
                    for (int y=0;y<=100;y++) {
                        single[x]=y;
                        var table=Config.FitMeasured(basis,single);
                        valid &= Valid(table,single) && (x==100 || table[100]==100) &&
                            (x==100 || y==100 || table[99]<100);
                    }
                }
                expect(valid,"all 101 by 101 single-point choices preserve the confirmation and monotonicity");
            }
            RoundTrip(expect);
            Isolation(expect,points);
            References(expect,points);
            Corruption(expect,points);
        }

        static void RoundTrip(Action<bool,string> expect)
        {
            foreach (int count in new[]{1,50,51,101}) {
                var points=Blank();
                for (int i=0;i<count;i++) {
                    int x=count==1 ? 67 : i*100/(count-1);
                    points[x]=count==1 ? 90 : x;
                }
                var c=new Config();
                c.Linked.Add(Desk);
                c.SetCalibration(Other,Basis);
                c.SetOffset(Desk,22);
                c.SetIndividualLevel(Desk,83);
                expect(c.SetMeasured(Desk,Laptop,Basis,points) && c.Offset(Desk)==0 &&
                    !c.Individual.ContainsKey(Desk) && c.Linked.SetEquals(new[]{Desk}),"replace the selected curve only");
                c.SetOffset(Desk,3);
                var records=c.WriteCalibration();
                expect(records.Length==2 && records[0]==Other+"=0,15,33,62,100" &&
                    records[1].StartsWith(Desk+"=M1:",StringComparison.Ordinal) && records[1].Length<=290,
                    "single bounded record per receiver including legacy curves");
                var stored=new Dictionary<string,object>();
                Prefs.Encode(c,(k,v)=>stored[k]=v);
                var local=Prefs.Decode(k=>stored[k]);
                int writes=0;
                Prefs.SaveChanges(local,k=>stored[k],(k,v)=>writes++);
                expect(writes==0,"unchanged measured records do not rewrite settings");
                var portable=ProfileFile.Encode(c);
                var imported=ProfileFile.Decode(portable,new Config());
                expect(ProfileFile.Encode(imported).SequenceEqual(portable),"portable measured profile is canonical");
                var session=new PolicySession();
                var state=new State { Local=true,Display=1,Lid=1,Supply=1,Hour=12 };
                session.Decide(PolicySession.Request(c,state),1,1);
                var table=Config.FitMeasured(Basis,points);
                foreach (var restored in new[]{local,imported,session.Profile,c.Copy()}) {
                    expect(restored.Measured(Desk,Laptop).SequenceEqual(points) &&
                        restored.Measured(Desk,Other).All(y=>y==-1) &&
                        restored.MeasurementBasis(Desk).SequenceEqual(Basis) &&
                        restored.Calibration(Other).SequenceEqual(Basis) && restored.MeasurementBasis(Other)==null &&
                        restored.Offset(Desk)==3 && Enumerable.Range(0,101).All(x=>restored.Calibrated(Desk,x)==table[x]),
                        "profile, wire and snapshot preserve exact measurements with a separate manual offset");
                }
                if (count==1)
                    expect(c.Calibration(Desk).SequenceEqual(new[]{0,25,50,75,100}.Select(x=>table[x])) &&
                        Config.Interpolate(c.Calibration(Desk),67)!=90 && Rules.Target(c,state,67,Desk)==93,
                        "the engine uses the full measured table, not the five-point editor projection");
            }
        }

        static void Isolation(Action<bool,string> expect,int[] points)
        {
            var c=new Config();
            var basis=(int[])Basis.Clone();
            var input=(int[])points.Clone();
            expect(c.SetMeasured(Desk,Laptop,basis,input),"valid measurement");
            var snapshot=c.Copy();
            basis[1]=1; input[67]=1;
            c.MeasurementBasis(Desk)[1]=2;
            c.Measured(Desk,Laptop)[67]=2;
            c.ConfirmedLevels(Desk)[67]=3;
            c.Calibration(Desk)[2]=2;
            expect(c.MeasurementBasis(Desk)[1]==15 && c.Measured(Desk,Laptop)[67]==90 &&
                c.ConfirmedLevels(Desk).SequenceEqual(points) &&
                c.Calibrated(Desk,67)==90,"inputs and accessor results are isolated");
            c.SetOffset(Desk,-4);
            var bad=Blank();
            bad[10]=51; bad[20]=50;
            var low=Blank(); low[0]=-2;
            var high=Blank(); high[100]=101;
            foreach (var invalid in new[]{null,Blank(),new int[100],new int[102],bad,low,high}) {
                expect(Config.FitMeasured(Basis,invalid)==null && !c.SetMeasured(Desk,Laptop,Basis,invalid),
                    "reject malformed, empty or decreasing observations");
            }
            expect(!c.SetMeasured(Desk,Desk.ToLowerInvariant(),Basis,points) &&
                !c.SetMeasured(null,Laptop,Basis,points) && !c.SetMeasured(Desk,"auto",Basis,points) &&
                !c.SetMeasured(Desk,Laptop,null,points) && !c.SetMeasured(Desk,Laptop,new[]{0,20,10,50,99},points) &&
                c.Offset(Desk)==-4 && c.Calibrated(Desk,67)==90,"invalid edits leave the previous curve intact");
            var another=Blank(); another[31]=19;
            expect(c.SetMeasured(Desk,Other,Basis,another) && c.Measured(Desk,Laptop).All(y=>y==-1) &&
                c.Measured(Desk,Other)[31]==19 && c.Calibrated(Desk,31)==19 && c.Offset(Desk)==0,
                "a different source starts its own session for the same receiver");
            expect(c.SetCalibration(Desk,c.Calibration(Desk)) && c.MeasurementBasis(Desk)==null &&
                c.ConfirmedLevels(Desk)==null &&
                c.Measured(Desk,Other).All(y=>y==-1) && snapshot.Measured(Desk,Laptop)[67]==90,
                "explicit five-point edits clear confirmations without affecting snapshots");
            expect(c.SetMeasured(Desk,Laptop,Basis,points) && c.SetCalibration(Desk,new[]{0,25,50,75,100}) &&
                c.WriteCalibration().Length==0 && c.Calibrated(Desk,67)==67,"reset removes the measured record");
        }

        sealed class Pair : Devices
        {
            internal readonly Panel Receiver=new Panel { Id=Desk,Percent=42 };
            internal bool Unexpected;
            internal override List<Panel> Scan()
            {
                return new List<Panel> { new Panel { Id=Laptop,BuiltIn=true,Percent=67 },
                    new Panel { Id=Other,Percent=67 },Receiver.Copy() };
            }
            internal override int Read(string id) { Unexpected |= id!=Laptop; return 67; }
            internal override int ReadExternal(string id) { Unexpected |= id!=Other; return 67; }
            internal override Panel Set(string id,int n)
            {
                Unexpected |= id!=Desk;
                Receiver.Percent=n;
                return Receiver.Copy();
            }
            internal override int CheckPower(string id) { Unexpected=true; return -1; }
            internal override string Power(string id,int mode) { Unexpected=true; return Transport.Failure; }
            internal override void Save(HashSet<string> pending) { Unexpected=true; }
            internal override bool Hold(bool enabled) { Unexpected=true; return false; }
        }

        static void References(Action<bool,string> expect,int[] points)
        {
            var c=new Config();
            c.Linked.Add(Desk);
            c.SetMeasured(Desk,Laptop,Basis,points);
            c.SetOffset(Desk,3);
            expect(c.Calibrated(Desk,67,Laptop)==90 && c.Calibrated(Desk,67,Other)==67 &&
                c.SharedTarget(Desk,67,Other)==70 && c.Requested(Desk,67,Other)==70 &&
                c.Requested(Desk,67)==93 && c.Requested(Desk,67,"manual")==93,
                "a different physical reference bypasses only the measured curve");
            var pair=new Pair();
            var loop=new Controller(pair,new HashSet<string>());
            var s=new State { Local=true,Lid=1,Display=1,Supply=1,Hour=12 };
            Func<long,View> step=t=>loop.Step(c,s,t,false,false,()=>false);
            expect(step(0).SourceId==Laptop && pair.Receiver.Percent==93,"auto uses the measured laptop reference");
            c.Source=Other;
            var view=step(100);
            object ticket=new object();
            view.ConfirmReturn(c,Desk,ticket);
            expect(view.SourceId==Other && pair.Receiver.Percent==70 && view.BrightnessReturn==ticket,
                "changing the reference at the same level also changes the rollback target");
            c.Range(Desk,72,92);
            step(200);
            expect(pair.Receiver.Percent==72,"the receiver range survives a source mismatch");
            c.SetProgram("viewer",67);
            s.Foreground="viewer.exe";
            expect(step(300).Automatic && pair.Receiver.Percent==92,"a program supplies a logical level without a display ID");
            s.Foreground=null;
            c.Source="manual"; c.Manual=67;
            step(400);
            expect(pair.Receiver.Percent==92,"manual mode retains the measured mapping");
            c.Linked.Add(Other);
            c.Source=Config.Adaptive;
            expect(step(500).SourceId==Other && pair.Receiver.Percent==72 && !pair.Unexpected,
                "an adaptive external source cannot inherit the laptop curve");
            c.Source=Laptop;
            c.Linked.Remove(Other);
            step(600);
            expect(pair.Receiver.Percent==92 && c.Measured(Desk,Laptop)[67]==90 && !pair.Unexpected,
                "returning to the original reference restores its measured mapping");
            c.SetCalibration(Desk,Basis);
            expect(c.Calibrated(Desk,67,Other)==53,"legacy manual curves remain independent of source");
        }

        static void Corruption(Action<bool,string> expect,int[] points)
        {
            var c=new Config();
            c.SetCalibration(Other,Basis);
            c.SetMeasured(Desk,Laptop,Basis,points);
            string[] records=c.WriteCalibration();
            string valid=records[1];
            string json=Encoding.UTF8.GetString(ProfileFile.Encode(c));
            foreach (string bad in new[]{valid.Substring(0,valid.Length-1),valid.Replace("M1:","M2:"),
                valid.Replace(Laptop,Other),valid.Substring(0,133)+"!"+valid.Substring(134),valid+new string('x',300)}) {
                var local=new Config();
                local.ReadCalibration(new[]{records[0],bad});
                expect(local.MeasurementBasis(Desk)==null && local.Calibrated(Desk,67)==67 &&
                    local.Calibration(Other).SequenceEqual(Basis),"corrupt records cannot alter a different monitor");
                bool rejected=false;
                try { ProfileFile.Decode(Encoding.UTF8.GetBytes(json.Replace(valid,bad)),new Config()); }
                catch (InvalidDataException) { rejected=true; }
                expect(rejected,"portable import rejects damaged confirmations");
            }
            var ambiguous=new Config();
            ambiguous.ReadCalibration(new[]{valid,Desk+"=0,15,33,62,100"});
            expect(ambiguous.WriteCalibration().Length==0,"conflicting receiver records fail closed");

            // Fill a valid policy packet to within a single display ID of the wire limit.
            var large=new Config();
            large.SetOffset(Desk,22);
            int space=PolicyPipe.MaxBytes-PolicySession.Request(large,new State()).Length;
            for (int i=0;i<space/65;i++)
                (i<512 ? large.Known : large.Linked).Add(i.ToString("X64",CultureInfo.InvariantCulture));
            expect(PolicySession.Request(large,new State()).Length<=PolicyPipe.MaxBytes &&
                !large.SetMeasured(Desk,Laptop,Basis,points) && large.Offset(Desk)==22 && large.WriteCalibration().Length==0,
                "reject a new measurement that would overflow the policy frame without clearing the offset");
            expect(!large.SetCalibration(Desk,new[]{0,15,40,65,99}) && large.Offset(Desk)==22 &&
                large.WriteCalibration().Length==0,"manual points cannot overrun the live policy frame");
            large.LidCandidates=large.Known;
            large.SyncCandidates=large.Linked;
            large.Known=new HashSet<string>();
            large.Linked=new HashSet<string>();
            expect(ProfileFile.Encode(large).Length<ProfileFile.Limit &&
                !large.SetMeasured(Desk,Laptop,Basis,points) && large.Offset(Desk)==22,
                "live policy frame includes local candidates even when portable data is small");
            large.SyncCandidates.Clear();
            large.LidCandidates.Add(Other);
            expect(!large.SetMeasured(Desk,Laptop,Basis,points),"reject local collections beyond the service reader limit");
            expect(!large.SetCalibration(Desk,Basis),"manual points check local collections too");
            var full=new Config();
            full.ReadCalibration(Enumerable.Range(0,512).Select(i=>
                i.ToString("X64",CultureInfo.InvariantCulture)+"=0,16,38,65,95").ToArray());
            expect(full.WriteCalibration().Length==512 && !full.SetCalibration(Desk,Basis) &&
                !full.SetMeasured(Desk,Laptop,Basis,points) && full.WriteCalibration().Length==512,
                "adding a 513th curve must never invalidate a readable set");
            expect(full.SetCalibration(new string('0',64),Basis) && full.WriteCalibration().Length==512,
                "a replacement still fits at the curve count limit");
        }
    }
}
