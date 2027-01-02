using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Text;

namespace LumaPair
{
    // Real pipes and child processes, synthetic hardware. Every child is the
    // test executable and exits even if a parent fails to tear down the pipe.
    internal static class ProcessTests
    {
        static readonly string good=new string('A',64), hang=new string('B',64),
            eof=new string('C',64), bad=new string('D',64);

        // Match the reader in Transport.Child, including preamble detection.
        static StreamReader OpenInput(Stream stream)
        {
            return new StreamReader(stream,Encoding.ASCII);
        }

        internal static int Child(string[] args)
        {
            if (args.Length==2 && args[1]=="reader") {
                using (var input=OpenInput(Console.OpenStandardInput()))
                using (var output=new StreamWriter(Console.OpenStandardOutput(),Encoding.ASCII) { AutoFlush=true }) {
                    string line;
                    while ((line=input.ReadLine())!=null) {
                        if (line=="internal "+hang) Thread.Sleep(15000);
                        else if (line=="external "+eof) return 7;
                        else if (line=="external "+bad) { output.WriteLine("LP1.99"); continue; }
                        else if (line!="external "+good) return 8;
                        output.WriteLine(line=="external "+good ? "LP2.43" : "LP2.99");
                    }
                }
                return 0;
            }
            if (args.Length!=4 || args[1]!="set" || args[3]!="37") return 9;
            if (args[2]==hang) Thread.Sleep(15000);
            if (args[2]==eof) return 7;
            Console.Write("LP1."+Transport.Encode(new List<Panel>{new Panel {Id=good,Percent=37}}));
            return 0;
        }

        // A Windows UTF-8 console can cause a redirected writer to start with a BOM.
        // Exercise both wire encodings even on machines using a legacy code page.
        static void CheckReaderEncoding(Action<bool,string> expect, bool bom)
        {
            var encoding=new UTF8Encoding(bom);
            using (var stream=new MemoryStream()) {
                using (var writer=new StreamWriter(stream,encoding,1024,true)) {
                    writer.WriteLine("external "+good);
                    writer.WriteLine("external "+good);
                }
                stream.Position=0;
                using (var input=OpenInput(stream))
                using (var output=new StringWriter()) {
                    int result=Transport.Serve(input,output,()=>true,(kind,id)=>kind=="external" && id==good ? "43" : "0");
                    expect(result==0 && output.ToString()=="LP2.43"+Environment.NewLine+"LP2.43"+Environment.NewLine,
                        "production reader handles two commands, BOM="+bom);
                }
            }
        }

        internal static void Run(Action<bool,string> expect)
        {
            try {
                CheckReaderEncoding(expect,false);
                CheckReaderEncoding(expect,true);
                Console.WriteLine("Reader input preamble length: "+Console.InputEncoding.GetPreamble().Length);
                expect(Transport.Read("external",good)==43,"real pipe round trip");
                foreach (var id in new[]{eof,bad}) {
                    expect(Transport.Read("external",id)==-1,"reject reader EOF and wrong protocol");
                    expect(Transport.Read("external",good)==43,"replace abandoned reader");
                }
                var timer=Stopwatch.StartNew();
                expect(Transport.Read("internal",hang)==-1 && timer.ElapsedMilliseconds>=Transport.ReadTimeoutMs &&
                    timer.ElapsedMilliseconds<14000,"enforce WMI reader timeout on a real child");
                expect(Transport.Read("external",good)==43,"read after WMI timeout");
                using (var issued=new ManualResetEventSlim()) {
                    bool cancelled=false;
                    int polls=0;
                    var worker=new Thread(delegate() {
                        try {
                            Transport.Read("internal",hang,delegate {
                                if (++polls==2) issued.Set(); // warmed channel, inside the response loop
                                return false;
                            });
                        } catch (OperationCanceledException) { cancelled=true; }
                    }) { IsBackground=true };
                    worker.Start();
                    bool inFlight=issued.Wait(5000);
                    Transport.StopReader();
                    expect(inFlight && worker.Join(5000) && cancelled,"concurrent stop interrupts the in-flight request");
                }
                expect(Transport.Read("external",good)==43,"late reply cannot reach the next channel");
                foreach (var id in new[]{eof,bad,hang}) {
                    bool rejected=false;
                    try { Transport.Set(id,37); }
                    catch (TimeoutException) { rejected=id==hang; }
                    catch (IOException) { rejected=id!=hang; }
                    expect(rejected,"reject wrong display, terminated writer and timed out writer");
                    expect(Transport.Set(good,37).Percent==37,"clean writer after a failed child");
                }
                Console.WriteLine("Transport processes passed with synthetic WMI and DDC replies.");
            } finally { Transport.StopReader(); }
        }
    }
}
