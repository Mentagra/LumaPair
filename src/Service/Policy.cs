using System;
using System.Collections.Generic;
using System.IO;

namespace LumaPair
{
    // Each connection belongs to one interactive session. Only an immutable
    // configuration revision crosses the pipe, never registry paths or commands.
    internal sealed class Policy
    {
        internal bool Blank, Hold;
        internal int Cap, Lid, Supply;

        internal static Policy Evaluate(Config c, State s)
        {
            return new Policy { Blank = Rules.Sleeping(c,s), Hold = Rules.KeepAwake(c,s),
                Cap = Rules.Cap(c,s), Lid = s.Lid, Supply = s.Supply };
        }

        internal byte[] Pack()
        {
            return new byte[] { (byte)(Blank ? 1 : 0), (byte)(Hold ? 1 : 0),
                (byte)Cap, (byte)(Lid + 1), (byte)(Supply + 1) };
        }

        internal static Policy Unpack(byte[] message)
        {
            if (message.Length != 5 || message[0] > 1 || message[1] > 1 ||
                message[2] > 100 || message[2] < 1 || message[3] > 2 || message[4] > 2)
                throw new InvalidDataException();
            return new Policy { Blank = message[0] == 1, Hold = message[1] == 1,
                Cap = message[2], Lid = message[3] - 1, Supply = message[4] - 1 };
        }
    }

    internal sealed class PolicySession
    {
        internal Config Profile { get; private set; }

        static void WriteValue(BinaryWriter w, object value)
        {
            if (value is int) { w.Write((byte)1); w.Write((int)value); }
            else if (value is long) { w.Write((byte)2); w.Write((long)value); }
            else if (value is string) { w.Write((byte)3); w.Write((string)value); }
            else {
                var values = (string[])value;
                w.Write((byte)4);
                w.Write(values.Length);
                foreach (var item in values) w.Write(item);
            }
        }

        static object ReadValue(BinaryReader r)
        {
            switch (r.ReadByte()) {
                case 1: return r.ReadInt32();
                case 2: return r.ReadInt64();
                case 3: return r.ReadString();
                case 4:
                    int count = r.ReadInt32();
                    if (count < 0 || count > 512) throw new InvalidDataException();
                    var values = new string[count];
                    for (int i = 0; i < count; ++i) values[i] = r.ReadString();
                    return values;
                default: throw new InvalidDataException();
            }
        }

        internal static byte[] Request(Config revision, State s)
        {
            using (var buffer = new MemoryStream())
            using (var w = new BinaryWriter(buffer)) {
                w.Write(s.Locked);
                w.Write(s.Conflict);
                w.Write(s.Lid);
                w.Write(s.Supply);
                w.Write(s.IdleSeconds);
                w.Write(s.Hour);
                w.Write(s.UtcTicks);
                if (revision != null)
                    Prefs.Encode(revision, (key, value) => {
                        // Presentation is reflected in the idle sample. Per-application
                        // and per-display brightness rules never leave the agent.
                        if (Array.IndexOf(ProfileFile.AutomationFields,key) >= 0) return;
                        w.Write(key); WriteValue(w, value);
                    });
                return buffer.ToArray();
            }
        }

        internal Policy Decide(byte[] request, int lid, int supply)
        {
            using (var r = new BinaryReader(new MemoryStream(request))) {
                var s = new State { Local = true, Locked = r.ReadBoolean(), Conflict = r.ReadBoolean(),
                    Lid = r.ReadInt32(), Supply = r.ReadInt32(), IdleSeconds = r.ReadInt32(),
                    Hour = r.ReadInt32(), UtcTicks = r.ReadInt64() };
                // A session may not yet have received its initial lid callback.
                // Preserve a newer desktop event during a hardware transition.
                if (s.Lid < 0) s.Lid = lid;
                if (supply >= 0) s.Supply = supply;
                if (r.BaseStream.Position < request.Length) {
                    var fields = new Dictionary<string,object>(StringComparer.Ordinal);
                    while (r.BaseStream.Position < request.Length) {
                        string key = r.ReadString();
                        if (key.Length > 64 || fields.Count >= 64) throw new InvalidDataException();
                        fields.Add(key,ReadValue(r));
                    }
                    // Older agents can reconnect while an MSI upgrade replaces the service.
                    if (!fields.ContainsKey("PowerRules")) fields.Add("PowerRules",new string[0]);
                    if (!fields.ContainsKey("Calibration")) fields.Add("Calibration",new string[0]);
                    if (!fields.ContainsKey("SyncCandidates")) fields.Add("SyncCandidates",new string[0]);
                    foreach (string key in ProfileFile.AutomationFields) fields[key]=null;
                    // Timed resumes are applied in the tray process, the single writer of HKCU.
                    Profile = Prefs.Decode(key => fields[key], 0);
                }
                if (Profile == null) throw new InvalidDataException();
                return Policy.Evaluate(Profile,s);
            }
        }
    }
}
