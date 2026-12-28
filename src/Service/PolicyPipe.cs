using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace LumaPair
{
    internal static class PolicyPipe
    {
        internal const string Name = "LumaPair.Policy.1";
        internal const int MaxBytes = 65536;

        internal static NamedPipeServerStream Listen(string name)
        {
            var acl = new PipeSecurity();
            acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
                PipeAccessRights.FullControl, AccessControlType.Deny));
            acl.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User,
                PipeAccessRights.FullControl, AccessControlType.Allow));
            acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null),
                PipeAccessRights.ReadWrite, AccessControlType.Allow));
            return new NamedPipeServerStream(name,PipeDirection.InOut,1,PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous,4096,4096,acl);
        }

        internal static NamedPipeClientStream Open(string name)
        {
            return new NamedPipeClientStream(".", name, PipeAccessRights.ReadWrite,
                PipeOptions.Asynchronous,TokenImpersonationLevel.Identification,HandleInheritability.None);
        }

        static byte[] ReadBytes(PipeStream stream, int count, int timeout)
        {
            var bytes = new byte[count];
            var clock = Stopwatch.StartNew();
            for (int offset = 0; offset < count;) {
                var read = stream.ReadAsync(bytes,offset,count-offset);
                if (!read.Wait(Math.Max(0,timeout-(int)clock.ElapsedMilliseconds))) throw new TimeoutException();
                if (read.Result == 0) throw new EndOfStreamException();
                offset += read.Result;
            }
            return bytes;
        }

        internal static byte[] Read(PipeStream stream, int timeout)
        {
            int length = BitConverter.ToInt32(ReadBytes(stream,4,timeout),0);
            if (length < 1 || length > MaxBytes) throw new InvalidDataException();
            return ReadBytes(stream,length,timeout);
        }

        internal static void Send(PipeStream stream, byte[] data)
        {
            if (data.Length < 1 || data.Length > MaxBytes) throw new InvalidDataException();
            var bytes = new byte[data.Length + 4];
            BitConverter.GetBytes(data.Length).CopyTo(bytes,0);
            data.CopyTo(bytes,4);
            if (!stream.WriteAsync(bytes,0,bytes.Length).Wait(750)) throw new TimeoutException();
        }

        [DllImport("kernel32.dll")] static extern bool GetNamedPipeClientSessionId(SafePipeHandle pipe, out uint session);
        [DllImport("kernel32.dll")] static extern uint WTSGetActiveConsoleSessionId();
        [DllImport("kernel32.dll")] static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint pid);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr OpenSCManager(string host, string database, int access);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr OpenService(IntPtr scm, string name, int access);
        [DllImport("advapi32.dll")] static extern bool QueryServiceStatusEx(IntPtr service,int level,
            [Out] uint[] data,int size,out int needed);
        [DllImport("advapi32.dll")] static extern bool CloseServiceHandle(IntPtr handle);

        internal static bool ConsoleClient(NamedPipeServerStream pipe)
        {
            uint session;
            return GetNamedPipeClientSessionId(pipe.SafePipeHandle,out session) && session != 0 &&
                session != UInt32.MaxValue && session == WTSGetActiveConsoleSessionId();
        }

        // Check the owner of the connected endpoint before sending any profile data.
        internal static bool TrustedServer(NamedPipeClientStream pipe)
        {
            uint pid;
            if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle,out pid) || pid == 0) return false;
            IntPtr scm = OpenSCManager(null,null,1); // SC_MANAGER_CONNECT
            if (scm == IntPtr.Zero) return false;
            try {
                IntPtr service = OpenService(scm,"LumaPair",4); // SERVICE_QUERY_STATUS
                if (service == IntPtr.Zero) return false;
                try {
                    var status = new uint[9]; // SERVICE_STATUS_PROCESS
                    int size;
                    return QueryServiceStatusEx(service,0,status,36,out size) && status[1] == 4 && status[7] == pid;
                } finally { CloseServiceHandle(service); }
            } finally { CloseServiceHandle(scm); }
        }
    }

    internal sealed class PolicyClient : IDisposable
    {
        internal static bool Installed
        {
            get {
                try {
                    return Object.Equals(Registry.GetValue(@"HKEY_LOCAL_MACHINE\Software\LumaPair","ServiceMode",null),1)
                        && String.Equals(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'),
                            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"LumaPair"),
                            StringComparison.OrdinalIgnoreCase);
                } catch { return false; }
            }
        }
        NamedPipeClientStream pipe;
        Config sent;
        long retryAt;

        internal bool Apply(Config c, State s, long now)
        {
            if (!s.Online) { Dispose(); return false; }
            if (now < retryAt) return false;
            try {
                if (pipe == null) {
                    pipe = PolicyPipe.Open(PolicyPipe.Name);
                    pipe.Connect(150);
                    if (!PolicyPipe.TrustedServer(pipe)) throw new IOException();
                }
                PolicyPipe.Send(pipe,PolicySession.Request(sent == c ? null : c,s));
                var result = Policy.Unpack(PolicyPipe.Read(pipe,750));
                sent = c;
                s.Lid = result.Lid;
                s.Supply = result.Supply;
                s.Decision = result;
                return true;
            } catch (Exception) {
                // The same engine stays in charge of DDC and restoration throughout.
                Dispose();
                retryAt = now + 4000;
                return false;
            }
        }

        public void Dispose()
        {
            if (pipe != null) pipe.Dispose();
            pipe = null;
            sent = null;
        }
    }
}
