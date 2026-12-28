using System;

namespace LumaPair
{
    // No hooks, synthetic events, keyboard changes, screen access or Explorer access.
    internal static class WheelTests
    {
        sealed class FakeListener : WheelInput.IListener
        {
            internal bool Denied;
            internal int Starts, Stops;
            public bool Start() { ++Starts; return !Denied; }
            public void Stop() { ++Stops; }
        }

        internal static void Run(Action<bool,string> expect)
        {
            var wheel = new IntPtr(0x020A);
            expect(WheelInput.Delta(0,wheel,120 << 16,0) == 120, "wheel up");
            expect(WheelInput.Delta(0,wheel,(-240 << 16) | 17,0) == -240, "signed wheel high word");
            foreach (int flags in new[] { 1, 2, 3 })
                expect(WheelInput.Delta(0,wheel,120 << 16,flags) == 0, "ignore injected wheel " + flags);
            foreach (int message in new[] { 0x0200, 0x0201, 0x020E, 0x020B })
                expect(WheelInput.Delta(0,new IntPtr(message),120 << 16,0) == 0, "ignore unrelated mouse messages");
            expect(WheelInput.Delta(-1,wheel,120 << 16,0) == 0, "pass negative hook code");

            var allowed = new[] { @"\\.\DISPLAY2" };
            string display = allowed[0];
            expect(WheelInput.Target(false,false,true,display,allowed) == "", "plain wheel over tray controls all");
            expect(WheelInput.Target(false,false,false,display,allowed) == null, "plain wheel outside tray passes through");
            expect(WheelInput.Target(true,false,false,display.ToLowerInvariant(),allowed) == display, "Alt targets canonical screen");
            expect(WheelInput.Target(true,false,true,display,allowed) == display, "Alt takes precedence over tray");
            expect(WheelInput.Target(true,false,true,null,allowed) == null, "unknown display cannot adjust all screens");
            expect(WheelInput.Target(true,false,true,display,new string[0]) == null, "Alt opt out");
            expect(WheelInput.Target(true,false,false,@"\\.\DISPLAY3",allowed) == null, "ineligible display passes through");
            expect(WheelInput.Target(false,true,true,display,allowed) == null, "other modifiers pass through at tray");
            expect(WheelInput.Target(true,true,false,display,allowed) == null, "Ctrl+Alt and AltGr pass through");

            int start = Int32.MaxValue - 10;
            var box = new WheelInput.HitBox(new WheelInput.Rect { Left=-50, Right=-10, Top=3, Bottom=43 },
                new IntPtr(9),start);
            expect(box.Matches(-50,3,start) && box.Matches(-11,42,start), "tray bounds with negative desktop coordinates");
            expect(!box.Matches(-10,40,start) && !box.Matches(-45,43,start) &&
                   !box.Matches(-51,3,start) && !box.Matches(-50,2,start), "adjacent icons and edges excluded");
            expect(box.Matches(-25,30,unchecked(start+100)), "tray survives system tick wrap");
            expect(!box.Matches(-25,30,unchecked(start+500)), "stale Explorer bounds ignored");

            var motion = new WheelInput.Gesture();
            expect(motion.Add("",30,1)==0 && motion.Add("",30,2)==0 &&
                   motion.Add("",30,3)==0 && motion.Add("",30,4)==1, "precision wheel sums partial notches");
            expect(motion.Add("",-300,5)==-2 && motion.Add("",-60,6)==-1, "negative notches and remainder");
            expect(motion.Add("",-90,7)==0 && motion.Add("",90,8)==0, "sub-notch reversal cancels");
            expect(motion.Add("",90,9)==0 && motion.Add(display,30,10)==0, "no tray delta transferred to a display");
            expect(motion.Add(display,90,610)==0 && motion.Add(display,30,611)==1, "discard stale partial notch");
            expect(motion.Add(display,90,start)==0 && motion.Add(display,30,unchecked(start+20))==1,
                "partial notch at system tick wrap");

            // NotifyIcon stays invisible. The listener factory never touches user32.
            var fake = new FakeListener();
            using (var icon = new System.Windows.Forms.NotifyIcon())
            using (var input = new WheelInput(icon,n=>{},(s,n)=>{},()=>fake)) {
                expect(input.Configure(false,null) && fake.Starts == 0, "disabled wheel keeps no listener");
                expect(input.Configure(true,null) && fake.Starts == 0, "tray only stays idle until hover");
                expect(input.Configure(true,new[] { "", null }) && fake.Starts == 0, "unmapped display is ignored");
                expect(input.Configure(true,allowed) && fake.Starts == 1, "Alt activation starts listener");
                expect(input.Configure(false,allowed) && input.Configure(true,allowed) &&
                       fake.Starts == 1 && fake.Stops == 0, "changing settings reuses listener");
                expect(input.Configure(false,null) && input.Configure(false,null) && fake.Stops == 1,
                    "pause or no eligible devices releases listener once");
                fake.Denied = true;
                expect(!input.Configure(false,allowed) && fake.Starts == 2 && fake.Stops == 1, "failed registration");
                fake.Denied = false;
                expect(!input.Configure(false,allowed) && fake.Starts==2,"no repeated registration while denied");
                input.Configure(false,null);
                expect(input.Configure(false,allowed) && fake.Starts == 3, "retry after failure");
                input.Dispose();
                input.Dispose();
                expect(!input.Configure(true,allowed) && fake.Starts == 3 && fake.Stops == 2,
                    "disposal prevents wheel reactivation");
            }
        }
    }
}
