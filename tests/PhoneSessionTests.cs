using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace LumaPair
{
    internal static partial class Tests
    {
        // Every fixture uses a memory stream. No listener, adapter enumeration,
        // camera, monitor, network endpoint or real pairing code is required.
        sealed class PhoneInput : MemoryStream
        {
            readonly int chunk;
            internal PhoneInput(string request, int chunk) : base(Encoding.ASCII.GetBytes(request))
            {
                this.chunk=chunk;
            }
            public override int Read(byte[] bytes, int offset, int count)
            {
                return base.Read(bytes,offset,Math.Min(count,chunk));
            }
        }

        internal static void PhoneSessionTests()
        {
            Expect(PhoneSession.RemainingSeconds(0)==600 && PhoneSession.RemainingSeconds(999)==600 &&
                PhoneSession.RemainingSeconds(1000)==599 && PhoneSession.RemainingSeconds(599999)==1 &&
                PhoneSession.RemainingSeconds(600000)==0 && PhoneSession.RemainingSeconds(Int64.MaxValue)==0,
                "QR lifetime starts on PC and rounds up through the final second");
            foreach (SocketError error in new[]{SocketError.ConnectionAborted,SocketError.ConnectionReset,SocketError.TimedOut})
                Expect(PhoneSession.PeerDisconnected(error),"a cancelled camera poll must not close the QR session");
            foreach (SocketError error in new[]{SocketError.NetworkDown,SocketError.NotSocket,SocketError.AccessDenied})
                Expect(!PhoneSession.PeerDisconnected(error),"an unavailable listener must stop");
            int changes=0;
            PhoneSession.Receipt accepted=null;
            int[] readings={148,138,151,164,159,161};
            Func<int[],int,bool> receive=(sample,round)=>{
                changes++;
                return sample!=null;
            };
            Expect(PhoneSession.ReceiveOnce(receive,null,1,ref accepted)==409 && accepted==null,
                "a rejected photo does not consume a round");
            Expect(PhoneSession.ReceiveOnce(receive,readings,1,ref accepted)==200 && accepted.Round==1 && changes==2,
                "retry after a rejected photo");
            Expect(PhoneSession.ReceiveOnce(receive,readings,1,ref accepted)==409 &&
                PhoneSession.ReceiveOnce(receive,new int[6],1,ref accepted)==409 && changes==2,
                "a lost acknowledgement cannot feed the editor twice");
            Expect(PhoneSession.ReceiveOnce(receive,readings,2,ref accepted)==200 && accepted.Round==2 &&
                PhoneSession.ReceiveOnce(receive,readings,1,ref accepted)==409 && changes==3,
                "a new round still rejects a delayed POST");
            const string firstId="0123456789abcdef01234567",otherId="fedcba9876543210fedcba98";
            Expect(PhoneSession.ReceiveOnce(receive,readings,3,ref accepted,firstId)==200 &&
                PhoneSession.ReceiveOnce(receive,readings,3,ref accepted,otherId)==409 &&
                PhoneSession.ReceiveOnce(receive,null,4,ref accepted,otherId)==409 && changes==5,
                "rejected or duplicate attempts cannot replace the accepted pair's receipt");
            foreach (string phase in new[]{"retryref","retrytarget"}) {
                string retry=phase+" 4 22 seq 3 2 0";
                PhoneStageReply(()=>retry,null,600,accepted,null,1);
                PhoneStageReply(()=>retry,retry,600,accepted,firstId);
                PhoneStageReply(()=>retry,null,0,accepted);
            }
            foreach (string stageText in new[]{"retryref 3 22","retrytarget 5 22","retryref 40 22",
                "preview 4 22","confirm 4 22","base 4 0","wait 3 0"})
                PhoneStageReply(()=>stageText,stageText,600,accepted);
            Expect(PhoneSession.ReceiveOnce(receive,readings,4,ref accepted,otherId)==200,
                "another accepted retake supersedes the earlier receipt");
            PhoneStageReply(()=>"retryref 5 20","retryref 5 20",600,accepted,otherId);
            Expect(PhoneSession.ReceiveOnce(receive,readings,5,ref accepted)==200,
                "an older client can still submit a pair");
            PhoneStageReply(()=>"retryref 6 20","retryref 6 20",600,accepted);
            Func<string,string,string,bool> same=(a,m,b) => PhoneSession.SameSubnet(
                IPAddress.Parse(a),IPAddress.Parse(m),IPAddress.Parse(b));
            const string mask="255.255.255.0";
            var address=IPAddress.Parse("192.168.42.8");
            var subnet=IPAddress.Parse(mask);
            var selected=new PhoneSession.Adapter("wifi",address,subnet);
            foreach (bool otherFirst in new[]{true,false}) {
                var addresses=new Dictionary<IPAddress,PhoneSession.Adapter>();
                foreach (bool wifi in new[]{!otherFirst,otherFirst})
                    PhoneSession.RecordAddress(addresses,address,wifi ? subnet : null,wifi ? "wifi" : null,wifi);
                Expect(PhoneSession.CheckAdapter(addresses,selected)==PhoneSession.AdapterState.Changed,
                    "a filtered interface sharing the local IPv4 invalidates the QR session in either order");
            }
            var separate=new Dictionary<IPAddress,PhoneSession.Adapter>();
            PhoneSession.RecordAddress(separate,address,subnet,"wifi",true);
            PhoneSession.RecordAddress(separate,IPAddress.Parse("10.7.7.3"),null,null,false);
            Expect(PhoneSession.CheckAdapter(separate,selected)==PhoneSession.AdapterState.Verified &&
                separate.Values.Count(x=>x!=null)==1,"unrelated virtual adapters are never offered for pairing");
            PhoneSession.RecordAddress(separate,address,IPAddress.Parse("255.255.255.255"),"other",true);
            Expect(PhoneSession.CheckAdapter(separate,selected)==PhoneSession.AdapterState.Changed,
                "an interface with a different mask can still own the listener address");
            var snapshot=new Dictionary<IPAddress,PhoneSession.Adapter> {
                {address,new PhoneSession.Adapter("wifi",IPAddress.Parse(address.ToString()),IPAddress.Parse(mask))}
            };
            Expect(PhoneSession.CheckAdapter(null,selected)==PhoneSession.AdapterState.Unavailable &&
                PhoneSession.CheckAdapter(snapshot,selected)==PhoneSession.AdapterState.Verified,
                "one failed enumeration refuses all data until exact LAN revalidation");
            var replacement=new PhoneSession.Adapter("ethernet",IPAddress.Parse(address.ToString()),IPAddress.Parse(mask));
            snapshot[replacement.Address]=replacement;
            Expect(PhoneSession.CheckAdapter(snapshot,selected)==PhoneSession.AdapterState.Changed,
                "a different adapter with the same IPv4 address and mask cannot inherit the QR session");
            snapshot[address]=null;
            Expect(PhoneSession.CheckAdapter(snapshot,selected)==PhoneSession.AdapterState.Changed,
                "ambiguous interface invalidates pairing");
            snapshot[address]=new PhoneSession.Adapter("wifi",address,IPAddress.Parse("255.255.254.0"));
            Expect(PhoneSession.CheckAdapter(snapshot,selected)==PhoneSession.AdapterState.Changed,
                "changed network mask invalidates pairing");
            snapshot.Clear();
            Expect(PhoneSession.CheckAdapter(snapshot,selected)==PhoneSession.AdapterState.Changed,
                "a missing address invalidates pairing");
            Expect(same("192.168.42.8",mask,"192.168.42.250"),"phone private /24");
            Expect(same("10.0.3.1","255.255.254.0","10.0.2.231"),"phone adjacent private /23");
            Expect(same("172.16.2.1","255.240.0.0","172.31.1.20"),"phone private /12");
            foreach (string ip in new[] {"192.168.42.0","192.168.42.255","192.168.43.5","127.0.0.1",
                "10.0.0.7","169.254.1.1","::1","::ffff:192.168.42.7"})
                Expect(!same("192.168.42.8",mask,ip),"phone reject other subnet or reserved address");
            foreach (string ip in new[] {"172.32.1.20","172.15.1.3","192.0.2.5","127.0.0.1",
                "169.254.1.2","100.64.1.5","0.0.0.0","::1"})
                Expect(!same(ip,mask,ip),"phone reject non-private interface");
            foreach (string net in new[]{"0.0.0.0","255.255.255.254","255.255.255.255","255.0.0.0",
                "255.0.255.0","255.255.255.1"})
                Expect(!same("192.168.42.8",net,"192.168.42.8"),"phone reject invalid or oversized subnet");

            const string host="192.168.42.8:47211";
            string token=new string('a',32);
            string headers="Host: "+host+"\r\n";
            string root="GET / HTTP/1.1\r\n"+headers+"\r\n";
            string stage="GET /stage HTTP/1.1\r\n"+headers+"X-LumaPair: "+token+"\r\n\r\n";
            const string roundHeader="X-LumaPair-Round: 17\r\n";
            string post="POST /measure HTTP/1.1\r\n"+headers+"Origin: http://"+host+"\r\n"+
                "X-LumaPair: "+token+"\r\n"+roundHeader+"Content-Type: text/plain;charset=UTF-8\r\n";
            Func<string,string> frame=body => post+"Content-Length: "+body.Length.ToString(
                CultureInfo.InvariantCulture)+"\r\n\r\n"+body;
            Action<string,int,int,int[],int,bool,int> parseFor=(request,chunk,status,expected,number,isStage,screens)=>{
                using (var input=new PhoneInput(request,chunk)) {
                    int[] sample;
                    int round;
                    bool readStage;
                    string attempt;
                    Expect(PhoneSession.Request(input,host,token,out sample,out round,out readStage,out attempt,screens)==status,
                        "phone HTTP status "+status);
                    Expect(attempt==(expected!=null && request.Contains("X-LumaPair-Attempt: "+firstId+"\r\n") ? firstId : null),
                        "only a valid measurement supplies an attempt ID");
                    Expect(expected==null ? sample==null : sample!=null && sample.SequenceEqual(expected),
                        "phone accepts only the expected channels");
                    Expect(round==number && readStage==isStage,"only valid requests select a stage or measurement round");
                }
            };
            Action<string,int,int,int[],int,bool> parse=(request,chunk,status,expected,number,isStage)=>
                parseFor(request,chunk,status,expected,number,isStage,2);
            Action<string,int,int,int[]> fixture=(request,chunk,status,expected)=>
                parse(request,chunk,status,expected,expected==null ? 0 : 17,false);
            const string bodyText="1,2,3,0,126,255";
            string valid=frame(bodyText);
            const string attemptHeader="X-LumaPair-Attempt: "+firstId+"\r\n";
            string withId=valid.Replace(roundHeader,roundHeader+attemptHeader);
            fixture(withId,1,200,new[]{1,2,3,0,126,255});
            fixture(withId.Substring(0,withId.Length-1),7,400,null);
            fixture(withId.Replace(roundHeader,roundHeader+attemptHeader.ToLowerInvariant()),1,400,null);
            fixture(stage.Replace(headers,headers+attemptHeader),7,400,null);
            fixture(root.Replace(headers,headers+attemptHeader),7,400,null);
            foreach (string bad in new[]{"",firstId+"0",firstId.Substring(1),firstId.ToUpperInvariant(),
                firstId.Substring(1)+"g",firstId.Substring(1)+":",firstId.Substring(1)+"\n"})
                fixture(withId.Replace(firstId,bad),7,400,null);
            string mobileHeaders=headers+"Connection: keep-alive\r\nUser-Agent: Mozilla/5.0 (Linux; Android 14)\r\n"+
                "Accept: */*\r\nPragma: no-cache\r\nCache-Control: no-cache\r\nAccept-Encoding: gzip, deflate\r\n"+
                "Accept-Language: ru-RU,ru;q=0.9,en;q=0.8\r\nReferer: http://"+host+"/\r\n";
            parse(stage.Replace(headers,mobileHeaders),7,200,null,0,true);
            fixture(frame("148,138,151,164,159,161").Replace(headers,mobileHeaders),7,200,readings);
            foreach (int chunk in new[]{1,2,3,7,128,8192}) {
                fixture(root,chunk,200,null);
                parse(stage,chunk,200,null,0,true);
                parse(stage.Replace(headers,headers+"Origin: http://"+host+
                    "\r\nSec-Fetch-Site: same-origin\r\nContent-Length: 0\r\n"),chunk,200,null,0,true);
                fixture(valid,chunk,200,new[]{1,2,3,0,126,255});
                fixture(frame("0,0,0,0,0,0"),chunk,200,new int[6]);
                fixture(frame("255,255,255,255,255,255"),chunk,200,new[]{255,255,255,255,255,255});
            }
            fixture(stage.Replace("X-LumaPair: "+token+"\r\n",""),8192,403,null);
            fixture(stage.Replace(token,new string('b',32)),8192,403,null);
            fixture(stage.Replace(host,"unexpected.test"),8192,403,null);
            fixture(stage.Replace(headers,headers+"Origin: http://unexpected.test\r\n"),8192,403,null);
            foreach (string site in new[]{"none","same-site","cross-site"}) {
                string addition=headers+"Sec-Fetch-Site: "+site+"\r\n";
                fixture(stage.Replace(headers,addition),8192,403,null);
                fixture(valid.Replace(headers,addition),8192,403,null);
            }
            foreach (string header in new[]{"Content-Length: 1","Transfer-Encoding: chunked","Trailer: Content-Length",
                "X-LumaPair-Round: 1","x-lumapair: "+token,"Host: "+host})
                fixture(stage.Replace(headers,headers+header+"\r\n"),1,400,null);
            fixture(stage+bodyText,8192,400,null);
            fixture(stage.Replace("/stage ","/stage?round=1 "),8192,404,null);
            fixture(stage.Replace("GET ","POST "),8192,404,null);
            fixture(valid.Replace(roundHeader,""),8192,400,null);
            fixture(valid.Replace(roundHeader,roundHeader+"x-lumapair-round: 1\r\n"),8192,400,null);
            foreach (string bad in new[]{"","0","01","-1","+1","1.0","1 2","1,2","2147483648","10000000000"})
                fixture(valid.Replace(roundHeader,"X-LumaPair-Round: "+bad+"\r\n"),8192,400,null);
            foreach (int round in new[]{1,Int32.MaxValue})
                parse(valid.Replace(roundHeader,"x-lumapair-round: "+round.ToString(CultureInfo.InvariantCulture)+"\r\n"),
                    1,200,new[]{1,2,3,0,126,255},round,false);
            fixture(valid.Replace(";charset=UTF-8",""),8192,200,new[]{1,2,3,0,126,255});
            fixture(root.Replace(host,"unexpected.test"),8192,403,null);
            fixture(root.Replace("GET / ","GET /?rgb=1 "),8192,404,null);
            fixture(root.Replace("GET / ","GET /measure "),8192,404,null);
            fixture(valid.Replace("POST ","OPTIONS "),8192,404,null);
            fixture(valid.Replace("/measure ","/measure/ "),8192,404,null);
            fixture(valid.Replace("Origin: http://"+host+"\r\n",""),8192,403,null);
            fixture(valid.Replace("http://"+host,"http://unexpected.test"),8192,403,null);
            fixture(valid.Replace("X-LumaPair: "+token+"\r\n",""),8192,403,null);
            fixture(valid.Replace(token,new string('a',31)+"b"),8192,403,null);
            fixture(valid.Replace("Content-Type","Sec-Fetch-Site: cross-site\r\nContent-Type"),8192,403,null);
            fixture(valid.Replace("text/plain","image/png"),8192,400,null);
            fixture(valid.Replace("text/plain","multipart/form-data"),8192,400,null);
            fixture(valid.Replace("text/plain","application/json"),8192,400,null);
            fixture(valid.Replace("charset=UTF-8","charset=utf-16"),8192,400,null);
            fixture(valid.Replace(headers,headers+headers),8192,400,null);
            foreach (string header in new[]{"content-length: 15","x-lumapair: "+token,"Transfer-Encoding: chunked",
                "Expect: 100-continue","Content-Encoding: gzip","Upgrade: websocket"," X: value","Bad Header",
                "Fold: one\ntwo","X: "+new string('x',8200)})
                fixture(valid.Replace(headers,headers+header+"\r\n"),8192,400,null);
            fixture(valid.Substring(0,valid.Length-1),1,400,null);
            fixture(valid+root,8192,400,null);
            fixture(root+"body",8192,400,null);
            fixture(root.Replace(headers,headers+"Content-Length: 1\r\n")+"a",8192,400,null);
            fixture(valid.Replace(headers,headers+String.Concat(Enumerable.Range(0,42).Select(
                i=>"X-"+i.ToString(CultureInfo.InvariantCulture)+": y\r\n"))),8192,400,null);
            foreach (string malformed in new[]{"","1,2,3,4,5","1,2,3,4,5,6,7","1,2,3,,5,66","1,2,3,4,5,-1",
                "+1,2,3,4,5,6","1,2,3,4,5,256","1,2,3,4,5,0.1","1,2,3,4,5,6\0"," 1,2,3,4,5,6",
                "00,1,2,3,4,5","1,2,3,4,5,6\n","1,2,3,4,5,","1,2,3,4,5,0000","1,2,3,4,5,6,",
                "data:image/png;base64,AAA","{\"x\":1,\"y\":2}"})
                fixture(frame(malformed),8192,400,null);

            // A series must contain exactly the configured number of triplets.
            // A preview compares only the reference and the selected monitor.
            const string three="1,2,3,4,5,6,7,8,9";
            foreach (int screens in Enumerable.Range(2,PhoneSession.MaxScreens-1)) {
                parseFor(stage,2,200,null,0,true,screens);
                parseFor(valid,7,200,new[]{1,2,3,0,126,255},17,false,screens);
                foreach (int value in new[]{0,255}) {
                    var series=Enumerable.Repeat(value,3*screens).ToArray();
                    string body=String.Join(",",series.Select(v=>v.ToString(CultureInfo.InvariantCulture)));
                    parseFor(frame(body),1,200,series,17,false,screens);
                    parseFor(frame(body+",1"),8192,400,null,0,false,screens);
                }
            }
            parseFor(frame(three),5,200,Enumerable.Range(1,9).ToArray(),17,false,3);
            parseFor(frame(three),5,400,null,0,false,2);
            parseFor(frame(three),5,400,null,0,false,4);
            foreach (int screens in new[]{Int32.MinValue,1,PhoneSession.MaxScreens+1,Int32.MaxValue})
                parseFor(valid,1,400,null,0,false,screens);
            foreach (string malformed in new[]{"1,2,3,4,5,6,7,8", "1,2,3,4,5,6,7,8,256",
                "1,2,3,4,5,6,7,8,01", "1,2,3,4,5,6,7,,9", "1,2,3,4,5,6,7,8,", three+",1,2,3"})
                parseFor(frame(malformed),3,400,null,0,false,3);
            foreach (string length in new[]{"017","16","18","192"})
                parseFor(frame(three).Replace("Length: 17","Length: "+length),8192,400,null,0,false,3);
            parseFor(frame(three).Replace(token,new string('b',32)),7,403,null,0,false,3);
            PhoneStageReply(()=> "base 1 0 seq 3 2","base 1 0 seq 3 2");
            PhoneStageReply(()=> "base 1 0","base 1 0");
            PhoneStageReply(()=> "preview 2 45","preview 2 45");
            PhoneStageReply(()=> "review 1 0","review 1 0",1);
            PhoneStageReply(()=> "base 1 0",null,0);
            PhoneStageReply(()=> "base 1 0",null,601);
            PhoneStageReply(null,null);
            PhoneStageReply(()=> { throw new InvalidOperationException("private details"); },null);
            foreach (string invalid in new[]{null,"","  ","base\n1 0","base 1 0\r\n","статус",new string('a',65)})
                PhoneStageReply(()=>invalid,null);
        }

        static void PhoneStageReply(Func<string> callback,string expected,int seconds=600,
            PhoneSession.Receipt accepted=null,string attempt=null,int delivering=0)
        {
            using (var output=new MemoryStream()) {
                PhoneSession.StageReply(output,callback,()=>seconds,ref delivering,ref accepted);
                string reply=Encoding.ASCII.GetString(output.ToArray());
                string status=expected==null ? "409 Conflict" : "200 OK";
                string body=expected ?? "Conflict";
                int split=reply.IndexOf("\r\n\r\n",StringComparison.Ordinal);
                Expect(attempt==null ? !reply.Contains("X-LumaPair-Attempt:") :
                    reply.Contains("X-LumaPair-Attempt: "+attempt+"\r\n"),
                    "only an immediate retake names the accepted attempt");
                Expect(expected==null ? !reply.Contains("X-LumaPair-Seconds:") :
                    reply.Contains("X-LumaPair-Seconds: "+seconds.ToString(CultureInfo.InvariantCulture)+"\r\n"),
                    "only successful stage responses carry the remaining QR lifetime");
                Expect(reply.StartsWith("HTTP/1.1 "+status+"\r\n",StringComparison.Ordinal) &&
                    reply.Contains("Content-Type: text/plain; charset=us-ascii\r\n") &&
                    reply.Contains("Cache-Control: no-store\r\n") &&
                    reply.Contains("Content-Length: "+body.Length.ToString(CultureInfo.InvariantCulture)+"\r\n") &&
                    split>0 && reply.Substring(split+4)==body,
                    "stage contains only a short ASCII state or a generic conflict");
            }
        }
    }
}
