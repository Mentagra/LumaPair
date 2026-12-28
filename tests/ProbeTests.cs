using System;
using System.Collections.Generic;
using System.IO;

namespace LumaPair
{
    internal static class ProbeTests
    {
        static void ReaderProtocol(Action<bool,string> expect)
        {
            int calls = 0;
            string id = new string('a', 64);
            Func<string,string,string> read = (kind, key) => {
                ++calls;
                return key == id ? "33" : "screens";
            };
            var writer = new StringWriter { NewLine = "\n" };
            string commands = "inventory\ninspect " + id + "\nexternal " + id + "\ninternal " + id + "\nstate " + id + "\n";
            expect(Transport.Serve(new StringReader(commands), writer, () => true, read) == 0 &&
                calls == 5 && writer.ToString() == "LP2.screens\nLP2.33\nLP2.33\nLP2.33\nLP2.33\n",
                "multiple read replies stay framed, EOF stops the worker");
            foreach (string invalid in new[] { "power " + id + " 5", "power " + id, "set " + id,
                "set " + id + " 1", "probe " + id, "inventory " + id, "inspect bad",
                "external " + id + " extra", "internal", "state " + new string('x', 64) }) {
                writer.GetStringBuilder().Clear();
                expect(Transport.Serve(new StringReader(invalid), writer, () => true, read) == 2 &&
                    calls == 5 && writer.ToString() == "", "reject non-reader command " + invalid.Split(' ')[0]);
            }
            int checks = 0;
            expect(Transport.Serve(new StringReader(commands), writer, () => ++checks <= 2, read) == 2 &&
                calls == 6 && writer.ToString() == "LP2.screens\n", "recheck local session before each read");
            writer.GetStringBuilder().Clear();
            checks = 0;
            expect(Transport.Serve(new StringReader(commands), writer, () => ++checks == 1, read) == 2 &&
                calls == 7 && writer.ToString() == "", "discard results after a console session switch");
        }

        internal static void Run(Action<bool,string> expect)
        {
            ReaderProtocol(expect);
            var calls=new List<byte>();
            var r=ProbeReport.External(delegate(byte code,out uint n,out uint max) {
                calls.Add(code);
                max=200;
                n=code==0x10?84u:code==0x60?17u:code==0x62?42u:code==0xd6?1u:0u;
                return code!=0x12;
            },()=>true);
            var decoded=ProbeReport.Decode(r.Encode());
            expect(calls.Count==5 && decoded.Brightness==42 && decoded.Power==1 &&
                decoded.Contrast==-1 && decoded.Input==17 && decoded.Volume==21,"partial DDC/CI support");
            calls.Clear();
            r=ProbeReport.External(delegate(byte code,out uint n,out uint max) {
                calls.Add(code); n=4; max=5; return true;
            },()=>true);
            expect(calls.Count==1 && r.Power==4 && r.Input==-1,"no extra probes for a sleeping monitor");
            r=ProbeReport.External(delegate(byte code,out uint n,out uint max) {
                max=0; n=0; return false;
            },()=>true);
            expect(r.Brightness==-1 && r.Input==-1 && r.Power==-1 && r.Volume==-1,"missing DDC never reports success");
            bool stopped=false;
            try {
                ProbeReport.External(delegate(byte code,out uint n,out uint max) {
                    max=10; n=1; return true;
                },()=>false);
            } catch(IOException) {stopped=true;}
            expect(stopped,"hotplug during diagnostic");
            var p=new Panel { Id=new string('1',64), Left=-2560,Top=-460,Width=2560,Height=1440, Primary=true };
            var v=new View { Panels=new List<Panel>{p} };
            var state=new State { Local=true,Display=1,Lid=1 };
            var wire=Transport.Decode(Transport.Encode(v.Panels))[0];
            expect(wire.Primary && wire.Left==-2560 && wire.Top==-460 && wire.Height==1440 && wire.Width==2560,
                "negative desktop coordinates pass through worker");
            expect(ProbeReport.Allowed(v,state,p.Id),"allow an active known screen");
            for(int i=0;i<8;i++){
                state.Suspended=i==0;state.Lid=i==1?0:1;state.Display=i==2?2:1;
                v.Conflict=i==3;state.Locked=i==4;v.Dark=i==5;v.Pending=i==6?1:0;
                expect(!ProbeReport.Allowed(v,state,i==7?"invalid":p.Id),"blocked probe "+i);
            }
            v.Panels.Add(p.Copy());
            expect(!ProbeReport.Allowed(v,state,p.Id),"ambiguous monitor");
            foreach(string data in new[]{"",new ProbeReport {Volume=101}.Encode(),new ProbeReport {Power=7}.Encode()}) {
                bool rejected=false;
                try { ProbeReport.Decode(data); } catch (InvalidDataException) { rejected=true; }
                expect(rejected,"invalid probe response");
            }
        }
    }
}
