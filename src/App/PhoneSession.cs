using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace LumaPair
{
    // A temporary endpoint for one comparison, never started by the service.
    // The browser sends the session key in a header, never in the request
    // URL. A measurement carries a round number and one RGB triplet per
    // screen in the initial series or per screen in the preview pair.
    internal sealed class PhoneSession : IDisposable
    {
        const int Lifetime = 10 * 60 * 1000;
        internal const int MaxScreens = 16;
        const int MaxHeader = 8192, ReadBudget = 3500;
        readonly int screens;
        readonly Adapter local;
        readonly string host, token;
        readonly byte[] page;
        readonly TcpListener listener;
        readonly Timer expiry;
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly List<TcpClient> clients = new List<TcpClient>();
        Func<int[],int,bool> receive;
        Func<string> stage;
        int closed, delivering, connections;
        Receipt accepted;
        long intervalStart;

        internal string Url { get { return Active ? "http://" + host + "/#" + token : ""; } }
        internal bool Active { get { return Volatile.Read(ref closed)==0 && clock.ElapsedMilliseconds<Lifetime; } }
        internal int SecondsLeft { get { return Active ? RemainingSeconds(clock.ElapsedMilliseconds) : 0; } }
        internal bool Expired { get { return clock.ElapsedMilliseconds>=Lifetime; } }

        internal static int RemainingSeconds(long elapsed)
        {
            return elapsed>=Lifetime ? 0 : (Lifetime-(int)elapsed+999)/1000;
        }

        static uint Number(IPAddress address)
        {
            byte[] b = address.GetAddressBytes();
            return ((uint)b[0]<<24) | ((uint)b[1]<<16) | ((uint)b[2]<<8) | b[3];
        }

        internal static bool SameSubnet(IPAddress own, IPAddress netmask, IPAddress peer)
        {
            if (own==null || peer==null || netmask==null ||
                own.AddressFamily!=AddressFamily.InterNetwork || peer.AddressFamily!=AddressFamily.InterNetwork ||
                netmask.AddressFamily!=AddressFamily.InterNetwork) return false;
            uint a=Number(own), b=Number(peer), m=Number(netmask), hosts=~m;
            // Only contiguous masks with usable hosts, wholly inside one RFC 1918 block.
            if (m==0 || hosts<3 || (hosts & (hosts+1))!=0 || (a&m)!=(b&m)) return false;
            if (!(((a & 0xff000000)==0x0a000000 && m>=0xff000000) ||
                  ((a & 0xfff00000)==0xac100000 && m>=0xfff00000) ||
                  ((a & 0xffff0000)==0xc0a80000 && m>=0xffff0000))) return false;
            return (a&hosts)!=0 && (a&hosts)!=hosts && (b&hosts)!=0 && (b&hosts)!=hosts;
        }

        static bool Lan(NetworkInterface nic)
        {
            switch (nic.NetworkInterfaceType) {
                case NetworkInterfaceType.Ethernet:
                case NetworkInterfaceType.GigabitEthernet:
                case NetworkInterfaceType.FastEthernetFx:
                case NetworkInterfaceType.FastEthernetT:
                case NetworkInterfaceType.Wireless80211: break;
                default: return false;
            }
            string name=nic.Name+" "+nic.Description;
            foreach (string part in new[] { "virtual", "hyper-v", "vEthernet", "vmware", "VPN", "TAP-Windows",
                "WireGuard", "Wintun", "Tunnel", "Tailscale", "ZeroTier", "Hamachi", "Loopback", "Wi-Fi Direct" })
                if (name.IndexOf(part,StringComparison.OrdinalIgnoreCase)>=0) return false;
            return true;
        }

        // A different adapter can acquire the previous interface's address
        // and mask. Keep the interface ID local to the picker and listener.
        internal sealed class Adapter
        {
            readonly string id;
            internal readonly IPAddress Address,Mask;
            internal Adapter(string id,IPAddress address,IPAddress mask)
            {
                this.id=id; Address=address; Mask=mask;
            }
            public override string ToString() { return Address.ToString(); }
            public override int GetHashCode() { return Address.GetHashCode(); }
            public override bool Equals(object obj)
            {
                var other=obj as Adapter;
                return other!=null && id==other.id && Address.Equals(other.Address) && Mask.Equals(other.Mask);
            }
        }

        internal static void RecordAddress(Dictionary<IPAddress,Adapter> result,IPAddress address,
            IPAddress subnet,string id,bool eligible)
        {
            // The listener binds an address, not a NIC ID. Even a VPN or
            // an adapter with an unusable mask can make that address ambiguous.
            result[address]=result.ContainsKey(address) || !eligible ||
                String.IsNullOrWhiteSpace(id) || !SameSubnet(address,subnet,address)
                ? null : new Adapter(id,address,subnet);
        }

        static Dictionary<IPAddress,Adapter> Networks()
        {
            var result=new Dictionary<IPAddress,Adapter>();
            try {
                foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces()) {
                    if (nic.OperationalStatus!=OperationalStatus.Up) continue;
                    bool lan=Lan(nic);
                    foreach (var ip in nic.GetIPProperties().UnicastAddresses) {
                        if (ip.Address.AddressFamily!=AddressFamily.InterNetwork) continue;
                        bool eligible=lan && ip.DuplicateAddressDetectionState==DuplicateAddressDetectionState.Preferred;
                        RecordAddress(result,ip.Address,eligible ? ip.IPv4Mask : null,eligible ? nic.Id : null,eligible);
                    }
                }
            } catch (NetworkInformationException) { return null; }
              catch (SocketException) { return null; }
              catch (NotSupportedException) { return null; }
            return result;
        }

        internal static Adapter[] Addresses()
        {
            var addresses=new List<Adapter>();
            var networks=Networks();
            if (networks!=null)
                foreach (var adapter in networks.Values) if (adapter!=null) addresses.Add(adapter);
            return addresses.ToArray();
        }

        internal enum AdapterState { Unavailable, Changed, Verified }

        internal static AdapterState CheckAdapter(Dictionary<IPAddress,Adapter> snapshot,Adapter selected)
        {
            if (snapshot==null) return AdapterState.Unavailable;
            Adapter current;
            return selected!=null && snapshot.TryGetValue(selected.Address,out current) && selected.Equals(current)
                ? AdapterState.Verified : AdapterState.Changed;
        }

        internal PhoneSession(Adapter address, Func<int[],int,bool> receive, Func<string> stage, int screens=2)
        {
            if (screens<2 || screens>MaxScreens) throw new ArgumentOutOfRangeException("screens");
            this.screens=screens;
            if (receive==null) throw new ArgumentNullException("receive");
            if (stage==null) throw new ArgumentNullException("stage");
            if (CheckAdapter(Networks(),address)!=AdapterState.Verified)
                throw new ArgumentException("address");
            local=address;
            this.receive=receive;
            this.stage=stage;
            using (Stream resource=Assembly.GetExecutingAssembly().GetManifestResourceStream("PhoneMatch.html"))
            using (var buffer=new MemoryStream()) {
                if (resource==null) throw new InvalidDataException();
                resource.CopyTo(buffer);
                page=buffer.ToArray();
            }
            byte[] key=new byte[16];
            using (var rng=RandomNumberGenerator.Create()) rng.GetBytes(key);
            token=BitConverter.ToString(key).Replace("-","").ToLowerInvariant();
            listener=new TcpListener(local.Address,0);
            try {
                listener.ExclusiveAddressUse=true;
                listener.Start(4);
                host=local.Address.ToString()+":"+((IPEndPoint)listener.LocalEndpoint).Port.ToString(CultureInfo.InvariantCulture);
                expiry=new Timer(delegate { Dispose(); },null,Lifetime,Timeout.Infinite);
                new Thread(Listen) { IsBackground=true, Name="LumaPair RGB" }.Start();
            } catch {
                Dispose();
                throw;
            }
        }

        // The acceptor never waits for the UI. Bound concurrent connections
        // (including browser preconnects) and admissions per ten-second window.
        bool Admit(TcpClient client)
        {
            var remote=client.Client.RemoteEndPoint as IPEndPoint;
            if (remote==null || !SameSubnet(local.Address,local.Mask,remote.Address)) return false;
            long now=clock.ElapsedMilliseconds;
            if (now-intervalStart>=10000) { intervalStart=now; connections=0; }
            if (connections>=32) return false;
            ++connections;
            lock (clients) {
                if (!Active || clients.Count>=3) return false;
                clients.Add(client);
                return true;
            }
        }

        void Listen()
        {
            try {
                while (Active) {
                    TcpClient client;
                    try { client=listener.AcceptTcpClient(); }
                    catch (SocketException error) {
                        // A browser can cancel a pending preconnect or poll when
                        // Android opens the camera. Keep the listener alive.
                        if (!PeerDisconnected(error.SocketErrorCode)) break;
                        continue;
                    }
                    try {
                        if (Admit(client) && ThreadPool.QueueUserWorkItem(Serve,client)) continue;
                    } catch (SocketException) {
                        // The accepted peer can disappear before RemoteEndPoint.
                    }
                    Release(client);
                }
            } catch (ObjectDisposedException) { }
              catch (InvalidOperationException) { } // Stop raced with Accept.
            finally { Dispose(); }
        }

        internal static bool PeerDisconnected(SocketError error)
        {
            return error==SocketError.ConnectionAborted || error==SocketError.ConnectionReset ||
                error==SocketError.TimedOut;
        }

        // Publish the round and its optional correlation ID together. Neither
        // an old response nor a different browser can identify its own pair
        // just from the round number. Never retain or echo the RGB values.
        internal sealed class Receipt
        {
            internal readonly int Round;
            readonly string attempt;
            internal Receipt(int round,string attempt) { Round=round; this.attempt=attempt; }
            internal string ForRetry(string state)
            {
                if (state==null || attempt==null || Round==Int32.MaxValue) return null;
                string next=(Round+1).ToString(CultureInfo.InvariantCulture)+" ";
                return state.StartsWith("retryref "+next,StringComparison.Ordinal) ||
                    state.StartsWith("retrytarget "+next,StringComparison.Ordinal) ? attempt : null;
            }
        }

        // Called under the single-delivery gate. The browser may retry when
        // its POST succeeded but the response was lost. A stale round must
        // never reach the editor twice. The phone reconciles via /stage.
        internal static int ReceiveOnce(Func<int[],int,bool> callback,int[] values,int round,ref Receipt accepted,
            string attempt=null)
        {
            if (round<=(accepted==null ? 0 : accepted.Round) || !callback(values,round)) return 409;
            Volatile.Write(ref accepted,new Receipt(round,attempt));
            return 200;
        }

        int Deliver(int[] values, int round,string attempt)
        {
            if (Interlocked.CompareExchange(ref delivering,1,0)!=0) return 409;
            try {
                var callback=Volatile.Read(ref receive);
                if (!Active || callback==null) return 409;
                // The dispatcher checks the round and receives the readings
                // together so a delayed request cannot cross a preview change.
                return ReceiveOnce(callback,values,round,ref accepted,attempt);
            } catch (Exception) { return 409; }
            finally { Volatile.Write(ref delivering,0); }
        }

        void Serve(object state)
        {
            var client=(TcpClient)state;
            try {
                client.SendTimeout=2000;
                using (NetworkStream stream=client.GetStream()) {
                    int[] values;
                    int round;
                    bool readStage;
                    string attempt;
                    int status=Request(stream,host,token,out values,out round,out readStage,out attempt,screens);
                    if (!Active) return;
                    var adapter=CheckAdapter(Networks(),local);
                    if (adapter==AdapterState.Changed) { Dispose(); return; }
                    if (adapter==AdapterState.Unavailable) {
                        // Fail this request closed on a transient Windows adapter
                        // enumeration error. Every retry revalidates the subnet.
                        if (status==200) Reply(stream,503,null);
                        return;
                    }
                    if (status!=200) { Reply(stream,status,null); return; }
                    if (readStage) {
                        StageReply(stream,Volatile.Read(ref stage),()=>SecondsLeft,ref delivering,ref accepted);
                        return;
                    }
                    if (values!=null) status=Deliver(values,round,attempt);
                    if (Active) Reply(stream,status,values==null && status==200 ? page : null);
                }
            } catch (IOException) { }
              catch (SocketException) { }
              catch (InvalidOperationException) { }
            finally { Release(client); }
        }

        void Release(TcpClient client)
        {
            lock (clients) clients.Remove(client);
            client.Close();
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref closed,1)!=0) return;
            Interlocked.Exchange(ref receive,null);
            Interlocked.Exchange(ref stage,null);
            if (expiry!=null) expiry.Dispose();
            listener.Stop();
            // A delivery may be awaiting Dispatcher.Invoke. Never join it here.
            TcpClient[] open;
            lock (clients) open=clients.ToArray();
            foreach (var client in open) client.Close();
        }

        static int Read(Stream input, byte[] bytes, int offset, int count, Stopwatch budget)
        {
            long left=ReadBudget-budget.ElapsedMilliseconds;
            if (left<=0) return 0;
            if (input.CanTimeout) input.ReadTimeout=(int)left;
            return input.Read(bytes,offset,count);
        }

        // One request per connection. No decoder for multipart data, file
        // uploads, URLs, compression, chunked messages or persistent requests.
        internal static int Request(Stream input, string host, string token, out int[] values,
            out int round, out bool readStage, out string attempt, int screens=2)
        {
            attempt=null;
            values=null;
            round=0;
            readStage=false;
            if (screens<2 || screens>MaxScreens) return 400;
            var budget=Stopwatch.StartNew();
            int maxBody=3*screens*4-1; // Three decimal digits and one separator per channel.
            var bytes=new byte[MaxHeader+maxBody];
            int count=0, end=0;
            while (end==0) {
                if (count==MaxHeader) return 400;
                int start=count;
                int read=Read(input,bytes,count,MaxHeader-count,budget);
                if (read==0) return 400;
                count+=read;
                for (int i=Math.Max(3,start);i<count;i++) {
                    if (bytes[i-3]==13 && bytes[i-2]==10 && bytes[i-1]==13 && bytes[i]==10) {
                        end=i+1;
                        break;
                    }
                }
            }
            int length, number;
            bool stageRequest;
            string id;
            int status=Headers(bytes,end-4,host,token,maxBody,out length,out number,out stageRequest,out id);
            if (status!=200) return status;
            if (count>end+length) return 400;
            if (length==0) {
                readStage=stageRequest;
                return 200;
            }
            while (count<end+length) {
                int read=Read(input,bytes,count,end+length-count,budget);
                if (read==0) return 400;
                count+=read;
            }
            // Short numbers make the byte lengths of a pair and a series
            // overlap. Count fields, then validate all channels before delivery.
            // The editor binds the exact shape to the current round.
            int channels=1;
            for (int i=end;i<count;i++) if (bytes[i]==',') ++channels;
            if (channels!=6 && channels!=3*screens) return 400;
            int[] rgb=new int[channels];
            int pos=end;
            for (int index=0;index<rgb.Length;index++) {
                int start=pos;
                while (pos<count && bytes[pos]>='0' && bytes[pos]<='9') {
                    if (pos-start>=3) return 400;
                    rgb[index]=10*rgb[index]+bytes[pos++]-'0';
                }
                if (pos==start || rgb[index]>255 || (pos-start>1 && bytes[start]=='0')) return 400;
                if (index<channels-1 && (pos>=count || bytes[pos++]!=',')) return 400;
            }
            if (pos!=count) return 400;
            values=rgb;
            round=number;
            attempt=id;
            return 200;
        }

        static int Headers(byte[] bytes, int size, string host, string token, int maxBody, out int length,
            out int round, out bool readStage,out string attempt)
        {
            attempt=null;
            length=0;
            round=0;
            readStage=false;
            for (int i=0;i<size;i++)
                if ((bytes[i]<32 && bytes[i]!=10 && bytes[i]!=13) || bytes[i]>126) return 400;
            string[] lines=Encoding.ASCII.GetString(bytes,0,size).Split(new[]{"\r\n"},StringSplitOptions.None);
            if (lines.Length<2 || lines.Length>41) return 400;
            bool post=lines[0]=="POST /measure HTTP/1.1";
            readStage=lines[0]=="GET /stage HTTP/1.1";
            bool paired=post || readStage;
            if (!paired && lines[0]!="GET / HTTP/1.1") return 404;
            var headers=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            for (int i=1;i<lines.Length;i++) {
                string line=lines[i];
                int colon=line.IndexOf(':');
                if (colon<=0 || line.IndexOf('\n')>=0 || line.IndexOf('\r')>=0) return 400;
                string name=line.Substring(0,colon);
                foreach (char c in name) if (!Char.IsLetterOrDigit(c) && c!='-') return 400;
                if (headers.ContainsKey(name)) return 400;
                headers.Add(name,line.Substring(colon+1).Trim());
            }
            string value;
            if (!headers.TryGetValue("Host",out value) || value!=host) return 403;
            if (headers.TryGetValue("Origin",out value) ? value!="http://"+host : post) return 403;
            if (headers.TryGetValue("Sec-Fetch-Site",out value) && value!="same-origin" && (paired || value!="none"))
                return 403;
            if (headers.ContainsKey("Transfer-Encoding") || headers.ContainsKey("Content-Encoding") ||
                headers.ContainsKey("Expect") || headers.ContainsKey("Upgrade") || headers.ContainsKey("Trailer"))
                return 400;
            if (paired) {
                if (!headers.TryGetValue("X-LumaPair",out value) || value.Length!=32 || token.Length!=32) return 403;
                int different=0;
                for (int i=0;i<32;i++) different|=value[i]^token[i];
                if (different!=0) return 403;
            }
            if (headers.TryGetValue("X-LumaPair-Attempt",out attempt)) {
                if (!post || attempt.Length!=24) return 400;
                foreach (char c in attempt)
                    if (!(c>='0' && c<='9') && !(c>='a' && c<='f')) return 400;
            }
            if (!post) {
                if (headers.ContainsKey("X-LumaPair-Round")) return 400;
                return !headers.TryGetValue("Content-Length",out value) || value=="0" ? 200 : 400;
            }
            if (!headers.TryGetValue("X-LumaPair-Round",out value) || value.Length==0 ||
                value.Length>10 || value[0]=='0' ||
                !Int32.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out round) || round<=0)
                return 400;
            if (!headers.TryGetValue("Content-Type",out value)) return 400;
            string[] type=value.Split(';');
            if (!String.Equals(type[0].Trim(),"text/plain",StringComparison.OrdinalIgnoreCase) ||
                type.Length>2 || (type.Length==2 &&
                !String.Equals(type[1].Trim(),"charset=utf-8",StringComparison.OrdinalIgnoreCase))) return 400;
            if (!headers.TryGetValue("Content-Length",out value) || value.Length<2 || value.Length>3 || value[0]=='0' ||
                !Int32.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out length) ||
                length<11 || length>maxBody) return 400;
            return 200;
        }

        // Never return the page or a dispatcher exception as a stage.
        internal static void StageReply(Stream stream, Func<string> callback, Func<int> secondsLeft,
            ref int delivering,ref Receipt accepted)
        {
            string state=null;
            try { if (callback!=null) state=callback(); }
            catch (Exception) { }
            if (String.IsNullOrWhiteSpace(state) || state.Length>64) state=null;
            if (state!=null) foreach (char c in state)
                if (c<' ' || c>'~') { state=null; break; }
            int seconds=secondsLeft();
            if (seconds<=0 || seconds>Lifetime/1000) state=null;
            // The dispatcher may already show the retake while the POST
            // worker is publishing its receipt. Let the next poll reconcile.
            if (Volatile.Read(ref delivering)!=0) state=null;
            var receipt=Volatile.Read(ref accepted);
            Reply(stream,state==null ? 409 : 200,null,state,seconds,receipt==null ? null : receipt.ForRetry(state));
        }

        static void Reply(Stream stream, int status, byte[] html, string state=null,int seconds=0,string attempt=null)
        {
            string reason=status==200 ? "OK" : status==403 ? "Forbidden" :
                status==404 ? "Not Found" : status==409 ? "Conflict" :
                status==503 ? "Service Unavailable" : "Bad Request";
            byte[] body=html ?? Encoding.ASCII.GetBytes(state ?? reason);
            string header="HTTP/1.1 "+status.ToString(CultureInfo.InvariantCulture)+" "+reason+"\r\n"+
                (state==null ? "" : "X-LumaPair-Seconds: "+seconds.ToString(CultureInfo.InvariantCulture)+"\r\n")+
                (attempt==null ? "" : "X-LumaPair-Attempt: "+attempt+"\r\n")+
                "Connection: close\r\nCache-Control: no-store\r\nReferrer-Policy: same-origin\r\n"+
                "X-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\nCross-Origin-Resource-Policy: same-origin\r\n"+
                "Content-Security-Policy: default-src 'none'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'; "+
                "script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src blob:; connect-src 'self'\r\n"+
                "Content-Type: "+(html==null ? "text/plain; charset=us-ascii" : "text/html; charset=utf-8")+"\r\n"+
                "Content-Length: "+body.Length.ToString(CultureInfo.InvariantCulture)+"\r\n\r\n";
            byte[] prefix=Encoding.ASCII.GetBytes(header);
            stream.Write(prefix,0,prefix.Length);
            stream.Write(body,0,body.Length);
        }
    }
}
