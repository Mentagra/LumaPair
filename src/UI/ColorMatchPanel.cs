using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace LumaPair
{
    internal sealed partial class Interface
    {
        internal sealed partial class RgbEditor
        {
            enum MatchMode { None, Phone, Pixel, Profile }
            MatchMode mode;
            int generation;
            Border matchPanel;
            readonly StackPanel toolBody=new StackPanel();
            readonly WrapPanel tools=new WrapPanel();
            Button phoneTab, pixelTab, iccTab;
            readonly DispatcherTimer watchSession=new DispatcherTimer { Interval=TimeSpan.FromSeconds(1) };
            readonly DispatcherTimer prepareTimeout=new DispatcherTimer { Interval=TimeSpan.FromSeconds(30) };
            CancellationTokenSource pairing;
            PhoneSession phone;
            PhoneSession.Adapter phoneAddress;
            ComboBox addresses;
            Button connect, disconnect, again, nextScreen;
            TextBlock modeNotice;
            readonly List<Panel> phoneScreens=new List<Panel>();
            int phoneNumber=2;
            int[][] readings;
            Image qr;
            TextBlock instructions, result, linkState, cameraHeading, cameraScreen, plan, photoList, privacy, matchTitle;
            Expander cameraDetails,sessionOptions;
            Border[] progress;
            readonly System.Diagnostics.Stopwatch lastPhoneContact=new System.Diagnostics.Stopwatch();
            bool PhonePresent { get { return lastPhoneContact.IsRunning && lastPhoneContact.ElapsedMilliseconds<=30000; } }
            PhotoTrial explained;
            readonly DispatcherTimer capture=new DispatcherTimer { Interval=TimeSpan.FromSeconds(1) };
            int countdown;
            Panel picking;
            TextBlock pickHelp;
            readonly Border[] chips=new Border[2];
            readonly TextBlock[] codes=new TextBlock[2];

            Border CreateMatchPanel()
            {
                var group=new StackPanel();
                matchTitle=Text("Color Match",15,true);
                group.Children.Add(matchTitle);
                phoneTab=Make(L.Text("Phone camera")+" · QR",()=>SelectTool(MatchMode.Phone));
                phoneTab.ToolTip=L.Text("Use trusted Wi-Fi. Local HTTP is unencrypted. Photos stay on your phone. The phone sends RGB values, measurement and attempt IDs.");
                pixelTab=Make(L.Text("Eyedropper"),()=>SelectTool(MatchMode.Pixel));
                iccTab=Make(L.Text("ICC profiles"),()=>SelectTool(MatchMode.Profile));
                tools.Children.Add(phoneTab);
                tools.Children.Add(pixelTab);
                tools.Children.Add(iccTab);
                group.Children.Add(tools);
                modeNotice=Note(L.Text("Windows color correction · monitor mode stays unchanged"),13);
                modeNotice.Margin=new Thickness(0,6,0,0);
                group.Children.Add(modeNotice);
                group.Children.Add(toolBody);
                toolBody.Margin=new Thickness(0,6,0,0);
                matchPanel=Row(group,true,10);
                matchPanel.Background=Color("#F6F6FB");
                matchPanel.Visibility=Visibility.Collapsed;
                watchSession.Tick+=delegate {
                    if (phone==null) return;
                    // The old endpoint still expires on time. Its expiry must
                    // not cancel a replacement the user already requested.
                    if (EndSessionNow(HasPair(),phone.Active,pairing!=null)) EndPhone(true);
                    else if (phone.Active) ShowPhoneState();
                    else qr.Visibility=Visibility.Collapsed;
                };
                prepareTimeout.Tick+=delegate {
                    prepareTimeout.Stop();
                    if (disposed) return;
                    if (pairing!=null) {
                        CancelPairing();
                        PairingFailed();
                    } else if (phone==null && trial.State==RgbTrial.Phase.Reading) trial.Interrupt();
                };
                capture.Tick+=delegate { CaptureTick(); };
                return matchPanel;
            }

            bool HasReference()
            {
                return !disposed && !trial.Closing && compare.IsChecked==true && Available() &&
                    PhoneScreensAvailable() && reference.SelectedIndex>=0 &&
                    reference.SelectedIndex<choices.Count && CanUse(choices[reference.SelectedIndex]);
            }

            bool HasPair()
            {
                return dialog!=null && (dialog.IsVisible || charts.PhoneMinimized) && HasReference();
            }

            bool PhoneScreensAvailable()
            {
                foreach (var screen in phoneScreens) {
                    if (!ui.view.Panels.Any(p=>SameScreen(p,screen))) return false;
                    if (screen!=phoneScreens[0] && !MonitorCommand.Enabled(ui.view,screen.Id)) return false;
                }
                return true;
            }

            bool ReadyForMatch()
            {
                return trial.State==RgbTrial.Phase.Ready && !trial.Closing && trial.History.Previous==null;
            }

            void CancelPairing()
            {
                prepareTimeout.Stop();
                var pending=pairing;
                pairing=null;
                if (pending!=null) pending.Cancel();
            }

            void ResetMatch()
            {
                CancelPairing();
                charts.PhonePattern(false);
                phoneScreens.Clear();
                phoneNumber=2;
                readings=null;
                targetName.Text=ui.DisplayName(target);
                generation++;
                capture.Stop();
                picking=null;
                watchSession.Stop();
                var old=phone;
                phone=null;
                phoneAddress=null;
                if (old!=null) old.Dispose();
                if (qr!=null) qr.Source=null;
                mode=MatchMode.None;
                if (matchPanel!=null) matchPanel.Visibility=Visibility.Collapsed;
                toolBody.Children.Clear();
                Accent(phoneTab,false);
                Accent(pixelTab,false);
                Accent(iccTab,false);
                trial.CancelPhoto();
                if (!disposed) Update();
            }

            void ReturnToManual()
            {
                if (disposed || trial.Closing || mode!=MatchMode.Phone || trial.Busy ||
                    trial.State==RgbTrial.Phase.Preview) return;
                bool moved=phoneNumber>2;
                ResetMatch();
                if (moved) ShowCharts();
                else if (HasPair()) matchPanel.Visibility=Visibility.Visible;
                UpdateChartHint();
                if (trial.History!=null) sliders[0].BringIntoView();
            }

            void SelectTool(MatchMode next,bool freshlyRead=false)
            {
                if (!HasPair() || trial.Busy || trial.State==RgbTrial.Phase.Preview) return;
                bool toggle=mode==next;
                if (toggle && next==MatchMode.Phone) {
                    // Reveal an existing code without invalidating the phone's
                    // open page. A deliberate click can also reopen a stopped session.
                    if (phone==null) BeginPhone();
                    else RevealPhone();
                    return;
                }
                bool moved=phoneNumber>2;
                ResetMatch();
                if (moved) {
                    ShowCharts();
                    if (!HasPair()) return;
                }
                matchPanel.Visibility=Visibility.Visible;
                if (!toggle) {
                    mode=next;
                    if (mode==MatchMode.Phone) PhonePanel();
                    if (mode==MatchMode.Pixel) PixelPanel();
                    if (mode==MatchMode.Profile) ProfilePanel();
                }
                UpdateChartHint();
                Accent(phoneTab,mode==MatchMode.Phone);
                Accent(pixelTab,mode==MatchMode.Pixel);
                Accent(iccTab,mode==MatchMode.Profile);
                Update();
                if (mode==MatchMode.Phone) {
                    // Opening RGB just completed the ordinary read, including
                    // the Windows curve where applicable. Do not read it twice.
                    if (freshlyRead) ConnectPhone();
                    else BeginPhone();
                }
            }

            bool PreparingPhone { get { return pairing!=null || (prepareTimeout.IsEnabled && trial.Busy); } }

            // Only read hardware and the active output curve before pairing.
            void BeginPhone()
            {
                if (pairing!=null || mode!=MatchMode.Phone || !HasPair() || !ReadyForMatch()) return;
                if (phone!=null) {
                    if (phone.Active) ConnectPhone();
                    else EndPhone(true);
                    return;
                }
                var selected=trial;
                int page=generation;
                prepareTimeout.Start();
                trial.PrepareCamera(delegate {
                    prepareTimeout.Stop();
                    if (disposed || page!=generation || selected!=trial || trial.Closing || phone!=null ||
                        mode!=MatchMode.Phone || !HasPair() || !ReadyForMatch()) return;
                    ConnectPhone();
                });
            }

            void RevealPhone()
            {
                int page=generation;
                Body.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate {
                    if (disposed || page!=generation || mode!=MatchMode.Phone) return;
                    if (PreparingPhone) instructions.BringIntoView();
                    else if (phone==null || !Object.Equals(phoneAddress,addresses.SelectedItem)) connect.BringIntoView();
                    else if (qr.Visibility==Visibility.Visible) qr.BringIntoView();
                    else cameraHeading.BringIntoView();
                }));
            }

            internal static bool EndSessionNow(bool hasPair,bool active,bool replacing)
            {
                return !hasPair || (!active && !replacing);
            }

            internal static bool OfferPhoneCode(string stage,bool linked,bool present)
            {
                // Android may unload the browser while the camera is open.
                // Scanning the same code rejoins the current round and clock.
                return !linked || (!present && (stage=="base" || stage=="review" ||
                    stage=="preview" || stage=="retryref" || stage=="retrytarget"));
            }

            // A phone can pause its browser while taking a picture. A quiet
            // interval is a status hint, never a reason to close the session.
            void ShowPhoneState()
            {
                if (phone==null) return;
                // The address picker is a pending choice for the next QR code.
                // Never show a code for the wrong adapter or rebind on selection.
                int seconds=phone.SecondsLeft;
                bool linked=lastPhoneContact.IsRunning;
                bool idle=linked && !PhonePresent;
                qr.Visibility=phone.Active && pairing==null && trial.Current!=null &&
                    Object.Equals(phoneAddress,addresses.SelectedItem) &&
                    OfferPhoneCode(trial.CameraStage,linked,PhonePresent) ?
                    Visibility.Visible : Visibility.Collapsed;
                string label=!linked ? L.Text("Waiting for phone") :
                    idle && trial.State!=RgbTrial.Phase.Preview ? L.Text("Waiting for the phone to reconnect") :
                    L.Text("Phone connected");
                if (trial.CameraStage=="base")
                    instructions.Text=PhonePresent ? L.Text("Keep the phone page open. Take a photo of each frame in order and send the readings.") :
                        L.Text("The monitor is ready. Scan the QR code.");
                if (trial.CameraStage=="review") ReviewGuide();
                if (seconds<=RgbTrial.PhotoSeconds && trial.CameraStage!="review") label=L.Text("Finish the comparison before the session ends.");
                linkState.Text=label+"   ·   "+String.Format(CultureInfo.InvariantCulture,
                    "{0}:{1:00}",seconds/60,seconds%60);
            }

            // Rotating the QR keeps the measured pair. Wait for the new phone
            // session to check in before allowing a timed change on the PC.
            void ReviewGuide()
            {
                bool renew=phone.SecondsLeft<=RgbTrial.PhotoSeconds;
                bool connected=PhonePresent;
                preview.IsEnabled=trial.CanPreview && connected && !renew && pairing==null;
                preview.Visibility=preview.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
                if (renew) {
                    sessionOptions.IsExpanded=true;
                    Accent(connect,true);
                    cameraHeading.Text=L.Text("New QR code");
                    instructions.Text=L.Text("Scan a new QR code before starting the preview. Your readings will be kept.");
                    status.Text=L.Text("Session options")+"   →   "+L.Text("New QR code");
                } else if (!connected) {
                    cameraHeading.Text=L.Text("Waiting for phone");
                    instructions.Text=L.Text("Scan the QR code to continue with your readings.");
                    status.Text=instructions.Text;
                } else {
                    cameraHeading.Text="2 / 4   "+L.Text("Try the new colors");
                    instructions.Text=L.Text("The first readings are in. Your colors have not changed yet.")+"\n\n"+
                        L.Text("Click “Try for 90 seconds”, then take two new photos. Only this screen will change. The original colors return unless you save.");
                    status.Text=L.Text("Ready? Have your phone nearby.");
                }
            }

            void StartPreview()
            {
                if (PreparingPhone || !Available() || trial.Closing) return;
                if (phone!=null && (!HasPair() || !phone.Active || trial.Camera==null)) {
                    EndPhone(true);
                    return;
                }
                if (trial.Camera!=null && (phone==null || !PhonePresent ||
                    phone.SecondsLeft<=RgbTrial.PhotoSeconds)) { Update(); return; }
                trial.Preview();
            }


            void UpdateMatch(bool idle)
            {
                if (matchPanel==null) return;
                if (!trial.Busy && pairing==null) prepareTimeout.Stop();
                tools.IsEnabled=idle && pairing==null;
                modeNotice.Visibility=trial.Software && trial.State==RgbTrial.Phase.Ready && phone==null ?
                    Visibility.Visible : Visibility.Collapsed;
                matchTitle.Text=phone==null ? "Color Match" : L.Text("Phone camera");
                toolBody.IsEnabled=(idle && pairing==null) || trial.State==RgbTrial.Phase.Preview;
                if (!idle && picking!=null) CancelPick();
                if (mode!=MatchMode.Phone) {
                    toolBody.IsEnabled=idle;
                    return;
                }
                bool active=phone!=null;
                var pair=trial.Camera;
                string stage=trial.CameraStage;
                bool more=active && readings!=null && phoneNumber<phoneScreens.Count;
                nextScreen.Visibility=more && idle ? Visibility.Visible : Visibility.Collapsed;
                nextScreen.IsEnabled=more && idle;
                if (more) nextScreen.Content=L.Text("Next screen")+"  №"+(phoneNumber+1);
                connect.IsEnabled=ReadyForMatch() && !trial.NeedsCustomPreset;
                connect.Content=active ? L.Text("New QR code") : L.Text("Create QR code");
                AutomationProperties.SetName(connect,(string)connect.Content);
                addresses.Visibility=addresses.Items.Count>1 ? Visibility.Visible : Visibility.Collapsed;
                addresses.IsEnabled=connect.IsEnabled;
                disconnect.Visibility=active ? Visibility.Visible : Visibility.Collapsed;
                linkState.Visibility=disconnect.Visibility;
                disconnect.IsEnabled=idle;
                again.Visibility=active && pair!=null && idle && ReadyForMatch() ? Visibility.Visible : Visibility.Collapsed;
                if (!active) qr.Visibility=Visibility.Collapsed;
                cameraHeading.Visibility=active ? Visibility.Visible : Visibility.Collapsed;
                cameraDetails.Visibility=active && pair!=null ? Visibility.Visible : Visibility.Collapsed;
                if (pair==null) { cameraDetails.IsExpanded=false; explained=null; }
                else if (pair.After!=null && !pair.Inconsistent && explained!=pair) {
                    explained=pair;
                    cameraDetails.IsExpanded=true;
                }
                plan.Visibility=photoList.Visibility=active && stage=="base" ? Visibility.Visible : Visibility.Collapsed;
                cameraScreen.Visibility=active && stage!="base" ? Visibility.Visible : Visibility.Collapsed;
                bool taking=active && (trial.State==RgbTrial.Phase.Preview || stage=="wait");
                sessionOptions.Visibility=taking ? Visibility.Collapsed : Visibility.Visible;
                if (taking) disconnect.Visibility=linkState.Visibility=Visibility.Collapsed;
                privacy.Visibility=!active || stage=="base" ? Visibility.Visible : Visibility.Collapsed;
                if (!active) sessionOptions.IsExpanded=true;
                else if (taking) sessionOptions.IsExpanded=false;
                Accent(connect,!active);
                Accent(nextScreen,stage=="saved" || stage=="matched");
                Accent(again,stage=="timeout" || stage=="missed" || stage=="unchanged" || stage=="retake" || stage=="limited");
                instructions.Visibility=active || instructions.Text.Length>0 ? Visibility.Visible : Visibility.Collapsed;
                if (!active) {
                    foreach (var bar in progress) bar.Visibility=Visibility.Collapsed;
                    if (PreparingPhone || trial.State==RgbTrial.Phase.Unavailable) {
                        instructions.Text=PreparingPhone ? L.Text("Preparing the monitor for photos…") : trial.Message;
                        instructions.Visibility=Visibility.Visible;
                        status.Text=instructions.Text;
                        sessionOptions.Visibility=Visibility.Collapsed;
                    }
                    return;
                }
                ShowPhoneState();
                cameraScreen.Text="№"+phoneNumber+"  "+ui.DisplayName(target);
                GuideCamera(stage,more);
                if (pair==null) return;
                string score=L.Text("Before")+"  "+Score(pair.Before);
                if (pair.After!=null && !pair.Inconsistent) score+="     "+L.Text("After")+"  "+Score(pair.After);
                result.Text=L.Text("Color difference")+"   ·   "+score+"\n"+L.Text("Relative RGB differences are approximate. Lower is better.")+
                    (trial.Software ? "\nWindows RGB (%)   " : "\nRGB   ")+Gains(pair.From)+"  →  "+Gains(pair.Proposal);
                if (trial.State==RgbTrial.Phase.Reverting && pair.After!=null && !pair.Improved)
                    status.Text=L.Text("No clear improvement. Reverting.");
            }

            string RetryPrompt(string stage)
            {
                return L.Text("Retake screen")+" №"+(stage=="retryref" ? 1 : phoneNumber);
            }

            // Use the same verdict as the phone. A suggestion, a temporary
            // change, and a confirmed save are separate steps.
            void GuideCamera(string stage,bool more)
            {
                cameraHeading.Foreground=Color("#4936A2");
                int step=stage=="base"?1:stage=="review"?2:stage=="confirm"?4:
                    stage=="preview" || stage=="retryref" || stage=="retrytarget"?3:0;
                for (int i=0;i<progress.Length;i++) {
                    progress[i].Visibility=step>0 ? Visibility.Visible : Visibility.Collapsed;
                    progress[i].Background=Color(i<step ? "#6350C8" : "#DCDCEE");
                }
                switch (stage) {
                    case "base":
                        cameraHeading.Text="1 / 4   "+L.Text("Take the first photos");
                        status.Text=trial.Software ? modeNotice.Text : L.Text("Photos stay on your phone.");
                        return; // ShowPhoneState follows the first connection.
                    case "review":
                        // ShowPhoneState keeps the guidance in sync with the session clock.
                        return;
                    case "retryref":
                    case "retrytarget":
                        cameraHeading.Text="3 / 4   "+RetryPrompt(stage);
                        instructions.Text=L.Text("The preview is still running. Follow the instructions on your phone. The timer has not restarted.");
                        return;
                    case "preview":
                        cameraHeading.Text="3 / 4   "+L.Text("Take two more photos");
                        instructions.Text="№1 → №"+phoneNumber+"   ·   "+L.Text("Keep the phone page open. Take a photo of each frame in order and send the readings.");
                        return;
                    case "confirm":
                        cameraHeading.Text="4 / 4   "+L.Text("Choose which colors to keep");
                        instructions.Text=L.Text("Closer match. Keep the result if it looks right.");
                        return;
                    case "wait":
                        cameraHeading.Text=trial.Message;
                        instructions.Text="";
                        return;
                    case "limited":
                        cameraHeading.Text=trial.Message;
                        cameraHeading.Foreground=status.Foreground=Color("#A43D08");
                        instructions.Text=L.Text("Choose New comparison to try again. No new QR code is needed.");
                        if (more) instructions.Text+="\n"+L.Text("Next screen")+"  №"+(phoneNumber+1);
                        status.Text=L.Text("Nothing was saved.");
                        return;
                    case "matched":
                    case "saved":
                        cameraHeading.Text=stage=="saved" ? L.Text("New colors saved") : L.Text("The colors are already close");
                        instructions.Text=more ? L.Text("Next screen")+"  №"+(phoneNumber+1) : L.Text("All done. You can close this window.");
                        if (stage=="saved" && trial.Software)
                            instructions.Text+="\n"+L.Text("Use the saved balance to reapply the correction if Windows resets the colors.");
                        cameraHeading.Foreground=status.Foreground=Color("#136C52");
                        return;
                    case "check":
                        cameraHeading.Text=L.Text("Refresh");
                        cameraHeading.Foreground=Color("#A43D08");
                        instructions.Text=trial.ModeRestoreFailed ?
                            L.Text("The previous mode was not restored. Check the monitor menu.") : trial.Message;
                        status.Text=instructions.Text;
                        return;
                    case "timeout": cameraHeading.Text=L.Text("Time ran out before both photos arrived."); break;
                    case "missed": cameraHeading.Text=L.Text("Time ran out before you saved the changes."); break;
                    case "unchanged": cameraHeading.Text=L.Text("The second measurement showed no clear improvement."); break;
                    case "reverted": cameraHeading.Text=L.Text("You canceled the preview."); break;
                    case "notapplied": cameraHeading.Text=L.Text("The monitor did not apply the new colors."); break;
                    case "savefailed": cameraHeading.Text=L.Text("The new settings could not be saved."); break;
                    case "verifyfailed": cameraHeading.Text=L.Text("The new colors could not be verified."); break;
                    case "retake": cameraHeading.Text=L.Text("The readings differ too much to verify the result."); break;
                    default: return;
                }
                cameraHeading.Foreground=status.Foreground=Color("#A43D08");
                string next=L.Text("Choose New comparison to try again. No new QR code is needed.");
                if (stage=="retake" || stage=="unchanged") next=L.Text("Check the lighting and retake the photos.")+" "+next;
                if (stage=="missed") next=L.Text("The colors were closer. Next time, click Keep changes before the timer ends.")+" "+next;
                if (stage=="verifyfailed") next=L.Text("Refresh");
                if (stage=="savefailed" || stage=="notapplied") next=trial.Message;
                instructions.Text=L.Text("The original colors are back.")+"\n\n"+next;
                status.Text=L.Text("Nothing was saved.");
            }

            static string Score(ColorMatch comparison)
            {
                return comparison.Difference.ToString("0.0",CultureInfo.CurrentCulture);
            }

            static string Gains(RgbLevels v)
            {
                return String.Format(CultureInfo.InvariantCulture,"{0} / {1} / {2}",v.Red,v.Green,v.Blue);
            }

            void PhonePanel()
            {
                charts.PhonePattern(true);
                phoneScreens.Add(choices[reference.SelectedIndex].Copy());
                phoneScreens.Add(target.Copy());
                foreach (var p in choices.OrderBy(x=>x.Left).ThenBy(x=>x.Top)) {
                    if (phoneScreens.Count>=PhoneSession.MaxScreens) break;
                    if (p.Id!=phoneScreens[0].Id && MonitorCommand.Enabled(ui.view,p.Id) &&
                        charts.AddPhoneChart(p,ui.DisplayName(p),phoneScreens.Count+1)) phoneScreens.Add(p.Copy());
                }
                targetName.Text="№2  "+ui.DisplayName(target);
                int count=phoneScreens.Count;
                var rail=new System.Windows.Controls.Primitives.UniformGrid { Rows=1,Columns=4 };
                progress=new Border[4];
                for (int i=0;i<progress.Length;i++) {
                    progress[i]=new Border { Height=5,CornerRadius=new CornerRadius(3),Margin=new Thickness(0,2,4,10) };
                    rail.Children.Add(progress[i]);
                }
                toolBody.Children.Add(rail);
                cameraHeading=Note("",20);
                cameraHeading.FontWeight=FontWeights.SemiBold;
                toolBody.Children.Add(cameraHeading);
                cameraScreen=Note("",14);
                cameraScreen.FontWeight=FontWeights.SemiBold;
                cameraScreen.Margin=new Thickness(0,6,0,0);
                toolBody.Children.Add(cameraScreen);
                plan=Note(L.Text("Screens to photograph")+"  "+count+"   ·   "+L.Text("Photos needed")+"  "+count,15);
                plan.FontWeight=FontWeights.SemiBold;
                plan.Margin=new Thickness(0,6,0,0);
                toolBody.Children.Add(plan);
                photoList=Note(String.Join("\n",phoneScreens.Select((p,i)=>"№"+(i+1)+"   "+ui.DisplayName(p))),13);
                toolBody.Children.Add(photoList);
                instructions=Note("",15);
                instructions.Margin=new Thickness(0,9,0,0);
                toolBody.Children.Add(instructions);
                addresses=new ComboBox { Style=(Style)ui.Window.FindResource(typeof(ComboBox)),Margin=new Thickness(0,6,0,0),
                    FlowDirection=FlowDirection.LeftToRight };
                AutomationProperties.SetName(addresses,"IPv4");
                addresses.ToolTip="IPv4 · "+L.Text("New QR code");
                addresses.SelectionChanged+=delegate { ShowPhoneState(); };
                var phoneActions=new StackPanel();
                var buttons=new WrapPanel();
                connect=Make(L.Text("Create QR code"),BeginPhone);
                disconnect=Make(L.Text("End session"),ReturnToManual);
                again=Make(L.Text("New comparison"),delegate {
                    if (phone==null || !phone.Active || !ReadyForMatch()) return;
                    readings=null;
                    trial.CancelPhoto();
                    if (phoneNumber>2) SwitchScreen(2);
                    Update();
                });
                nextScreen=Make(L.Text("Next screen"),delegate {
                    if (readings!=null && phoneNumber<phoneScreens.Count) SwitchScreen(phoneNumber+1);
                });
                Accent(connect,true);
                buttons.Children.Add(nextScreen);
                buttons.Children.Add(again);
                buttons.Children.Add(disconnect);
                linkState=Note("",13);
                linkState.Margin=new Thickness(0,6,0,0);
                qr=new Image { Width=205,Height=205,Margin=new Thickness(0,6,0,0),
                    FlowDirection=FlowDirection.LeftToRight,SnapsToDevicePixels=true };
                RenderOptions.SetBitmapScalingMode(qr,BitmapScalingMode.NearestNeighbor);
                AutomationProperties.SetName(qr,L.Text("Phone camera"));
                phoneActions.Children.Add(qr);
                result=Note("",13);
                result.Margin=new Thickness(0,6,0,0);
                cameraDetails=new Expander { Header=L.Text("Color difference")+"  ·  RGB",Content=result,
                    Margin=new Thickness(0,12,0,6),Foreground=Color("#4936A2") };
                phoneActions.Children.Add(cameraDetails);
                phoneActions.Children.Add(linkState);
                phoneActions.Children.Add(buttons);
                var optionsBody=new StackPanel();
                optionsBody.Children.Add(addresses);
                connect.HorizontalAlignment=HorizontalAlignment.Left;
                optionsBody.Children.Add(connect);
                sessionOptions=new Expander { Header=L.Text("Session options"),Content=optionsBody,
                    Margin=new Thickness(0,12,0,0),Foreground=Color("#4936A2") };
                phoneActions.Children.Add(sessionOptions);
                privacy=Note(L.Text("Use trusted Wi-Fi. Local HTTP is unencrypted. Photos stay on your phone. The phone sends RGB values, measurement and attempt IDs."),12);
                privacy.Margin=new Thickness(0,12,0,0);
                phoneActions.Children.Add(privacy);
                toolBody.Children.Add(phoneActions);
            }

            // A batch belongs to the immutable local numbering of this session.
            // Validate all pairs before allowing the first suggestion through.
            internal static int[][] SplitReadings(int[] values,int count)
            {
                if (count<2 || count>PhoneSession.MaxScreens || values==null || values.Length!=3*count) return null;
                var pairs=new int[count-1][];
                for (int i=1;i<count;i++) {
                    var pair=new int[6];
                    Array.Copy(values,pair,3);
                    Array.Copy(values,3*i,pair,3,3);
                    if (ColorMatch.Photo(pair)==null) return null;
                    pairs[i-1]=pair;
                }
                return pairs;
            }

            bool ReceiveScreens(int[] values,int round)
            {
                if (round!=trial.Round || values==null) return false;
                // The countdown concerns only the monitor being previewed.
                if (trial.State==RgbTrial.Phase.Preview)
                    return values.Length==6 && trial.ReceiveRound(values,round);
                if (!ReadyForMatch() || trial.Camera!=null || readings!=null) return false;
                var batch=SplitReadings(values,phoneScreens.Count);
                if (batch==null) return false;
                readings=batch;
                if (trial.ReceiveRound(batch[phoneNumber-2],round)) return true;
                readings=null;
                return false;
            }

            void SwitchScreen(int number)
            {
                if (phone==null || !phone.Active || !HasPair() || trial.Busy || trial.State==RgbTrial.Phase.Preview ||
                    number<2 || number>phoneScreens.Count || number==phoneNumber) return;
                var batch=readings;
                var round=trial.Round+1;
                trial.Stop();
                phoneNumber=number;
                target=phoneScreens[number-1].Copy();
                targetName.Text="№"+number+"  "+ui.DisplayName(target);
                FillChoices(phoneScreens[0]);
                trial=createTrial(target,round);
                var selected=trial;
                trial.Read(delegate {
                    if (selected!=trial || batch==null || readings!=batch || phone==null || !phone.Active || !HasPair()) return;
                    if (trial.NeedsCustomPreset) { RevealPhone(); return; }
                    if (trial.ReceiveRound(batch[number-2],round)) RevealPhone();
                });
            }

            string ScreenStage()
            {
                string state=trial.PhoneStage();
                if (state==null || phoneScreens.Count<2) return null;
                return String.Format(CultureInfo.InvariantCulture,"{0} seq {1} {2} {3}",
                    state,phoneScreens.Count,phoneNumber,phoneScreens[0].BuiltIn?1:0);
            }

            // Pair on the first available LAN on entry. Preserve an explicit
            // choice across adapter reordering. If it vanished, require another
            // click rather than silently binding a different network.
            internal static PhoneSession.Adapter RefreshAddresses(ComboBox picker,PhoneSession.Adapter[] available)
            {
                var previous=picker.SelectedItem as PhoneSession.Adapter;
                picker.Items.Clear();
                foreach (var ip in available) picker.Items.Add(ip);
                if (available.Length==0) return null;
                int index=previous==null ? 0 : Array.IndexOf(available,previous);
                picker.SelectedIndex=Math.Max(0,index);
                return index<0 ? null : available[index];
            }

            void PairingFailed()
            {
                Update();
                instructions.Text=L.Text("No local connection. Check Wi-Fi and start a new session.");
                instructions.Visibility=Visibility.Visible;
                instructions.BringIntoView();
            }

            async void ConnectPhone()
            {
                if (pairing!=null || !HasPair() || !ReadyForMatch() || mode!=MatchMode.Phone ||
                    trial.NeedsCustomPreset) return;
                var attempt=pairing=new CancellationTokenSource();
                var cancelled=attempt.Token;
                var selected=trial;
                var preferred=addresses.SelectedItem as PhoneSession.Adapter;
                int count=phoneScreens.Count;
                var dispatcher=Body.Dispatcher;
                PhoneSession.Adapter[] available=new PhoneSession.Adapter[0];
                PhoneSession.Adapter address=null;
                PhoneSession session=null;
                ImageSource image=null;
                prepareTimeout.Start();
                Update();
                // Enumerating adapters and binding can stall during a network
                // change. The dispatcher must remain free to cancel or close.
                try {
                    await Task.Run(delegate {
                        available=PhoneSession.Addresses();
                        address=preferred ?? available.FirstOrDefault();
                        if (cancelled.IsCancellationRequested || address==null || !available.Contains(address)) return;
                        session=new PhoneSession(address,(values,round)=>{
                            if (dispatcher.HasShutdownStarted) return false;
                            return dispatcher.Invoke(new Func<bool>(()=>{
                                if (session==null || phone!=session || !session.Active || !HasPair()) return false;
                                lastPhoneContact.Restart();
                                bool ok=ReceiveScreens(values,round);
                                if (ok) RevealPhone();
                                return ok;
                            }));
                        },()=>{
                            if (dispatcher.HasShutdownStarted) return null;
                            return dispatcher.Invoke(new Func<string>(()=>{
                                if (session==null || phone!=session || !session.Active || !HasPair()) return null;
                                lastPhoneContact.Restart();
                                return ScreenStage();
                            }));
                        },count);
                        cancelled.Register(session.Dispose);
                        if (!cancelled.IsCancellationRequested) image=PairingQr.Image(session.Url);
                    });
                } catch (SystemException) { image=null; }
                finally { attempt.Dispose(); }
                if (pairing!=attempt) {
                    if (session!=null) session.Dispose();
                    return;
                }
                pairing=null;
                prepareTimeout.Stop();
                if (selected!=trial || !HasPair() || !ReadyForMatch() || mode!=MatchMode.Phone) {
                    if (session!=null) session.Dispose();
                    if (!disposed) Update();
                    return;
                }
                if (!Object.Equals(RefreshAddresses(addresses,available),address) ||
                    session==null || !session.Active || image==null) {
                    if (session!=null) session.Dispose();
                    PairingFailed();
                    return;
                }
                // Build the replacement first. Keep the previous session on
                // failure, and never discard a measurement when rotating a QR.
                var previous=phone;
                phone=session;
                phoneAddress=address;
                if (previous!=null) previous.Dispose();
                lastPhoneContact.Reset();
                qr.Source=image;
                sessionOptions.IsExpanded=false;
                charts.PinPhone(true);
                watchSession.Start();
                Update();
                RevealPhone();
            }

            void EndPhone(bool expired)
            {
                CancelPairing();
                watchSession.Stop();
                charts.PinPhone(false);
                var old=phone;
                phone=null;
                phoneAddress=null;
                if (old!=null) old.Dispose();
                if (qr!=null) qr.Source=null;
                readings=null;
                trial.CancelPhoto();
                if (disposed || mode!=MatchMode.Phone) return;
                instructions.Text=expired && old!=null && old.Expired ? L.Text("This QR code has expired. Create a new one.") :
                    expired ? L.Text("No local connection. Check Wi-Fi and start a new session.") :
                    L.Text("Start the phone session again if the page expires.");
                Update();
            }

            void ProfilePanel()
            {
                int token=generation;
                Panel source=choices[reference.SelectedIndex];
                var dispatcher=Body.Dispatcher;
                var info=Note(L.Text("Checking…"),13);
                toolBody.Children.Add(info);
                // Parsing local profiles can block on disk. Ignore a late result
                // if the user switched displays or closed the tool.
                Task.Run(delegate {
                    var a=ColorSources.Profile(source);
                    var b=ColorSources.Profile(target);
                    if (dispatcher.HasShutdownStarted) return;
                    dispatcher.BeginInvoke(new Action(delegate {
                        if (token!=generation || !HasPair() || mode!=MatchMode.Profile) return;
                        info.Text=L.Text("ICC estimate only. Profiles may not reflect current monitor settings.");
                        AddProfile(L.Text("Reference screen"),a);
                        AddProfile(L.Text("Adjusted screen"),b);
                        var match=ColorMatch.Profiles(a.WhiteRgb,b.WhiteRgb);
                        if (match==null) {
                            toolBody.Children.Add(Note(L.Text("Insufficient profile data for a correction."),13));
                            return;
                        }
                        toolBody.Children.Add(Note(L.Text("Color difference")+"   "+Score(match)+"   ·   "+
                            L.Text("Relative RGB differences are approximate. Lower is better."),13));
                        var use=Make(L.Text("Use ICC estimate"),delegate {
                            if (!ReadyForMatch() || !HasPair() || token!=generation) return;
                            // ICC data is static. Reopening the tool must never
                            // compound a previous estimate on the same panel.
                            var suggestion=match.Suggest(trial.History.Original);
                            if (suggestion.Same(trial.History.Original)) {
                                status.Text=L.Text("No adjustment needed at this precision.");
                                return;
                            }
                            trial.Edit(suggestion);
                            status.Text=trial.CanPreview ? L.Text("Review the RGB suggestion on this PC before previewing.") :
                                L.Text("No adjustment needed at this precision.");
                        });
                        use.IsEnabled=ReadyForMatch();
                        toolBody.Children.Add(use);
                    }));
                });
            }

            void AddProfile(string title,ColorProfile profile)
            {
                var t=Note(title+"   ·   "+profile.Name,13);
                t.Margin=new Thickness(0,7,0,2);
                t.FontWeight=FontWeights.SemiBold;
                toolBody.Children.Add(t);
                toolBody.Children.Add(Note(L.Text("White point")+"  xy   "+profile.White,13));
                if (profile.Matrix && profile.Primaries.Length>0) {
                    var primaries=Note(profile.Primaries,12);
                    primaries.FlowDirection=FlowDirection.LeftToRight;
                    toolBody.Children.Add(primaries);
                }
            }

            void PixelPanel()
            {
                toolBody.Children.Add(Note(L.Text("Digital pixels only. The eyedropper cannot measure the light from a display."),13));
                for (int i=0;i<2;i++) {
                    int index=i;
                    string caption=index==0 ? L.Text("Pick reference") : L.Text("Pick target");
                    var row=new WrapPanel();
                    row.Children.Add(Make(caption,()=>StartPick(index)));
                    chips[i]=new Border { Width=23,Height=23,Margin=new Thickness(3,6,7,0),CornerRadius=new CornerRadius(5),
                        BorderBrush=Color("#606880"),BorderThickness=new Thickness(1) };
                    row.Children.Add(chips[i]);
                    codes[i]=Note("—",13);
                    codes[i].FlowDirection=FlowDirection.LeftToRight;
                    codes[i].Margin=new Thickness(0,6,0,0);
                    row.Children.Add(codes[i]);
                    toolBody.Children.Add(row);
                }
                pickHelp=Note("",13);
                pickHelp.Margin=new Thickness(0,6,0,0);
                toolBody.Children.Add(pickHelp);
            }

            void StartPick(int index)
            {
                if (!HasPair()) return;
                picking=index==0 ? choices[reference.SelectedIndex] : target;
                countdown=4;
                pickHelp.Text=L.Text("Move the pointer to the selected screen. Sampling in")+" "+countdown+" "+L.Text("s");
                capture.Stop();
                capture.Start();
            }

            void CancelPick()
            {
                capture.Stop();
                picking=null;
                pickHelp.Text="";
            }

            void CaptureTick()
            {
                if (picking==null || !HasPair() || !dialog.IsActive) { CancelPick(); return; }
                if (--countdown>0) {
                    pickHelp.Text=L.Text("Move the pointer to the selected screen. Sampling in")+" "+countdown+" "+L.Text("s");
                    return;
                }
                int index=picking==target ? 1 : 0;
                var rgb=ColorSources.Pick(picking);
                CancelPick();
                if (rgb==null) {
                    pickHelp.Text=L.Text("Selected screen unavailable");
                    return;
                }
                chips[index].Background=new SolidColorBrush(System.Windows.Media.Color.FromRgb(
                    (byte)rgb[0],(byte)rgb[1],(byte)rgb[2]));
                codes[index].Text=String.Format(CultureInfo.InvariantCulture,"#{0:X2}{1:X2}{2:X2}   ·   {0}, {1}, {2}",
                    rgb[0],rgb[1],rgb[2]);
            }
        }
    }
}
