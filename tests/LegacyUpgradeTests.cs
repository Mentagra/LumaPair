using System;
using System.IO;

namespace LumaPair
{
    // Fake MSI registrations only. Never open or modify the user's registry or packages.
    internal static class LegacyUpgradeTests
    {
        const string Old = @"C:\Profile\Programs\LumaPair\LumaPair.exe";
        const string App = @"C:\Program Files\LumaPair\LumaPair.exe";
        const string Previous = "{60B1273F-5F7D-410B-B7A9-66BF56D23845}";

        sealed class Packages
        {
            internal string Code = Previous, Version = "1.1.0", Name = "LumaPair", Publisher = "LumaPair";
            internal string OldPath = Old, NewPath = App;
            internal int Other;
            internal bool MissingMachine;

            string Read(string code, int context, string property)
            {
                if (code == LegacyUpgrade.Current) return !MissingMachine && context==4 ? "LumaPair" : null;
                if (code != Code || (context != 2 && context != Other)) return null;
                if (property == "Publisher") return Publisher;
                if (property == "VersionString") return Version;
                return Name;
            }

            internal string Find()
            {
                return LegacyUpgrade.Find(Old,App,Read,code=>code==LegacyUpgrade.Current ? NewPath : OldPath);
            }

            internal bool Rejected()
            {
                try { Find(); return false; } catch (InvalidDataException) { return true; }
            }
        }

        internal static void Run(Action<bool,string> expect)
        {
            expect(new Packages { Code=null }.Find()==null, "no legacy MSI on a fresh machine install");
            expect(new Packages { Code="{00000000-0000-0000-0000-000000000001}" }.Find()==null,
                "ignore unrelated MSI with the same name");
            expect(new Packages { Publisher="Unknown" }.Rejected(), "reject unknown publisher");
            expect(new Packages { Name="Other" }.Rejected(), "reject changed name");
            expect(new Packages { Version="1.2.0" }.Rejected(), "reject reused legacy product code");
            expect(new Packages { Other=1 }.Rejected(), "reject managed registration collision");
            expect(new Packages { Other=4 }.Rejected(), "reject machine registration collision");
            expect(new Packages { OldPath=App }.Rejected(), "reject wrong legacy component path");
            expect(new Packages { NewPath=Old }.Rejected(), "require the machine application at the current path");
            expect(new Packages { MissingMachine=true }.Rejected(), "do not migrate on a failed machine install");
            string[] codes = {
                "{0398AFEB-C35D-4A2C-AACD-AF1D55BEA9CB}", "{B73F1A6B-5278-4308-A070-23F74CEB7A67}",
                "{7C1C39DE-8383-4585-BD00-1E37328A213B}", "{6F293620-CEBF-422B-9D01-D3B6344CD7B0}", Previous
            };
            for (int i=0; i<codes.Length; i++) {
                var packages = new Packages { Code=codes[i], Version=i==4 ? "1.1.0" : "1.0."+i };
                expect(packages.Find()==codes[i] && codes[i]!=LegacyUpgrade.Current,"identify "+packages.Version);
                expect(LegacyUpgrade.Arguments(codes[i])=="/x "+codes[i]+
                    " /qn /norestart UPGRADINGPRODUCTCODE="+LegacyUpgrade.Current,"keep profile "+packages.Version);
            }
            bool blocked = false;
            try { LegacyUpgrade.Arguments(LegacyUpgrade.Current); }
            catch (InvalidDataException) { blocked=true; }
            expect(blocked,"never remove the machine product");
            string oldRun = "\""+Old+"\" --tray", run = "\""+App+"\" --tray";
            expect(LegacyUpgrade.StartupAfter(null,Old,App,null)==null,"autostart remains off");
            expect(LegacyUpgrade.StartupAfter(oldRun,Old,App,null)==run,"move profile startup to Program Files");
            expect(LegacyUpgrade.StartupAfter(oldRun,Old,App,run)==null,"avoid duplicate service startup");
            expect(LegacyUpgrade.StartupAfter(run,Old,App,run)==null,"avoid duplicate current startup");
            expect(LegacyUpgrade.StartupAfter(oldRun,Old,App,"Other")==run,"ignore unrelated machine startup");
            expect(LegacyUpgrade.StartupAfter("Other",Old,App,run)=="Other","preserve unrelated profile startup");
        }
    }
}
