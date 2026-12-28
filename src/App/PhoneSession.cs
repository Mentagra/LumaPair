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
    // The QR fragment stays in the browser. Only the six samples and the
    // session header are sent back over the user's trusted local network.
    internal sealed class PhoneSession : IDisposable
    {
        const int Lifetime = 10 * 60 * 1000;
        const int MaxHeader = 8192, MaxBody = 23, ReadBudget = 3500;
        readonly IPAddress local, mask;
        readonly string host, token;
        readonly byte[] page;
        readonly TcpListener listener;
        readonly Timer expiry;
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly List<TcpClient> clients = new List<TcpClient>();
        Func<int[],bool> receive;
        int closed, delivering, connections;
        long intervalStart;

        internal string Url { get { return Active ? "http://" + host + "/#" + token : ""; } }
        internal bool Active { get { return Volatile.Read(ref closed)==0 && clock.ElapsedMilliseconds<Lifetime; } }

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
            if (nic.OperationalStatus!=OperationalStatus.Up) return false;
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

        static Dictionary<IPAddress,IPAddress> Networks()
        {
            var result=new Dictionary<IPAddress,IPAddress>();
            try {
                foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces()) {
                    if (!Lan(nic)) continue;
                    foreach (var ip in nic.GetIPProperties().UnicastAddresses) {
                        if (ip.Address.AddressFamily!=AddressFamily.InterNetwork ||
                            ip.DuplicateAddressDetectionState!=DuplicateAddressDetectionState.Preferred) continue;
                        IPAddress address=ip.Address, subnet=ip.IPv4Mask;
                        if (SameSubnet(address,subnet,address))
                            result[address]=result.ContainsKey(address) ? null : subnet;
                    }
                }
            } catch (NetworkInformationException) { result.Clear(); }
              catch (SocketException) { result.Clear(); }
              catch (NotSupportedException) { result.Clear(); }
            return result;
        }

        internal static IPAddress[] Addresses()
        {
            var addresses=new List<IPAddress>();
            foreach (var item in Networks()) if (item.Value!=null) addresses.Add(item.Key);
            return addresses.ToArray();
        }

        internal PhoneSession(IPAddress address, Func<int[],bool> receive)
        {
            if (receive==null) throw new ArgumentNullException("receive");
            if (address==null || !Networks().TryGetValue(address,out mask) || mask==null)
                throw new ArgumentException("address");
            local=address;
            this.receive=receive;
            using (Stream resource=Assembly.GetExecutingAssembly().GetManifestResourceStream("PhoneMatch.html"))
            using (var buffer=new MemoryStream()) {
                if (resource==null) throw new InvalidDataException();
                resource.CopyTo(buffer);
                page=buffer.ToArray();
            }
            byte[] key=new byte[16];
            using (var rng=RandomNumberGenerator.Create()) rng.GetBytes(key);
            token=BitConverter.ToString(key).Replace("-","").ToLowerInvariant();
            listener=new TcpListener(address,0);
            try {
                listener.ExclusiveAddressUse=true;
                listener.Start(4);
                host=address.ToString()+":"+((IPEndPoint)listener.LocalEndpoint).Port.ToString(CultureInfo.InvariantCulture);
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
            if (remote==null || !SameSubnet(local,mask,remote.Address)) return false;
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
                    TcpClient client=listener.AcceptTcpClient();
                    if (!Admit(client) || !ThreadPool.QueueUserWorkItem(Serve,client)) Release(client);
                }
            } catch (SocketException) { }
              catch (ObjectDisposedException) { }
            finally { Dispose(); }
        }

        int Deliver(int[] values)
        {
            if (Interlocked.CompareExchange(ref delivering,1,0)!=0) return 409;
            try {
                var callback=Volatile.Read(ref receive);
                if (!Active || callback==null) return 409;
                return callback(values) ? 200 : 409;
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
                    int status=Request(stream,host,token,out values);
                    if (!Active) return;
                    IPAddress current;
                    if (!Networks().TryGetValue(local,out current) || !mask.Equals(current)) {
                        Dispose();
                        return;
                    }
                    if (status==200 && values!=null) status=Deliver(values);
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
        internal static int Request(Stream input, string host, string token, out int[] values)
        {
            values=null;
            var budget=Stopwatch.StartNew();
            var bytes=new byte[MaxHeader+MaxBody];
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
            int length;
            int status=Headers(bytes,end-4,host,token,out length);
            if (status!=200) return status;
            if (count>end+length) return 400;
            if (length==0) return 200;
            while (count<end+length) {
                int read=Read(input,bytes,count,end+length-count,budget);
                if (read==0) return 400;
                count+=read;
            }
            int[] rgb=new int[6];
            int pos=end;
            for (int index=0;index<rgb.Length;index++) {
                int start=pos;
                while (pos<count && bytes[pos]>='0' && bytes[pos]<='9') {
                    if (pos-start>=3) return 400;
                    rgb[index]=10*rgb[index]+bytes[pos++]-'0';
                }
                if (pos==start || rgb[index]>255 || (pos-start>1 && bytes[start]=='0')) return 400;
                if (index<5 && (pos>=count || bytes[pos++]!=',')) return 400;
            }
            if (pos!=count) return 400;
            values=rgb;
            return 200;
        }

        static int Headers(byte[] bytes, int size, string host, string token, out int length)
        {
            length=0;
            for (int i=0;i<size;i++)
                if ((bytes[i]<32 && bytes[i]!=10 && bytes[i]!=13) || bytes[i]>126) return 400;
            string[] lines=Encoding.ASCII.GetString(bytes,0,size).Split(new[]{"\r\n"},StringSplitOptions.None);
            if (lines.Length<2 || lines.Length>41) return 400;
            bool post=lines[0]=="POST /measure HTTP/1.1";
            if (!post && lines[0]!="GET / HTTP/1.1") return 404;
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
            if (headers.TryGetValue("Sec-Fetch-Site",out value) && value!="same-origin" && (post || value!="none"))
                return 403;
            if (headers.ContainsKey("Transfer-Encoding") || headers.ContainsKey("Content-Encoding") ||
                headers.ContainsKey("Expect") || headers.ContainsKey("Upgrade") || headers.ContainsKey("Trailer"))
                return 400;
            if (!post) return !headers.TryGetValue("Content-Length",out value) || value=="0" ? 200 : 400;
            if (!headers.TryGetValue("X-LumaPair",out value) || value.Length!=32 || token.Length!=32) return 403;
            int different=0;
            for (int i=0;i<32;i++) different|=value[i]^token[i];
            if (different!=0) return 403;
            if (!headers.TryGetValue("Content-Type",out value)) return 400;
            string[] type=value.Split(';');
            if (!String.Equals(type[0].Trim(),"text/plain",StringComparison.OrdinalIgnoreCase) ||
                type.Length>2 || (type.Length==2 &&
                !String.Equals(type[1].Trim(),"charset=utf-8",StringComparison.OrdinalIgnoreCase))) return 400;
            if (!headers.TryGetValue("Content-Length",out value) || value.Length!=2 ||
                !Int32.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out length) ||
                length<11 || length>MaxBody) return 400;
            return 200;
        }

        static void Reply(Stream stream, int status, byte[] html)
        {
            string reason=status==200 ? "OK" : status==403 ? "Forbidden" :
                status==404 ? "Not Found" : status==409 ? "Conflict" : "Bad Request";
            byte[] body=html ?? Encoding.ASCII.GetBytes(reason);
            string header="HTTP/1.1 "+status.ToString(CultureInfo.InvariantCulture)+" "+reason+"\r\n"+
                "Connection: close\r\nCache-Control: no-store\r\nReferrer-Policy: same-origin\r\n"+
                "X-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\nCross-Origin-Resource-Policy: same-origin\r\n"+
                "Content-Security-Policy: default-src 'none'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'; "+
                "script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src blob:; connect-src 'self'\r\n"+
                "Content-Type: "+(html==null ? "text/plain" : "text/html")+"; charset=utf-8\r\n"+
                "Content-Length: "+body.Length.ToString(CultureInfo.InvariantCulture)+"\r\n\r\n";
            byte[] prefix=Encoding.ASCII.GetBytes(header);
            stream.Write(prefix,0,prefix.Length);
            stream.Write(body,0,body.Length);
        }
    }
}
