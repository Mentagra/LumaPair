using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace LumaPair
{
    // Only these VCP features have an editor. An input is selectable only
    // when the monitor explicitly lists that value under vcp(60(...)).
    internal sealed class MonitorFeatures
    {
        internal const byte Contrast = 0x12, Volume = 0x62, Input = 0x60;
        internal const byte Preset = 0x14, Red = 0x16, Green = 0x18, Blue = 0x1a;
        internal bool HasContrast, HasVolume;
        internal int Ports;
        internal bool HasPreset, HasPower;
        int gains;
        bool ambiguousRgb;
        internal bool HasRgb { get { return gains==7 && !ambiguousRgb; } }
        readonly HashSet<byte> presets=new HashSet<byte>();
        bool duplicatePreset;

        internal bool OffersPreset(int value)
        {
            return HasRgb && HasPreset && !duplicatePreset && value>=0 && value<=255 && presets.Contains((byte)value);
        }

        internal static int Port(int value) { return value >= 15 && value <= 18 ? 1 << (value-15) : 0; }
        internal static string Name(int code)
        {
            switch (code) {
                case 15: return "DisplayPort 1";
                case 16: return "DisplayPort 2";
                case 17: return "HDMI 1";
                case 18: return "HDMI 2";
                default: return null;
            }
        }

        // Parse one top-level VCP section. Do not mistake model text, vendor
        // extensions or another feature's value list for an advertised control.
        internal static MonitorFeatures Parse(string capabilities)
        {
            var none = new MonitorFeatures();
            if (String.IsNullOrEmpty(capabilities) || capabilities.Length > 8192) return none;
            string s = capabilities.Trim();
            int depth = 0, start = -1, end = -1;
            for (int i=0; i<s.Length; ++i) {
                if (s[i]=='(') {
                    if (++depth == 2) {
                        int last=i;
                        while (last>0 && Char.IsWhiteSpace(s[last-1])) --last;
                        if (last>=4 && (s[last-4]=='(' || s[last-4]==')' || Char.IsWhiteSpace(s[last-4])) &&
                            String.Compare(s,last-3,"vcp",0,3,StringComparison.OrdinalIgnoreCase)==0) {
                            if (start>=0) return none;
                            start=i+1;
                        }
                    }
                } else if (s[i]==')') {
                    if (--depth < 0 || (depth==0 && i!=s.Length-1)) return none;
                    if (depth==1 && start>=0 && end<0) end=i;
                } else if (depth==0 || s[i] > 127 || s[i]=='\0') return none;
            }
            if (depth!=0 || start<0 || end<=start) return none;
            var f=new MonitorFeatures();
            bool inputSeen=false;
            for (int i=start; i<end;) {
                if (Char.IsWhiteSpace(s[i])) { ++i; continue; }
                byte feature;
                if (i+2>end || !Byte.TryParse(s.Substring(i,2), NumberStyles.AllowHexSpecifier,
                    CultureInfo.InvariantCulture,out feature)) return none;
                i+=2;
                if (i<end && s[i]!='(' && !Char.IsWhiteSpace(s[i])) return none;
                while (i<end && Char.IsWhiteSpace(s[i])) ++i;
                string list=null;
                if (i<end && s[i]=='(') {
                    int close=s.IndexOf(')',i+1);
                    if (close<0 || close>=end) return none;
                    list=s.Substring(i+1,close-i-1);
                    if (list.IndexOf('(')>=0) return none;
                    i=close+1;
                }
                if (feature==Contrast && list==null) f.HasContrast=true;
                if (feature==Volume && list==null) f.HasVolume=true;
                if (feature==0xd6) f.HasPower=true;
                if (feature==Preset) {
                    if (f.HasPreset) f.ambiguousRgb=true;
                    f.HasPreset=true;
                    if (list!=null) {
                        var modes=list.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                        if (modes.Length==0) f.ambiguousRgb=true;
                        foreach (string mode in modes) {
                            byte parsed;
                            if (mode.Length!=2 || !Byte.TryParse(mode,NumberStyles.AllowHexSpecifier,
                                CultureInfo.InvariantCulture,out parsed)) f.ambiguousRgb=true;
                            else if (!f.presets.Add(parsed)) f.duplicatePreset=true;
                        }
                    }
                }
                int gain=feature==Red ? 1 : feature==Green ? 2 : feature==Blue ? 4 : 0;
                if (gain!=0) {
                    // Never infer continuous gain support from preset values or an
                    // ambiguous declaration. Unrelated controls remain usable.
                    if (list!=null || (f.gains & gain)!=0) f.ambiguousRgb=true;
                    f.gains |= gain;
                }
                if (feature!=Input) continue;
                if (inputSeen) return none;
                inputSeen=true;
                if (list==null) continue;
                foreach (string token in list.Split((char[])null,StringSplitOptions.RemoveEmptyEntries)) {
                    byte value;
                    if (token.Length!=2 || !Byte.TryParse(token,NumberStyles.AllowHexSpecifier,
                        CultureInfo.InvariantCulture,out value)) return none;
                    f.Ports |= Port(value);
                }
            }
            return f;
        }
    }

    // Raw values stay in the monitor's units until the UI renders a percentage.
    internal sealed class MonitorReply
    {
        internal int Contrast=-1, ContrastMax, Volume=-1, VolumeMax, Input=-1, Ports;
        internal bool Confirmed;
        internal RgbLevels Rgb;
        internal bool CanSwitch { get { return (Ports & MonitorFeatures.Port(Input))!=0 && (Ports & (Ports-1))!=0; } }

        internal static bool Level(byte code, int raw, int max)
        {
            if (raw>max || max<=0 || max>65535) return false;
            // MCCS 2.2a reserves 00 for fixed level and FF for mute.
            return code==MonitorFeatures.Volume ? raw>0 && max<=254 : code==MonitorFeatures.Contrast && raw>=0;
        }

        internal string Encode()
        {
            if (Rgb!=null) return (Confirmed ? "rgb1." : "rgb0.")+Rgb.Encode();
            using (var stream=new MemoryStream())
            using (var writer=new BinaryWriter(stream)) {
                foreach (int n in new[]{Contrast,ContrastMax,Volume,VolumeMax,Input,Ports}) writer.Write(n);
                writer.Write(Confirmed);
                return Convert.ToBase64String(stream.ToArray());
            }
        }

        internal static MonitorReply Decode(string payload)
        {
            if (payload.StartsWith("rgb0.",StringComparison.Ordinal) || payload.StartsWith("rgb1.",StringComparison.Ordinal)) {
                var levels=RgbLevels.Parse(payload.Substring(5));
                if (levels==null) throw new InvalidDataException();
                return new MonitorReply { Rgb=levels, Confirmed=payload[3]=='1' };
            }
            byte[] bytes=Convert.FromBase64String(payload);
            if (bytes.Length!=25 || bytes[24]>1) throw new InvalidDataException();
            using (var br=new BinaryReader(new MemoryStream(bytes))) {
                var r=new MonitorReply { Contrast=br.ReadInt32(), ContrastMax=br.ReadInt32(),
                    Volume=br.ReadInt32(), VolumeMax=br.ReadInt32(), Input=br.ReadInt32(),
                    Ports=br.ReadInt32(), Confirmed=br.ReadBoolean() };
                if ((r.Contrast!=-1 || r.ContrastMax!=0) && !Level(MonitorFeatures.Contrast,r.Contrast,r.ContrastMax) ||
                    (r.Volume!=-1 || r.VolumeMax!=0) && !Level(MonitorFeatures.Volume,r.Volume,r.VolumeMax) ||
                    r.Ports<0 || r.Ports>15 || (r.Input==-1 ? r.Ports!=0 : (MonitorFeatures.Port(r.Input)&r.Ports)==0))
                    throw new InvalidDataException();
                return r;
            }
        }
    }

    internal sealed partial class MonitorCommand
    {
        internal readonly byte Code;
        internal readonly int Previous, Maximum, Target;
        internal static readonly MonitorCommand Refresh=new MonitorCommand(0,0,0,0);

        MonitorCommand(byte code, int previous, int maximum, int target)
        {
            Code=code; Previous=previous; Maximum=maximum; Target=target;
        }

        internal static bool Enabled(View v, string id)
        {
            return v!=null && v.Panels!=null && !v.Conflict && !v.Dark && !v.BlockKeys && v.Pending==0 &&
                Config.ValidId(id) && v.Panels.Count(p=>p.Id==id)==1 && !v.Panels.Find(p=>p.Id==id).BuiltIn &&
                !v.AwaitingWake(id) && v.PowerReason(id)==PowerEvent.None;
        }

        // RGB and brightness support are independent. Require the extra live
        // mapping checks only for a guarded return after a layout change.
        internal static Panel RgbOutput(View v,Panel selected,bool restoring)
        {
            if (selected==null || selected.BuiltIn || !Enabled(v,selected.Id)) return null;
            var live=v.Panels.Find(p=>p.Id==selected.Id);
            if (String.IsNullOrWhiteSpace(live.DeviceName) || live.DeviceName!=selected.DeviceName) return null;
            if (live.Left==selected.Left && live.Top==selected.Top &&
                live.Width==selected.Width && live.Height==selected.Height) return live;
            if (!restoring || !v.Live(live) || !ColorSources.Matches(selected,live) ||
                live.Width<=0 || live.Height<=0) return null;
            return v.Panels.Count(p=>String.Equals(p.Id,live.Id,StringComparison.OrdinalIgnoreCase) ||
                String.Equals(p.DeviceName,live.DeviceName,StringComparison.OrdinalIgnoreCase) ||
                (p.Left==live.Left && p.Top==live.Top))==1 ? live : null;
        }

        internal static MonitorCommand Change(byte code, int target, MonitorReply r, bool confirmed)
        {
            if (r==null) return null;
            if (code==MonitorFeatures.Input) {
                if (!confirmed || !r.CanSwitch || (r.Ports & MonitorFeatures.Port(target))==0 || r.Input==target)
                    return null;
                return new MonitorCommand(code,r.Input,0,target);
            }
            bool volume=code==MonitorFeatures.Volume;
            int previous=volume ? r.Volume : r.Contrast, maximum=volume ? r.VolumeMax : r.ContrastMax;
            if (previous==target || !MonitorReply.Level(code,previous,maximum) ||
                !MonitorReply.Level(code,target,maximum)) return null;
            return new MonitorCommand(code,previous,maximum,target);
        }

        // Preserve the parent's output selection across process startup. Send
        // only a canonical decimal ordinal, never a raw GDI name or path.
        const string DisplayPrefix=@"\\.\DISPLAY";
        string expectedDevice;
        static bool DisplayNumber(string value)
        {
            uint number;
            return value!=null && value.Length<=10 &&
                UInt32.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out number) &&
                number>0 && number.ToString(CultureInfo.InvariantCulture)==value;
        }

        internal string Arguments(string deviceName=null)
        {
            if (this==ReadRgb) return "rgb";
            if (IsColorPreset) return "color-preset "+ExpectedRgb.Encode()+" "+Target.ToString(CultureInfo.InvariantCulture);
            if (TargetRgb!=null) {
                if (deviceName==null || !deviceName.StartsWith(DisplayPrefix,StringComparison.Ordinal)) return null;
                string number=deviceName.Substring(DisplayPrefix.Length);
                if (!DisplayNumber(number)) return null;
                return (RestoringRgb ? "rgb-restore " : "rgb ")+ExpectedRgb.Encode()+" "+TargetRgb.Encode()+" "+number;
            }
            return String.Format(CultureInfo.InvariantCulture,"{0} {1} {2} {3} {4}",
                Code==MonitorFeatures.Input?"switch":"control",Code,Previous,Maximum,Target);
        }

        internal static MonitorCommand Parse(string[] args)
        {
            if (args.Length==4 && args[3]=="rgb") return ReadRgb;
            if (args.Length==6 && args[3]=="color-preset") {
                int mode;
                if (!Int32.TryParse(args[5],NumberStyles.None,CultureInfo.InvariantCulture,out mode) ||
                    args[5]!=mode.ToString(CultureInfo.InvariantCulture)) return null;
                var expected=RgbLevels.Parse(args[4]);
                return expected!=null && args[4]==expected.Encode() ? ChangeColorPreset(expected,mode) : null;
            }
            if (args.Length==7 && (args[3]=="rgb" || args[3]=="rgb-restore")) {
                if (!DisplayNumber(args[6])) return null;
                var command=WriteRgb(RgbLevels.Parse(args[4]),RgbLevels.Parse(args[5]),args[3]=="rgb-restore");
                if (command!=null) command.expectedDevice=DisplayPrefix+args[6];
                return command;
            }
            if (args.Length!=8 || (args[3]!="control" && args[3]!="switch")) return null;
            int[] n=new int[4];
            for (int i=0;i<n.Length;++i)
                if (!Int32.TryParse(args[i+4], NumberStyles.None,CultureInfo.InvariantCulture,out n[i])) return null;
            if (args[3]=="switch") {
                if (n[0]!=MonitorFeatures.Input || n[2]!=0 || n[1]==n[3] ||
                    MonitorFeatures.Port(n[1])==0 || MonitorFeatures.Port(n[3])==0) return null;
            } else {
                if (n.All(x=>x==0)) return Refresh;
                if (n[0]>255 || !MonitorReply.Level((byte)n[0],n[1],n[2]) ||
                    !MonitorReply.Level((byte)n[0],n[3],n[2]) || n[1]==n[3]) return null;
            }
            return new MonitorCommand((byte)n[0],n[1],n[2],n[3]);
        }

        internal MonitorReply Execute(Func<string> capabilities, ProbeReport.Reader read,
            Func<byte,uint,bool> write, Func<bool> present, Action<int> pause, Panel panel=null)
        {
            // StillCurrent guards this worker's handle from here on. First
            // reject a remap that preceded the worker's own initial inventory.
            if (TargetRgb!=null && (expectedDevice==null || panel==null || panel.DeviceName!=expectedDevice)) return null;
            if (IsColorPreset && !SupportsCustomPreset(panel)) return null;
            uint state, ignored;
            Func<bool> awake=() => present() && (read(0xd6,out state,out ignored) ? state==1 : !IsColorPreset);
            if (!awake() || !present()) return null;
            var support=MonitorFeatures.Parse(capabilities());
            if (!present()) return null;
            if (IsColorPreset)
                return new RgbTransaction(support,read,write,present,pause).SwitchPreset(this);
            if (this==ReadRgb || TargetRgb!=null)
                return new RgbTransaction(support,read,write,present,pause).Run(ExpectedRgb,TargetRgb,RestoringRgb);
            var result=new MonitorReply();
            foreach (byte feature in new[] { MonitorFeatures.Contrast,MonitorFeatures.Volume,MonitorFeatures.Input }) {
                if ((feature==MonitorFeatures.Contrast && !support.HasContrast) ||
                    (feature==MonitorFeatures.Volume && !support.HasVolume) ||
                    (feature==MonitorFeatures.Input && support.Ports==0)) continue;
                uint raw,max;
                if (!present()) return null;
                if (!read(feature,out raw,out max)) continue;
                if (feature==MonitorFeatures.Input) {
                    if ((support.Ports & MonitorFeatures.Port((int)raw))!=0) {
                        result.Input=(int)raw;
                        result.Ports=support.Ports;
                    }
                } else if (MonitorReply.Level(feature,(int)raw,(int)max)) {
                    if (feature==MonitorFeatures.Contrast) {
                        result.Contrast=(int)raw; result.ContrastMax=(int)max;
                    } else {
                        result.Volume=(int)raw; result.VolumeMax=(int)max;
                    }
                }
            }
            if (!present()) return null;
            if (Code==0) return result;
            // Revalidate support and the exact source value from the editor.
            // A hardware button or a new cable can invalidate a pending request.
            var fresh=Change(Code,Target,result,true);
            if (fresh==null || fresh.Previous!=Previous || fresh.Maximum!=Maximum || !awake()) return null;
            uint before,limit;
            if (!present() || !read(Code,out before,out limit) || before!=Previous ||
                (Code!=MonitorFeatures.Input && limit!=Maximum) || !present()) return null;
            if (!write(Code,(uint)Target)) return null;
            // One SET only. Switching inputs can sever the DDC channel immediately.
            foreach (int ms in new[]{120,260,480}) {
                pause(ms);
                if (!present()) return null;
                uint current;
                if (!read(Code,out current,out limit)) continue;
                if (Code!=MonitorFeatures.Input && limit!=Maximum) return null;
                if (current!=Target) continue;
                if (!present()) return null;
                if (Code==MonitorFeatures.Contrast) result.Contrast=Target;
                else if (Code==MonitorFeatures.Volume) result.Volume=Target;
                else result.Input=Target;
                result.Confirmed=true;
                return result;
            }
            return null;
        }
    }

    internal static partial class Displays
    {
        [DllImport("dxva2.dll")]
        static extern bool GetCapabilitiesStringLength(IntPtr monitor,out uint size);

        [DllImport("dxva2.dll", ExactSpelling=true)]
        static extern bool CapabilitiesRequestAndCapabilitiesReply(IntPtr monitor,[Out] byte[] buffer,uint size);

        [DllImport("dxva2.dll", EntryPoint="GetVCPFeatureAndVCPFeatureReply", ExactSpelling=true)]
        static extern bool ReadControl(IntPtr monitor, byte code, out int type, out uint current, out uint maximum);

        static string Capabilities(IntPtr handle)
        {
            uint size;
            if (!GetCapabilitiesStringLength(handle,out size) || size<2 || size>8192) return null;
            byte[] buffer=new byte[size];
            if (!CapabilitiesRequestAndCapabilitiesReply(handle,buffer,size)) return null;
            int end=Array.IndexOf(buffer,(byte)0);
            if (end<=0) return null;
            return Encoding.ASCII.GetString(buffer,0,end);
        }

        internal static MonitorReply Control(string id, MonitorCommand command)
        {
            Screen screen;
            if (command==null || !Config.ValidId(id) || !Screens().TryGetValue(id,out screen) ||
                screen.Panel.BuiltIn || !String.IsNullOrEmpty(screen.Panel.Error)) return null;
            if (command.IsColorPreset && !MonitorCommand.SupportsCustomPreset(screen.Panel)) return null;
            MonitorReply result=null;
            string error=PhysicalMonitor(screen,handle => {
                result=command.Execute(()=>Capabilities(handle),
                    delegate(byte code,out uint current,out uint maximum) {
                        int type;
                        // Only adjustable (MC_SET_PARAMETER) features get an editor.
                        return ReadControl(handle,code,out type,out current,out maximum) && (code==PowerMode || type==1);
                    }, (code,value)=>SetVCPFeature(handle,code,value), ()=>StillCurrent(screen), Thread.Sleep,screen.Panel);
                return "";
            });
            return error.Length==0 && StillCurrent(screen) ? result : null;
        }
    }
}
