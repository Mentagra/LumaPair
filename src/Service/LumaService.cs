using System;
using System.IO.Pipes;
using System.ServiceProcess;
using System.Threading;

namespace LumaPair
{
    internal sealed class LumaService : ServiceBase
    {
        readonly object gate = new object();
        NamedPipeServerStream endpoint;
        volatile bool stopping;
        Thread worker;
        Sensors sensors;

        internal LumaService()
        {
            ServiceName = "LumaPair";
            AutoLog = false;
            CanHandlePowerEvent = true;
            CanHandleSessionChangeEvent = true;
            CanShutdown = true;
        }

        protected override void OnStart(string[] args)
        {
            stopping = false;
            sensors = new Sensors(null,true);
            worker = new Thread(Serve) { Name = "Power policy", IsBackground = true };
            worker.Start();
        }

        protected override bool OnPowerEvent(PowerBroadcastStatus status)
        {
            if (status == PowerBroadcastStatus.ResumeAutomatic || status == PowerBroadcastStatus.ResumeSuspend)
                sensors.RefreshLid();
            return true;
        }

        void Disconnect()
        {
            lock (gate) {
                if (endpoint != null) endpoint.Dispose();
                endpoint = null;
            }
        }

        protected override void OnSessionChange(SessionChangeDescription change)
        {
            if (change.Reason == SessionChangeReason.ConsoleDisconnect ||
                change.Reason == SessionChangeReason.SessionLogoff) Disconnect();
        }

        void Serve()
        {
            while (!stopping) {
                try {
                    using (var pipe = PolicyPipe.Listen(PolicyPipe.Name)) {
                        lock (gate) {
                            if (stopping) return;
                            endpoint = pipe;
                        }
                        pipe.WaitForConnection();
                        var session = new PolicySession();
                        while (!stopping && PolicyPipe.ConsoleClient(pipe)) {
                            var request = PolicyPipe.Read(pipe,15000);
                            if (stopping || !PolicyPipe.ConsoleClient(pipe)) break;
                            var response = session.Decide(request,sensors.Lid,sensors.Supply);
                            PolicyPipe.Send(pipe,response.Pack());
                        }
                    }
                } catch (Exception) {
                    // A disconnected, malformed or unresponsive client loses its
                    // in-memory profile. The next connection starts from scratch.
                    if (!stopping) Thread.Sleep(200);
                } finally { Disconnect(); }
            }
        }

        protected override void OnShutdown() { OnStop(); }
        protected override void OnStop()
        {
            stopping = true;
            Disconnect();
            worker.Join(3000);
            sensors.Dispose();
        }
    }
}
