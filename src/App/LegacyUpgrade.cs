using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace LumaPair
{
    // Windows Installer's FindRelatedProducts cannot cross installation contexts.
    // Run in the signed-in user's session only, after the machine transaction commits.
    internal static class LegacyUpgrade
    {
        internal const string Current = "{484B8CD1-E73F-49B9-B00E-4DE9CA33AE97}";
        const string Application = "{EE89C9E8-165B-485F-A717-E77A074B3277}";
        const string OldComponent = "{F63F3FF3-F431-4DDF-8232-61E0CB99699D}";
        const string Settings = @"Software\LumaPair";
        const string Startup = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const int Managed = 1, User = 2, Machine = 4;
        static readonly Dictionary<string,string> Legacy = new Dictionary<string,string> {
            { "{0398AFEB-C35D-4A2C-AACD-AF1D55BEA9CB}", "1.0.0" },
            { "{B73F1A6B-5278-4308-A070-23F74CEB7A67}", "1.0.1" },
            { "{7C1C39DE-8383-4585-BD00-1E37328A213B}", "1.0.2" },
            { "{6F293620-CEBF-422B-9D01-D3B6344CD7B0}", "1.0.3" },
            { "{60B1273F-5F7D-410B-B7A9-66BF56D23845}", "1.1.0" }
        };

        [DllImport("msi.dll", CharSet=CharSet.Unicode)]
        static extern int MsiGetProductInfoEx(string product, string sid, int context,
            string property, StringBuilder value, ref int length);

        [DllImport("msi.dll", CharSet=CharSet.Unicode)]
        static extern int MsiGetComponentPathEx(string product, string component, string sid,
            int context, StringBuilder path, ref int length);

        static string Property(string product, int context, string property)
        {
            var value = new StringBuilder(256);
            int size = value.Capacity;
            int error = MsiGetProductInfoEx(product,null,context,property,value,ref size);
            if (error == 1605) return null; // ERROR_UNKNOWN_PRODUCT
            if (error != 0) throw new Win32Exception(error);
            return value.ToString();
        }

        static string InstalledPath(string product)
        {
            var path = new StringBuilder(1024);
            int size = path.Capacity;
            int state = MsiGetComponentPathEx(product,product==Current ? Application : OldComponent,null,
                product==Current ? Machine : User,path,ref size);
            return state == 3 ? path.ToString() : null; // INSTALLSTATE_LOCAL
        }

        static bool Same(string a, string b) { return String.Equals(a,b,StringComparison.OrdinalIgnoreCase); }

        internal static string Find(string oldExe, string exe, Func<string,int,string,string> read, Func<string,string> path)
        {
            string found = null;
            foreach (var entry in Legacy) {
                string code = entry.Key;
                string name = read(code,User,"InstalledProductName");
                if (name == null) continue;
                // /x accepts a product code, not a context. Reject ambiguous registrations.
                if (found != null || code == Current || name != "LumaPair" ||
                    read(code,User,"Publisher") != "LumaPair" || read(code,User,"VersionString") != entry.Value ||
                    read(code,Managed,"ProductName") != null || read(code,Machine,"ProductName") != null ||
                    !Same(path(code),oldExe)) throw new InvalidDataException();
                found = code;
            }
            if (found != null && (read(Current,Machine,"InstalledProductName") != "LumaPair" ||
                read(Current,Machine,"Publisher") != "LumaPair" || !Same(path(Current),exe)))
                throw new InvalidDataException();
            return found;
        }

        internal static string Arguments(string product)
        {
            if (!Legacy.ContainsKey(product) || product == Current) throw new InvalidDataException();
            return "/x " + product + " /qn /norestart UPGRADINGPRODUCTCODE=" + Current;
        }

        // Snapshot only the keys owned by old packages, in memory. Their uninstall
        // sequence skips RemoveRegistryValues when UPGRADINGPRODUCTCODE is set.
        sealed class SavedValue
        {
            internal string Name;
            internal RegistryValueKind Kind;
            internal object Data;
            internal static SavedValue Read(RegistryKey key, string name)
            {
                if (key == null) return null;
                object data = key.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
                return data == null ? null : new SavedValue { Name=name, Kind=key.GetValueKind(name), Data=data };
            }
            internal void Restore(RegistryKey key)
            {
                if (key.GetValue(Name) == null) key.SetValue(Name,Data,Kind);
            }
        }

        internal static string StartupAfter(string before, string oldExe, string exe, string agent)
        {
            string command = "\"" + exe + "\" --tray";
            if (!Same(before,"\"" + oldExe + "\" --tray") && !Same(before,command)) return before;
            return Same(agent,command) ? null : command;
        }

        static int Remove(string code, string oldExe, string exe)
        {
            var profile = new List<SavedValue>();
            using (var key = Registry.CurrentUser.OpenSubKey(Settings))
                if (key != null)
                    foreach (string name in key.GetValueNames()) {
                        var item = SavedValue.Read(key,name);
                        if (item != null) profile.Add(item);
                    }
            SavedValue startup;
            using (var run = Registry.CurrentUser.OpenSubKey(Startup))
                startup = SavedValue.Read(run,"LumaPair");
            int result = 1603;
            try {
                var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"msiexec.exe"),Arguments(code)) {
                    UseShellExecute=false, CreateNoWindow=true, WindowStyle=ProcessWindowStyle.Hidden
                };
                using (var uninstall = Process.Start(start)) {
                    uninstall.WaitForExit();
                    result = uninstall.ExitCode;
                }
            } finally {
                if (profile.Count != 0)
                    using (var key = Registry.CurrentUser.CreateSubKey(Settings))
                        foreach (var value in profile) value.Restore(key);
                if (startup != null)
                    using (var run = Registry.CurrentUser.CreateSubKey(Startup)) {
                        startup.Restore(run);
                        if ((result == 0 || result == 3010) && startup.Kind == RegistryValueKind.String &&
                            Object.Equals(run.GetValue("LumaPair"),startup.Data)) {
                            string agent;
                            using (var machine = Registry.LocalMachine.OpenSubKey(Startup))
                                agent = machine == null ? null : machine.GetValue("LumaPairAgent") as string;
                            string next = StartupAfter((string)startup.Data,oldExe,exe,agent);
                            if (next == null) run.DeleteValue("LumaPair",false);
                            else if (next != (string)startup.Data) run.SetValue("LumaPair",next);
                        }
                    }
            }
            return result;
        }

        internal static int Run()
        {
            try {
                string exe = Assembly.GetExecutingAssembly().Location;
                string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                if (!Same(exe,Path.Combine(programFiles,"LumaPair","LumaPair.exe"))) return 0;
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string oldExe = Path.Combine(local,"Programs","LumaPair","LumaPair.exe");
                string code = Find(oldExe,exe,Property,InstalledPath);
                if (code == null) return 0;
                using (var identity = WindowsIdentity.GetCurrent())
                    if (!Environment.UserInteractive || identity.IsSystem ||
                        new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) return 5;
                // All 1.0.x and 1.1.0 builds hold this event until their final settings flush.
                bool first;
                using (new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\LumaPair.Main.1",out first)) {
                    if (!first) return 32;
                    return Remove(code,oldExe,exe);
                }
            } catch (Win32Exception e) { return e.NativeErrorCode; }
            catch (InvalidDataException) { return 13; }
            catch (UnauthorizedAccessException) { return 5; }
            catch (Exception) { return 1603; }
        }
    }
}
