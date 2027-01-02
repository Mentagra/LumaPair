using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace LumaPair
{
    // A flat, versioned JSON object. Only the portable subset of Prefs is accepted.
    // No arbitrary registry paths, object graphs, executable commands or type metadata.
    internal static class ProfileFile
    {
        internal const int Limit = 256 * 1024;
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false,true);
        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        static readonly string[] Local = {
            "Enabled","PauseEnd","TimerEnd","TimerCap","TimerMinutes","LidCandidates","SyncCandidates","Restore","AutoStart"
        };
        internal static readonly string[] AutomationFields = {
            "Programs", "Ranges", "Workspaces", "Weekly", "FadeMs", "FollowRules"
        };
        static readonly string[] Optional = new[] { "PowerRules", "Calibration" }.Concat(AutomationFields).ToArray();

        static Dictionary<string,object> Fields(Config c)
        {
            var values = new Dictionary<string,object>(StringComparer.Ordinal);
            values.Add("LumaPair",1);
            Prefs.Encode(c,(key,value) => { if (!Local.Contains(key)) values.Add(key,value); });
            return values;
        }

        static string Quote(string value)
        {
            var text = new StringBuilder("\"");
            foreach (char ch in value) {
                if (ch == '\\' || ch == '"') text.Append('\\').Append(ch);
                else if (ch < 32) text.Append("\\u").Append(((int)ch).ToString("X4",Invariant));
                else text.Append(ch);
            }
            return text.Append('"').ToString();
        }

        internal static byte[] Encode(Config c)
        {
            var rows = new List<string>();
            foreach (var pair in Fields(c)) {
                object value = pair.Value;
                string json;
                if (value is string[]) json = "[" + String.Join(", ",((string[])value).Select(Quote)) + "]";
                else if (value is string) json = Quote((string)value);
                else if (value is int) json = ((int)value).ToString(Invariant);
                else throw new InvalidDataException();
                rows.Add("  " + Quote(pair.Key) + ": " + json);
            }
            byte[] bytes = Utf8.GetBytes("{\n" + String.Join(",\n",rows) + "\n}\n");
            // Do not overwrite a good backup with an oversized or unreadable one.
            Decode(bytes,c);
            return bytes;
        }

        internal static void KeepSession(Config next, Config current)
        {
            next.Enabled = current.Enabled;
            next.PauseEnd = current.PauseEnd;
            next.TimerEnd = current.TimerEnd;
            next.TimerCap = current.TimerCap;
            next.TimerMinutes = current.TimerMinutes;
            next.PresentationEnd = current.PresentationEnd;
        }

        // Flush only an outstanding local edit. The store keeps the per-value
        // undo stack live through publication. Never replay a whole profile
        // over another session's changes after a failed write or publication.
        internal static void Commit(Config pending, Config next, Action<Config,Action> store, Action publish)
        {
            if (pending!=null) store(pending,null);
            store(next,publish);
        }

        internal static Config Decode(byte[] bytes, Config current)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > Limit) throw new InvalidDataException();
            var schema = Fields(new Config());
            var input = new Reader(Utf8.GetString(bytes)).Read(schema);
            foreach (string key in schema.Keys)
                if (!input.ContainsKey(key) && !Optional.Contains(key)) throw new InvalidDataException();

            // A present, empty migration marker prevents legacy lid defaults from
            // overriding an intentional opt-out on a newly imported profile.
            var next = Prefs.Decode(key => key == "LidCandidates" ? new string[0] :
                input.ContainsKey(key) ? input[key] : null);
            var canonical = Fields(next);
            foreach (var pair in input) {
                object stored = canonical[pair.Key];
                // Prefs normally repairs broken data. Imports must reject rather
                // than silently clamp values, discard unknown IDs or reset keys.
                if (stored is string[] ? !((string[])stored).SequenceEqual((string[])pair.Value) :
                    !Object.Equals(stored,pair.Value)) throw new InvalidDataException();
            }
            KeepSession(next,current);
            ValidateServiceSize(next);
            return next;
        }

        internal static void ValidateServiceSize(Config next)
        {
            // The service reads a bounded binary message, which can overflow
            // even when the JSON file itself is below the file size limit.
            if (next.Known.Count>512 || PolicySession.Request(next,new State()).Length>PolicyPipe.MaxBytes)
                throw new InvalidDataException();
        }

        internal static Config Load(string path, Config current)
        {
            using (var input = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                if (input.Length <= 0 || input.Length > Limit) throw new InvalidDataException();
                using (var reader = new BinaryReader(input))
                    return Decode(reader.ReadBytes((int)input.Length),current);
            }
        }

        internal static void Save(string path, Config c)
        {
            Save(path,c,(file,bytes)=>file.Write(bytes,0,bytes.Length));
        }

        internal static void Save(string path, Config c, Action<Stream,byte[]> write)
        {
            if (!String.Equals(Path.GetExtension(path),".json",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException();
            byte[] bytes = Encode(c);
            path = Path.GetFullPath(path);
            string temp = Path.Combine(Path.GetDirectoryName(path),Path.GetRandomFileName());
            bool created = false;
            try {
                using (var file = new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    created = true;
                    write(file,bytes);
                    if (file.Length!=bytes.Length) throw new IOException();
                    file.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temp,path,null);
                else File.Move(temp,path);
                created = false;
            } finally {
                if (created) File.Delete(temp);
            }
        }

        // No recursion. Every value's type comes from the application schema.
        sealed class Reader
        {
            readonly string json;
            int pos;
            internal Reader(string text)
            {
                json = text;
                if (text.Length > 0 && text[0] == '\uFEFF') ++pos;
            }

            void Space()
            {
                while (pos < json.Length && " \r\n\t".IndexOf(json[pos]) >= 0) ++pos;
            }

            bool Take(char expected)
            {
                Space();
                if (pos >= json.Length || json[pos] != expected) return false;
                ++pos;
                return true;
            }

            void Require(char expected)
            {
                if (!Take(expected)) throw new InvalidDataException();
            }

            string Text()
            {
                Require('"');
                var value = new StringBuilder();
                while (pos < json.Length && value.Length <= 2048) {
                    char ch = json[pos++];
                    if (ch == '"') {
                        string result = value.ToString();
                        Utf8.GetByteCount(result); // reject unpaired escaped surrogates
                        return result;
                    }
                    if (ch < 32) throw new InvalidDataException();
                    if (ch == '\\') {
                        if (pos == json.Length) throw new InvalidDataException();
                        ch = json[pos++];
                        if (ch == 'u') {
                            ushort code;
                            if (pos + 4 > json.Length || !UInt16.TryParse(json.Substring(pos,4),
                                NumberStyles.AllowHexSpecifier,Invariant,out code)) throw new InvalidDataException();
                            pos += 4;
                            ch = (char)code;
                        } else {
                            int i = "\"\\/bfnrt".IndexOf(ch);
                            if (i < 0) throw new InvalidDataException();
                            ch = "\"\\/\b\f\n\r\t"[i];
                        }
                    }
                    if (ch == '\0') throw new InvalidDataException();
                    value.Append(ch);
                }
                throw new InvalidDataException();
            }

            int Number()
            {
                Space();
                int start = pos;
                if (pos < json.Length && json[pos] == '-') ++pos;
                while (pos < json.Length && json[pos] >= '0' && json[pos] <= '9') ++pos;
                string digits = json.Substring(start,pos-start);
                int value;
                if (!Int32.TryParse(digits,NumberStyles.AllowLeadingSign,Invariant,out value) ||
                    digits != value.ToString(Invariant)) throw new InvalidDataException();
                return value;
            }

            string[] Items()
            {
                Require('[');
                var items = new List<string>();
                if (!Take(']')) {
                    do {
                        if (items.Count >= 512) throw new InvalidDataException();
                        items.Add(Text());
                    } while (Take(','));
                    Require(']');
                }
                return items.ToArray();
            }

            internal Dictionary<string,object> Read(Dictionary<string,object> schema)
            {
                Require('{');
                var result = new Dictionary<string,object>(StringComparer.Ordinal);
                do {
                    string key = Text();
                    object kind;
                    if (!schema.TryGetValue(key,out kind) || result.ContainsKey(key)) throw new InvalidDataException();
                    Require(':');
                    if (kind is string[]) result.Add(key,Items());
                    else if (kind is string) result.Add(key,Text());
                    else if (kind is int) result.Add(key,Number());
                    else throw new InvalidDataException();
                } while (Take(','));
                Require('}');
                Space();
                if (pos != json.Length) throw new InvalidDataException();
                return result;
            }
        }
    }
}
