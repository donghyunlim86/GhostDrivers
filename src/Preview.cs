// 개발용 화면 캡처.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GhostDrivers
{
#if PREVIEW
    // 개발용: 화면을 PNG로 저장 (빌드 시 /define:PREVIEW 일 때만 포함, 배포용 exe 에는 들어가지 않음)
    // 사용법: GhostDrivers.exe --preview 저장할.png [devices|apps|drivers|settings|confirm|collapsed|done|gallery] [dark]
    static class Preview
    {
        public static int Run(Application app, Window window, MainModel model, string[] args,
                              List<string> excludeClass, List<string> excludeName)
        {
            string mode = args.Length >= 3 ? args[2] : "devices";
            ScanResult result = DeviceScanner.Scan();
            if (result.Ghosts.Count == 0) AddSamples(result);
            if (mode == "apps" && !result.Candidates.Any(c => c.App != null && !c.AppShared)) AddAppSamples(result);
            model.Load(result, excludeClass, excludeName);
            model.IsBusy = false;

            // start: 검사 전 홈, scanning: 첫 검사 중, home: 검사 후 홈, rescanning: 다시 검사 중
            model.HasScanned = mode != "start" && mode != "scanning";
            model.IsBusy = model.IsScanning = mode == "scanning" || mode == "rescanning";
            if (mode == "rescanning") model.ResetScan();
            if (mode == "scanning")
            {
                model.ResetScan();
                ScanProgress progress = new ScanProgress();
                progress.Step = ScanProgress.Devices;
                progress.Done = 212;
                progress.Total = 468;
                progress.Found = 61;
                progress.Current = "Intel(R) USB 3.0 eXtensible Host Controller - 1.0 (Microsoft)";
                model.ApplyScanProgress(progress);
            }
            bool dark = args.Length >= 4 && args[3] == "dark";
            SetUpMode(window, model, mode);

            // 화면 밖에서 띄워 그리기만 함
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = -10000;
            window.Top = -10000;
            window.ShowActivated = false;
            window.Show();
            Fluent.ForceTheme(dark);
#if GALLERY
            if (mode == "gallery")
            {
                ResourceDictionary all = new ResourceDictionary();
                foreach (ResourceDictionary merged in window.Resources.MergedDictionaries)
                    all.MergedDictionaries.Add(merged);
                foreach (object key in window.Resources.Keys)
                    all[key] = window.Resources[key];
                window.Content = Gallery.Build(all);
                window.Width = 560;
                window.Height = 300;
            }
#endif
            window.UpdateLayout();
            window.Dispatcher.Invoke(new Action(() => { }), System.Windows.Threading.DispatcherPriority.ContextIdle);

            double scale = mode == "gallery" ? 2 : 1.25;
            SavePng(window, scale, args[1]);
            window.Close();
            return 0;
        }

        // 이 PC 에 유령 장치가 없을 때 화면 확인용 예시
        static void AddSamples(ScanResult result)
        {
            string[] names = { "Logitech Wireless Mouse", "Samsung SSD T7", "Realtek USB GbE Family Controller", "Xbox Wireless Controller" };
            string[] classes = { "Mouse", "DiskDrive", "Net", "Mouse" };
            int[] days = { 800, 0, 95, -1 };
            for (int i = 0; i < names.Length; i++)
                result.Ghosts.Add(new GhostDevice { InstanceId = "SAMPLE\\" + i, Name = names[i], ClassName = classes[i], InfName = "oem" + (900 + i) + ".inf", Provider = "Vendor",
                                                    LastSeen = days[i] < 0 ? (DateTime?)null : DateTime.Now.AddDays(-days[i]) });
            string[] infs = { "nvlt.inf", "rtux64w10.inf", "dc1-controller.inf" };
            long[] sizes = { 1400L << 20, 12L << 20, 300L << 10 };
            for (int i = 0; i < infs.Length; i++)
                result.Candidates.Add(new OemPackage { InfName = "oem" + (902 + i) + ".inf", OriginalInf = infs[i], Provider = "Vendor", ClassName = i == 0 ? "Display" : "Net", Version = "1.2.3", Size = sizes[i], IsOldVersion = i == 0 });
        }

        // 이 PC 에 드라이버를 남긴 앱이 없을 때 앱 탭 확인용 예시
        static void AddAppSamples(ScanResult result)
        {
            string[][] apps = {
                new[] { "Intel(R) Rapid Storage Technology", "Intel Corporation", "17.8.0.1065", "iastorac.inf", "SCSIAdapter" },
                new[] { "Realtek Audio Driver", "Realtek Semiconductor Corp.", "6.0.9088.1", "hdxrt.inf", "MEDIA" },
            };
            for (int i = 0; i < apps.Length; i++)
            {
                InstalledApp app = new InstalledApp { Name = apps[i][0], Publisher = apps[i][1], Version = apps[i][2], KeyPath = "SAMPLE\\" + i };
                result.Candidates.Add(new OemPackage { InfName = "oem" + (950 + i) + ".inf", OriginalInf = apps[i][3], Provider = apps[i][1],
                                                       ClassName = apps[i][4], Version = apps[i][2], Size = (40L + i * 25) << 20, App = app });
            }
        }

        static void SetUpMode(Window window, MainModel model, string mode)
        {
            // start·scanning·home 은 홈 화면, 나머지는 장치 탭에서 시작
            if (mode != "start" && mode != "scanning" && mode != "rescanning" && mode != "home")
                ((RadioButton)window.FindName("NavDevices")).IsChecked = true;
            if (mode == "drivers")
            {
                ((RadioButton)window.FindName("NavDrivers")).IsChecked = true;
                model.SetAllDrivers(true);
            }
            if (mode == "apps")
                ((RadioButton)window.FindName("NavApps")).IsChecked = true;
            if (mode == "settings-winget")
            {
                Updater.AppPath = @"C:\Users\a\AppData\Local\Microsoft\WinGet\Packages\donghyunlim86.GhostDrivers\GhostDrivers.exe";
                App.ShowUpdateManager();
                mode = "settings";
            }
            if (mode == "settings")
            {
                ((RadioButton)window.FindName("NavSettings")).IsChecked = true;
                model.RestorePoint = true;
            }
            if (mode == "result" || mode == "result-failed")
            {
                System.Collections.Generic.List<ResultItem> items = model.AllDevices.Select(d => new ResultItem { Glyph = ClassCatalog.Glyph(d.Source.ClassName), Name = d.Name, Note = ClassCatalog.DisplayName(d.Source.ClassName) }).ToList();
                if (mode == "result-failed")
                {
                    items[1].Failed = true;
                    items[1].Note = DeviceScanner.DescribeError(5);
                }
                App.ShowResult(items, Loc.T("ResultTitle", Loc.N("DoneDevices", items.Count(i => !i.Failed)) + (mode == "result" ? "" : Loc.T("DoneFailed", 1))), null);
            }
            if (mode == "rescanned") model.SetRescanNote(Loc.T("RescanSame"), "Done");
            if (mode == "about" || mode == "thanks")
            {
                if (mode == "thanks") model.AboutMood = GhostMood.Thankful;
                ((RadioButton)window.FindName("NavSettings")).IsChecked = true;
                ((ScrollViewer)window.FindName("SettingsPage")).ScrollToEnd();
            }
            if (mode.StartsWith("update-"))
            {
                ((RadioButton)window.FindName("NavHome")).IsChecked = true;
                model.UpdateDetail = "1.3.0";
                model.UpdatePercent = 62;
                model.Update = (UpdateState)Enum.Parse(typeof(UpdateState), mode.Substring(7), true);
            }
            if (mode == "excludes")
            {
                ((RadioButton)window.FindName("NavSettings")).IsChecked = true;
                typeof(App).GetMethod("EditExcludes", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
            }
            if (mode == "confirm")
            {
                model.RestorePoint = true;
                model.SetAllDevices(true);
                typeof(App).GetMethod("AskConfirm", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
            }
            if (mode == "confirm-drivers")
            {
                // 유령 장치가 쓰는 드라이버와 옛 버전을 섞어 몇 개 고름
                ((RadioButton)window.FindName("NavDrivers")).IsChecked = true;
                model.RestorePoint = true;
                foreach (DriverItem driver in model.Drivers.Where(d => d.Users.Count > 0).Take(2)
                                              .Concat(model.Drivers.Where(d => d.IsOldVersion).Take(1)))
                    driver.IsChecked = true;
                typeof(App).GetMethod("AskConfirm", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
            }
            if (mode == "renumber" || mode == "confirm-renumber")
            {
                // 이 PC 의 실제 결과에 화면 확인용 예시 두 개를 더함 (같은 장치 2개 연결, 시스템 장치)
                NumberedDevice audio = new NumberedDevice();
                audio.InstanceId = "USB\\VID_0D8C&PID_0014\\PREVIEW"; audio.ClassName = "MEDIA";
                audio.Name = "USB Audio Device #3"; audio.BaseName = "USB Audio Device"; audio.Number = 3; audio.NewNumber = 2;
                NumberedDevice disk = new NumberedDevice();
                disk.InstanceId = "PCI\\PREVIEW"; disk.ClassName = "SCSIAdapter";
                disk.Name = "Standard NVM Express Controller #2"; disk.BaseName = "Standard NVM Express Controller"; disk.Number = 2; disk.NewNumber = 1;
                disk.Blocked = true;
                foreach (NumberedDevice extra in new[] { audio, disk })
                {
                    RenumberItem item = new RenumberItem();
                    item.Owner = model;
                    item.Source = extra;
                    if (extra == audio && model.AllDevices.Count > 0) item.Ghosts.Add(model.AllDevices[0]);
                    model.Renumbers.Add(item);
                }
                // Windows 가 붙이는 이름 (언어마다 다름)
                Dictionary<string, string> networks = new Dictionary<string, string> {
                    { "ko", "네트워크" }, { "ja", "ネットワーク" }, { "zh-Hans", "网络" }, { "zh-Hant", "網路" }, { "de", "Netzwerk" },
                    { "es", "Red" }, { "fr", "Réseau" }, { "pt-BR", "Rede" }, { "ru", "Сеть" } };
                string network;
                if (!networks.TryGetValue(Loc.Language, out network)) network = "Network";
                model.Networks.Add(new NumberItem { Owner = model, Network = new NetworkName {
                    Name = network + " 2", NewName = network, IsConnected = true } });
                model.Networks.Add(new NumberItem { Owner = model, Network = new NetworkName {
                    Name = network + " 3", LastSeen = DateTime.Today.AddDays(-800) } });
                model.Networks[0].IsChecked = true;
                model.RefreshTexts();   // 개수 다시 그리기
                ((RadioButton)window.FindName("NavRenumber")).IsChecked = true;
                if (model.Renumbers.Count > 0) model.Renumbers[0].IsChecked = true;
                if (mode == "confirm-renumber")
                    typeof(App).GetMethod("AskConfirm", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
            }
            if (mode == "traces" || mode == "confirm-traces")
            {
                // 이 PC 에 없을 때를 위한 예시
                ScanResult sample = new ScanResult();
                sample.Filters.Add(new FilterEntry { ClassKey = "{SAMPLE}", ClassName = "CDROM", ValueName = "UpperFilters", Service = "GEARAspiWDM" });
                sample.ComPorts.AddRange(new[] { 3, 7 });
                model.Load(sample, new string[0], new string[0]);
                ((RadioButton)window.FindName("NavTraces")).IsChecked = true;
                foreach (NumberItem item in model.TraceItems) item.IsChecked = mode == "confirm-traces" || item.Port > 0;
                if (mode == "confirm-traces")
                    typeof(App).GetMethod("AskConfirm", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
            }
            if (mode == "collapsed")
            {
                foreach (GroupItem group in model.Groups)
                    group.IsExpanded = false;
            }
            if (mode == "done")
            {
                // 세 개 중 하나꼴로 실패한 모습
                int index = 0;
                foreach (DeviceItem device in model.AllDevices.Take(6))
                {
                    bool failed = index % 3 == 2;
                    index++;
                    device.SetStatus(failed ? "Failed" : "Removed", failed ? Loc.T("ErrInUse") : Loc.T("StatusRemoved"));
                }
                model.DropRemoved();   // 실제 제거 후와 같이: 지운 건 빠지고 실패한 것만 남음
                model.StatusText = Loc.T("Done", Loc.N("DoneDevices", 4) + Loc.T("DoneFailed", 2)) + Loc.T("DoneLog", "GhostDrivers_20261209_120000.log");
            }
        }

        static void SavePng(Window window, double scale, string path)
        {
            FrameworkElement root = (FrameworkElement)window.Content;
            int width = (int)(root.ActualWidth * scale);
            int height = (int)(root.ActualHeight * scale);
            RenderTargetBitmap bitmap = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);

            // 창 배경을 먼저 칠해야 투명하게 저장되지 않음
            DrawingVisual background = new DrawingVisual();
            using (DrawingContext context = background.RenderOpen())
                context.DrawRectangle(window.Background, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
            bitmap.Render(background);
            bitmap.Render(root);

            PngBitmapEncoder encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (FileStream file = File.Create(path)) encoder.Save(file);
        }
    }
#endif
}
