// 프로그램 시작점과 화면 동작(버튼 클릭 등) 연결.
// 화면 모양은 MainWindow.xaml, 색상은 Theme.Light.xaml / Theme.Dark.xaml 에 있습니다.
// exe 옆에 같은 이름의 .xaml 파일이 있으면 그 파일을 우선 사용합니다(빌드 없이 디자인 수정 가능).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

[assembly: AssemblyVersion("1.0.0")]
[assembly: AssemblyTitle("Ghost Drivers")]

namespace GhostDrivers
{
    static class App
    {
        static Window window;
        static MainModel model = new MainModel();
        static List<string> excludeClass = new List<string>();
        static List<string> excludeName = new List<string>();

        [STAThread]
        static int Main(string[] args)
        {
            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            app.DispatcherUnhandledException += (s, e) =>
            {
                MessageBox.Show(e.Exception.Message, "Ghost Drivers 오류", MessageBoxButton.OK, MessageBoxImage.Error);
                e.Handled = true;
            };

            LoadConfig();
            try { window = LoadWindow(); }
            catch (Exception ex)
            {
                MessageBox.Show("MainWindow.xaml 을 읽지 못했습니다.\n\n" + ex.Message, "Ghost Drivers", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
            window.DataContext = model;
            Fluent.Attach(window);
            AppIcon.Attach(window, "TitleIcon", "AboutIcon");
            Wire();

#if PREVIEW
            if (args.Length >= 2 && args[0] == "--preview") return Preview.Run(app, window, model, args, excludeClass, excludeName);
#endif
            window.Loaded += async (s, e) => await Rescan();
            return app.Run(window);
        }

        // ── 화면 불러오기 ─────────────────────────────

        static Window LoadWindow()
        {
            string external = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "MainWindow.xaml");
            Stream s = File.Exists(external)
                ? File.OpenRead(external)
                : Assembly.GetExecutingAssembly().GetManifestResourceStream("MainWindow.xaml");
            using (s) return (Window)XamlReader.Load(s);
        }

        static T Find<T>(string name) where T : class
        {
            T el = window.FindName(name) as T;
            if (el == null) throw new InvalidOperationException("MainWindow.xaml 에 x:Name=\"" + name + "\" 요소가 없습니다.");
            return el;
        }

        static void Wire()
        {
            Find<TextBox>("SearchBox").TextChanged += (s, e) =>
            {
                model.ApplyFilter(((TextBox)s).Text);
                if (Find<RadioButton>("NavSettings").IsChecked == true) Find<RadioButton>("NavDevices").IsChecked = true;
            };
            Find<RadioButton>("NavDevices").Checked += (s, e) => ShowPage("DevicesPage");
            Find<RadioButton>("NavApps").Checked += (s, e) => ShowPage("AppsPage");
            Find<RadioButton>("NavDrivers").Checked += (s, e) => ShowPage("DriversPage");
            Find<RadioButton>("NavSettings").Checked += (s, e) => ShowPage("SettingsPage");
            Find<Button>("DevSelectAll").Click += (s, e) => model.SetAllDevices(true);
            Find<Button>("DevSelectNone").Click += (s, e) => model.SetAllDevices(false);
            Find<Button>("AppSelectAll").Click += (s, e) => model.SetAllApps(true);
            Find<Button>("AppSelectNone").Click += (s, e) => model.SetAllApps(false);
            Find<Button>("DrvSelectAll").Click += (s, e) => model.SetAllDrivers(true);
            Find<Button>("DrvSelectNone").Click += (s, e) => model.SetAllDrivers(false);
            Find<Button>("RescanButton").Click += async (s, e) => await Rescan();
            Find<Button>("RemoveButton").Click += (s, e) => AskConfirm();
            Find<Button>("ConfirmCancel").Click += (s, e) => Find<FrameworkElement>("ConfirmOverlay").Visibility = Visibility.Collapsed;
            Find<Button>("ConfirmOk").Click += async (s, e) =>
            {
                Find<FrameworkElement>("ConfirmOverlay").Visibility = Visibility.Collapsed;
                await RemoveSelected();
            };
            model.PropertyChanged += (s, e) => { if (e.PropertyName == "ContentState") UpdateStatePanel(); };
            ShowPage("DevicesPage");
        }

        public static void ShowPage(string page)
        {
            foreach (string p in new[] { "DevicesPage", "AppsPage", "DriversPage", "SettingsPage" })
                Find<FrameworkElement>(p).Visibility = p == page ? Visibility.Visible : Visibility.Collapsed;
            currentPage = page;
            Find<FrameworkElement>("ActionBar").Visibility = page == "SettingsPage" ? Visibility.Collapsed : Visibility.Visible;
            UpdateStatePanel();
        }

        static string currentPage;

        // '검사 중'은 장치·앱·드라이버 화면 모두, '유령 장치 없음'은 장치 화면에서만 표시
        static void UpdateStatePanel()
        {
            bool show = currentPage == "DevicesPage" || ((currentPage == "DriversPage" || currentPage == "AppsPage") && model.ContentState == "Loading");
            Find<FrameworkElement>("StatePanel").Opacity = show ? 1 : 0;
        }

        // ── 동작 ─────────────────────────────────────

        static async Task Rescan()
        {
            model.IsBusy = true;
            model.ContentState = "Loading";
            model.Summary = "장치를 검사하는 중…";
            model.StatusText = "";
            try
            {
                ScanResult r = await Task.Run(() => DeviceScanner.Scan());
                model.Load(r, excludeClass, excludeName);
                model.ApplyFilter(Find<TextBox>("SearchBox").Text);
            }
            catch (Exception ex)
            {
                model.Summary = "검사 실패: " + ex.Message;
            }
            finally { model.IsBusy = false; }
        }

        static void AskConfirm()
        {
            int dv = model.SelectedDeviceCount, ap = model.SelectedAppCount, dr = model.SelectedDriverCount;
            if (dv == 0 && ap == 0 && dr == 0) return;
            List<string> lines = new List<string>();
            if (dv > 0) lines.Add("유령 장치 " + dv + "개의 등록 정보를 삭제합니다.");
            if (ap > 0) lines.Add("앱 " + ap + "개를 제거합니다: " + string.Join(", ", model.Apps.Where(a => a.IsChecked && a.CanEdit).Select(a => a.Name)) +
                                  ". 앱의 제거 창이 뜰 수 있고, 제거가 안 되면 강제로 정리할지 다시 묻습니다.");
            if (dr > 0) lines.Add("드라이버 패키지 " + dr + "개를 드라이버 저장소에서 삭제합니다. 해당 장치를 다시 연결하면 드라이버를 새로 설치해야 할 수 있습니다.");
            lines.Add("이 작업은 되돌릴 수 없습니다." + (model.RestorePoint ? " 시작 전에 복원 지점을 만듭니다." : ""));
            Find<TextBlock>("ConfirmTitle").Text = model.ActionText + "할까요?";
            Find<TextBlock>("ConfirmMessage").Text = string.Join("\n\n", lines);
            Find<FrameworkElement>("ConfirmOverlay").Visibility = Visibility.Visible;
        }

        static async Task RemoveSelected()
        {
            List<DeviceItem> devices = model.AllDevices.Where(d => d.IsPendingRemoval).ToList();
            List<AppItem> apps = model.Apps.Where(a => a.IsChecked && a.CanEdit).ToList();
            List<DriverItem> drivers = model.Drivers.Where(d => d.IsChecked && d.CanEdit).ToList();
            int total = devices.Count + apps.Count + drivers.Count, done = 0;
            int removed = 0, failed = 0, drvDeleted = 0, drvFailed = 0, appRemoved = 0, appFailed = 0;
            string infDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF");
            StreamWriter log = model.WriteLog ? OpenLog() : null;

            model.IsBusy = true;
            try
            {
                if (model.RestorePoint)
                {
                    model.StatusText = "시스템 복원 지점을 만드는 중… (1분 정도 걸릴 수 있음)";
                    string err = await Task.Run(() => DeviceScanner.CreateRestorePoint());
                    if (err != null && !Confirm(err + "\n\n복원 지점 없이 계속할까요?")) { model.StatusText = "취소했습니다."; return; }
                }

                foreach (DeviceItem d in devices)
                {
                    model.StatusText = "제거 중: " + d.Name;
                    string id = d.InstanceId;
                    int rc = await Task.Run(() => DeviceScanner.Remove(id));
                    if (rc == 0) { removed++; d.SetStatus("Removed", "제거됨"); Log(log, "REMOVED", d.Source.ClassName, d.Name, id, ""); }
                    else { failed++; d.SetStatus("Failed", DeviceScanner.DescribeError(rc)); Log(log, "FAILED", d.Source.ClassName, d.Name, id, "0x" + rc.ToString("X")); }
                    model.Progress = 100.0 * ++done / total;
                }

                // ── 앱 ── 제거 프로그램 실행, 안 되면 (확인 후) 강제 정리
                foreach (AppItem a in apps)
                {
                    InstalledApp app = a.App;
                    model.StatusText = "앱 제거 중: " + app.Name + "  (제거 창이 뜨면 진행해 주세요)";
                    string detail = null;
                    bool ok = await Task.Run(() => AppLinker.Uninstall(app, out detail));
                    Log(log, ok ? "APP_UNINSTALLED" : "APP_UNINSTALL_FAILED", "", app.Name, app.KeyPath, detail ?? "");
                    if (ok) { appRemoved++; a.SetStatus("Removed", "제거됨"); }
                    else if (Confirm("'" + app.Name + "' 앱 제거가 끝나지 않았습니다." + (detail != null ? " (" + detail + ")" : "") +
                                     "\n\n강제로 정리할까요?\n· 이 앱의 폴더와 제거 프로그램 파일 삭제\n· 설치된 앱 목록에서 삭제\n· 이 앱이 설치한 드라이버 패키지 삭제\n\n되돌릴 수 없습니다."))
                    {
                        model.StatusText = "강제 정리 중: " + app.Name;
                        List<string> lines = await Task.Run(() => AppLinker.ForceClean(app));
                        foreach (string l in lines) Log(log, "APP_FORCE_CLEAN", "", app.Name, l, "");
                        appRemoved++; a.SetStatus("Removed", "강제 정리됨");
                        // 강제 정리 = 그 앱의 드라이버도 삭제 대상에 포함
                        foreach (DriverItem d in a.Drivers) if (d.CanEdit && !drivers.Contains(d)) { drivers.Add(d); total++; }
                    }
                    else { appFailed++; a.SetStatus("Failed", "제거 안 됨"); }

                    // 앱 제거로 드라이버도 사라졌으면 표시
                    foreach (DriverItem d in a.Drivers)
                        if (d.CanEdit && !File.Exists(Path.Combine(infDir, d.InfName)))
                        {
                            d.SetStatus("Removed", "앱과 함께 삭제됨");
                            Log(log, "DRIVER_DELETED_WITH_APP", "", d.Provider ?? "", d.InfName, "");
                            if (drivers.Remove(d)) total--;
                            drvDeleted++;
                        }
                    model.Progress = 100.0 * ++done / total;
                }

                // ── 드라이버 패키지 ──
                foreach (DriverItem dr in drivers)
                {
                    // 사용하던 장치 제거에 실패했으면 드라이버는 건너뜀
                    if (dr.Users.Any(u => u.Status != "Removed"))
                    {
                        drvFailed++; dr.SetStatus("Failed", "장치가 남아 있어 건너뜀");
                        model.Progress = 100.0 * ++done / total;
                        continue;
                    }
                    string inf = dr.InfName;
                    if (!File.Exists(Path.Combine(infDir, inf)))
                    {
                        drvDeleted++; dr.SetStatus("Removed", "이미 삭제됨");
                        model.Progress = 100.0 * ++done / total;
                        continue;
                    }

                    model.StatusText = "드라이버 삭제 중: " + dr.InfName;
                    int rc = await Task.Run(() => DeviceScanner.DeleteDriverPackage(inf));
                    if (rc == 0) { drvDeleted++; dr.SetStatus("Removed", "삭제됨"); Log(log, "DRIVER_DELETED", "", dr.Provider ?? "", inf + (dr.OriginalInf != null ? " (" + dr.OriginalInf + ")" : ""), ""); }
                    else { drvFailed++; dr.SetStatus("Failed", DeviceScanner.DescribeError(rc)); Log(log, "DRIVER_FAILED", "", dr.Provider ?? "", inf, "0x" + rc.ToString("X")); }
                    model.Progress = 100.0 * ++done / total;
                }

                StringBuilder sb = new StringBuilder("완료 — ");
                if (devices.Count > 0) sb.Append("장치 " + removed + "개 제거" + (failed > 0 ? ", " + failed + "개 실패" : ""));
                if (apps.Count > 0) sb.Append((sb.Length > 6 ? " · " : "") + "앱 " + appRemoved + "개 제거" + (appFailed > 0 ? ", " + appFailed + "개 실패" : ""));
                if (drvDeleted + drvFailed > 0) sb.Append((sb.Length > 6 ? " · " : "") + "드라이버 " + drvDeleted + "개 삭제" + (drvFailed > 0 ? ", " + drvFailed + "개 실패" : ""));
                if (log != null) sb.Append("   로그: " + Path.GetFileName(((FileStream)log.BaseStream).Name));
                model.StatusText = sb.ToString();
            }
            finally
            {
                if (log != null) log.Dispose();
                model.Progress = 0;
                model.IsBusy = false;
                model.OnSelectionChanged();
            }
        }

        static bool Confirm(string msg)
        {
            return MessageBox.Show(window, msg, "Ghost Drivers", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
        }

        // ── 로그 ─────────────────────────────────────

        static StreamWriter OpenLog()
        {
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GhostDrivers_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".log");
                StreamWriter w = new StreamWriter(path, false, new UTF8Encoding(true));
                w.WriteLine("# Ghost Drivers " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " on " + Environment.MachineName);
                w.WriteLine("# Result\tClass\tName\tInstanceId/Inf\tError");
                return w;
            }
            catch { return null; }
        }

        static void Log(StreamWriter w, params string[] cols) { if (w != null) { w.WriteLine(string.Join("\t", cols)); w.Flush(); } }

        // ── 설정 파일 (GhostDrivers.ini) ─────────────

        static void LoadConfig()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GhostDrivers.ini");
            if (!File.Exists(path)) return;
            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';' || line[0] == '[') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                string val = line.Substring(eq + 1).Trim();
                bool flag = val.Equals("true", StringComparison.OrdinalIgnoreCase) || val == "1" || val.Equals("yes", StringComparison.OrdinalIgnoreCase);
                List<string> list = val.Split(',').Select(x => x.Trim().Trim('"')).Where(x => x.Length > 0).ToList();
                switch (key)
                {
                    case "excludeclass": excludeClass.AddRange(list); break;
                    case "excludename": excludeName.AddRange(list); break;
                    case "restorepoint": model.RestorePoint = flag; break;
                    case "log": model.WriteLog = flag; break;
                }
            }
        }
    }

#if PREVIEW
    // 개발용: 화면을 PNG로 저장 (빌드 시 /define:PREVIEW 일 때만 포함, 배포용 exe 에는 들어가지 않음)
    static class Preview
    {
        public static int Run(Application app, Window w, MainModel m, string[] args, List<string> ec, List<string> en)
        {
            ScanResult r = DeviceScanner.Scan();
            m.Load(r, ec, en);
            m.IsBusy = false;
            string mode = args.Length >= 3 ? args[2] : "devices";
            bool dark = args.Length >= 4 && args[3] == "dark";
            if (mode == "drivers") { ((RadioButton)w.FindName("NavDrivers")).IsChecked = true; }
            if (mode == "apps") { ((RadioButton)w.FindName("NavApps")).IsChecked = true; }
            if (mode == "settings") { ((RadioButton)w.FindName("NavSettings")).IsChecked = true; m.RestorePoint = true; }
            if (mode == "confirm")
            {
                m.RestorePoint = true;
                typeof(App).GetMethod("AskConfirm", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
            }
            if (mode == "collapsed") foreach (GroupItem g in m.Groups) g.IsExpanded = false;
            if (mode == "done")
            {
                int i = 0;
                foreach (DeviceItem d in m.AllDevices.Take(6)) d.SetStatus(i++ % 3 == 2 ? "Failed" : "Removed", i % 3 == 0 ? "다른 장치가 사용 중" : "제거됨");
                m.StatusText = "완료 — 장치 4개 제거, 2개 실패   로그: GhostDrivers_20261209_120000.log";
            }
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Left = -10000; w.Top = -10000; w.ShowActivated = false;
            w.Show();
            Fluent.ForceTheme(dark);
#if GALLERY
            if (mode == "gallery")
            {
                ResourceDictionary all = new ResourceDictionary();
                foreach (ResourceDictionary md in w.Resources.MergedDictionaries) all.MergedDictionaries.Add(md);
                foreach (object k in w.Resources.Keys) all[k] = w.Resources[k];
                w.Content = Gallery.Build(all);
                w.Width = 560; w.Height = 300;
            }
#endif
            w.UpdateLayout();
            w.Dispatcher.Invoke(new Action(() => { }), System.Windows.Threading.DispatcherPriority.ContextIdle);

            FrameworkElement root = (FrameworkElement)w.Content;
            double scale = mode == "gallery" ? 2 : 1.25;
            RenderTargetBitmap bmp = new RenderTargetBitmap((int)(root.ActualWidth * scale), (int)(root.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
                dc.DrawRectangle(w.Background, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
            bmp.Render(dv);
            bmp.Render(root);
            PngBitmapEncoder enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (FileStream fs = File.Create(args[1])) enc.Save(fs);
            w.Close();
            return 0;
        }
    }
#endif
}
