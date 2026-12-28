using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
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
            Func<string,string,string,bool> same=(a,m,b) => PhoneSession.SameSubnet(
                IPAddress.Parse(a),IPAddress.Parse(m),IPAddress.Parse(b));
            const string mask="255.255.255.0";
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
            string post="POST /measure HTTP/1.1\r\n"+headers+"Origin: http://"+host+"\r\n"+
                "X-LumaPair: "+token+"\r\nContent-Type: text/plain;charset=UTF-8\r\n";
            Func<string,string> frame=body => post+"Content-Length: "+body.Length.ToString(
                CultureInfo.InvariantCulture)+"\r\n\r\n"+body;
            Action<string,int,int,int[]> fixture=(request,chunk,status,expected)=>{
                using (var input=new PhoneInput(request,chunk)) {
                    int[] sample;
                    Expect(PhoneSession.Request(input,host,token,out sample)==status,"phone HTTP status "+status);
                    Expect(expected==null ? sample==null : sample!=null && sample.SequenceEqual(expected),
                        "phone accepts only the expected channels");
                }
            };
            const string bodyText="1,2,3,0,126,255";
            string valid=frame(bodyText);
            foreach (int chunk in new[]{1,2,3,7,128,8192}) {
                fixture(root,chunk,200,null);
                fixture(valid,chunk,200,new[]{1,2,3,0,126,255});
                fixture(frame("0,0,0,0,0,0"),chunk,200,new int[6]);
                fixture(frame("255,255,255,255,255,255"),chunk,200,new[]{255,255,255,255,255,255});
            }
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
        }
    }
}
