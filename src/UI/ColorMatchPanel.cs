using System;
using System.Globalization;
using System.Net;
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
            PhoneSession phone;
            ComboBox addresses;
            Button connect, disconnect, again;
            Image qr;
            TextBlock instructions, result;
            readonly DispatcherTimer capture=new DispatcherTimer { Interval=TimeSpan.FromSeconds(1) };
            int countdown;
            Panel picking;
            TextBlock pickHelp;
            readonly Border[] chips=new Border[2];
            readonly TextBlock[] codes=new TextBlock[2];

            Border CreateMatchPanel()
            {
                var group=new StackPanel();
                group.Children.Add(Text("Color Match",15,true));
                phoneTab=Make(L.Text("Phone camera"),()=>SelectTool(MatchMode.Phone));
                pixelTab=Make(L.Text("Eyedropper"),()=>SelectTool(MatchMode.Pixel));
                iccTab=Make(L.Text("ICC profiles"),()=>SelectTool(MatchMode.Profile));
                tools.Children.Add(phoneTab);
                tools.Children.Add(pixelTab);
                tools.Children.Add(iccTab);
                group.Children.Add(tools);
                group.Children.Add(toolBody);
                toolBody.Margin=new Thickness(0,6,0,0);
                matchPanel=Row(group,true,10);
                matchPanel.Background=Color("#F6F6FB");
                matchPanel.Visibility=Visibility.Collapsed;
                watchSession.Tick+=delegate {
                    if (phone!=null && (!phone.Active || !HasPair())) EndPhone(true);
                };
                capture.Tick+=delegate { CaptureTick(); };
                return matchPanel;
            }

            bool HasPair()
            {
                return !disposed && !trial.Closing && dialog!=null && (dialog.IsVisible || charts.PhoneMinimized) &&
                    compare.IsChecked==true && Available() && reference.SelectedIndex>=0 &&
                    reference.SelectedIndex<choices.Count && CanUse(choices[reference.SelectedIndex]);
            }

            bool ReadyForMatch()
            {
                return trial.State==RgbTrial.Phase.Ready && !trial.Closing && trial.History.Previous==null;
            }

            void ResetMatch()
            {
                charts.PhonePattern(false);
                generation++;
                capture.Stop();
                picking=null;
                watchSession.Stop();
                var old=phone;
                phone=null;
                if (old!=null) old.Dispose();
                if (qr!=null) qr.Source=null;
                mode=MatchMode.None;
                if (matchPanel!=null) matchPanel.Visibility=Visibility.Collapsed;
                toolBody.Children.Clear();
                Accent(phoneTab,false);
                Accent(pixelTab,false);
                Accent(iccTab,false);
                trial.CancelPhoto();
            }

            void SelectTool(MatchMode next)
            {
                if (!HasPair() || trial.Busy || trial.State==RgbTrial.Phase.Preview) return;
                bool toggle=mode==next;
                ResetMatch();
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
            }

            void StartPreview()
            {
                if (!Available() || trial.Closing) return;
                if (phone!=null && (!HasPair() || !phone.Active || trial.Camera==null)) {
                    EndPhone(true);
                    return;
                }
                if (trial.Camera!=null && phone==null) return;
                trial.Preview();
            }

            void UpdateMatch(bool idle)
            {
                if (matchPanel==null) return;
                tools.IsEnabled=idle;
                toolBody.IsEnabled=idle || trial.State==RgbTrial.Phase.Preview;
                if (!idle && picking!=null) CancelPick();
                if (mode!=MatchMode.Phone) {
                    toolBody.IsEnabled=idle;
                    return;
                }
                bool active=phone!=null;
                var pair=trial.Camera;
                connect.IsEnabled=ReadyForMatch() && addresses.SelectedIndex>=0;
                connect.Visibility=active ? Visibility.Collapsed : Visibility.Visible;
                addresses.Visibility=active || addresses.Items.Count<2 ? Visibility.Collapsed : Visibility.Visible;
                disconnect.Visibility=active ? Visibility.Visible : Visibility.Collapsed;
                disconnect.IsEnabled=idle;
                again.Visibility=active && pair!=null && idle ? Visibility.Visible : Visibility.Collapsed;
                qr.Visibility=active && pair==null ? Visibility.Visible : Visibility.Collapsed;
                result.Visibility=active && pair!=null ? Visibility.Visible : Visibility.Collapsed;
                instructions.Visibility=active || instructions.Text.Length>0 ? Visibility.Visible : Visibility.Collapsed;
                if (!active) return;
                if (pair==null) {
                    instructions.Text=L.Text("Scan the QR code and open the link. Photograph both gray squares together. Click a frame to return here. Session duration is 10 minutes.");
                    return;
                }
                instructions.Text=L.Text("Relative RGB differences are approximate. Lower is better.");
                string score=L.Text("Before")+"  "+Score(pair.Before);
                if (pair.After!=null) score+="     "+L.Text("After")+"  "+Score(pair.After);
                result.Text=L.Text("Color difference")+"   ·   "+score+"\nRGB   "+Gains(pair.From)+"  →  "+Gains(pair.Proposal);
                if (trial.State==RgbTrial.Phase.Reverting && pair.After!=null && !pair.Improved)
                    status.Text=L.Text("No clear improvement. Reverting.");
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
                toolBody.Children.Add(Note(L.Text("Use trusted Wi-Fi only. Local HTTP is unencrypted. Only six RGB values are sent."),13));
                addresses=new ComboBox { Style=(Style)ui.Window.FindResource(typeof(ComboBox)),Margin=new Thickness(0,6,0,0),
                    FlowDirection=FlowDirection.LeftToRight };
                AutomationProperties.SetName(addresses,"IPv4");
                foreach (var address in PhoneSession.Addresses()) addresses.Items.Add(address);
                if (addresses.Items.Count>0) addresses.SelectedIndex=0;
                toolBody.Children.Add(addresses);
                var phoneActions=new StackPanel();
                var buttons=new WrapPanel();
                connect=Make(L.Text("Create QR code"),ConnectPhone);
                disconnect=Make(L.Text("End session"),()=>EndPhone(false));
                again=Make(L.Text("New comparison"),delegate {
                    if (phone==null || !phone.Active || !ReadyForMatch()) return;
                    trial.CancelPhoto();
                    Update();
                });
                Accent(connect,true);
                buttons.Children.Add(connect);
                buttons.Children.Add(again);
                buttons.Children.Add(disconnect);
                phoneActions.Children.Add(buttons);
                qr=new Image { Width=205,Height=205,Margin=new Thickness(0,6,0,0),
                    FlowDirection=FlowDirection.LeftToRight,SnapsToDevicePixels=true };
                RenderOptions.SetBitmapScalingMode(qr,BitmapScalingMode.NearestNeighbor);
                AutomationProperties.SetName(qr,L.Text("Phone camera"));
                phoneActions.Children.Add(qr);
                instructions=Note(addresses.Items.Count==0 ?
                    L.Text("No local connection. Check Wi-Fi and start a new session.") : "",13);
                instructions.Margin=new Thickness(0,6,0,0);
                phoneActions.Children.Add(instructions);
                result=Note("",14);
                result.Margin=new Thickness(0,6,0,0);
                result.FontWeight=FontWeights.SemiBold;
                result.Foreground=Color("#5A48C9");
                phoneActions.Children.Add(result);
                toolBody.Children.Add(phoneActions);
            }

            void ConnectPhone()
            {
                if (!HasPair() || !ReadyForMatch() || phone!=null || mode!=MatchMode.Phone) return;
                var address=addresses.SelectedItem as IPAddress;
                if (address==null) return;
                var dispatcher=Body.Dispatcher;
                PhoneSession session=null;
                try {
                    session=new PhoneSession(address,values=>{
                        if (dispatcher.HasShutdownStarted) return false;
                        return dispatcher.Invoke(new Func<bool>(()=>
                            session!=null && phone==session && session.Active && HasPair() &&
                            trial.ReceivePhoto(values)));
                    });
                    phone=session;
                    qr.Source=PairingQr.Image(phone.Url);
                    charts.PinPhone(true);
                    watchSession.Start();
                    Update();
                    qr.BringIntoView();
                } catch (SystemException) { EndPhone(true); }
            }

            void EndPhone(bool expired)
            {
                watchSession.Stop();
                charts.PinPhone(false);
                var old=phone;
                phone=null;
                if (old!=null) old.Dispose();
                if (qr!=null) qr.Source=null;
                trial.CancelPhoto();
                if (disposed || mode!=MatchMode.Phone) return;
                instructions.Text=expired ? L.Text("No local connection. Check Wi-Fi and start a new session.") :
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
