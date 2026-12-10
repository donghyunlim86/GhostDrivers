// 프로그램의 시작점. 창을 띄우고, 버튼·메뉴를 동작에 연결하고, 검사와 제거를 실행합니다.
// 화면 모양은 MainWindow.xaml, 색상은 Theme.Light.xaml / Theme.Dark.xaml 에 있습니다.
// exe 옆에 같은 이름의 .xaml 파일이 있으면 그 파일을 우선 사용합니다(빌드 없이 디자인 수정 가능).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

[assembly: AssemblyVersion("1.1.0")]
[assembly: AssemblyTitle("Ghost Drivers")]

namespace GhostDrivers
{
    static class App
    {
        // ── 상태 ─────────────────────────────────────────

        // 화면 이름 (MainWindow.xaml 의 x:Name)
        const string HomePage = "HomePage";
        const string DevicesPage = "DevicesPage";
        const string AppsPage = "AppsPage";
        const string DriversPage = "DriversPage";
        const string RenumberPage = "RenumberPage";
        const string TracesPage = "TracesPage";
        const string SettingsPage = "SettingsPage";
        static readonly string[] AllPages = { HomePage, DevicesPage, AppsPage, DriversPage, RenumberPage, TracesPage, SettingsPage };

        static Window window;
        static MainModel model = new MainModel();
        static List<string> excludeClass = new List<string>();
        static List<string> excludeName = new List<string>();
        static string currentPage;
        static string language;   // ini 에 없으면 Windows 표시 언어

        // ── 시작 ─────────────────────────────────────────

        [STAThread]
        static int Main(string[] args)
        {
            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            app.DispatcherUnhandledException += (s, e) =>
            {
                MessageBox.Show(e.Exception.Message, Loc.T("AppErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Error);
                e.Handled = true;
            };

            LoadConfig();
            if (!Loc.IsKnown(language)) language = null;
            Loc.Use(language ?? Loc.FromWindows(), null);

            // 명령이 있으면 창 없이 실행
            if (args.Length > 0 && args[0] != "--preview")
            {
                CommandLine command = CommandLine.Parse(args);
                if (command.Help) MessageBox.Show(CommandLine.Usage, "Ghost Drivers");
                return command.Help ? 0 : command.Run(model, excludeClass, excludeName);
            }

            try
            {
                window = LoadWindow();
            }
            catch (Exception ex)
            {
                MessageBox.Show(Loc.T("XamlLoadFailed", ex.Message),
                                "Ghost Drivers", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
            window.DataContext = model;
            Loc.Use(Loc.Language, window);
            Fluent.Attach(window);
            AppIcon.Attach(window, "TitleIcon", "AboutIcon");
            GhostIcon ghost = new GhostIcon();
            ghost.SetBinding(GhostIcon.ScanningProperty, "IsScanning");
            Find<Border>("StartIcon").Child = ghost;
            Wire();

#if PREVIEW
            if (args.Length >= 2 && args[0] == "--preview")
                return Preview.Run(app, window, model, args, excludeClass, excludeName);
#endif
            SaveSettingsOnChange();
            if (model.ScanOnStart) window.ContentRendered += async (s, e) => await Rescan();
            return app.Run(window);
        }

        // ── 설정 파일 (GhostDrivers.ini) ─────────────────

        static void LoadConfig()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GhostDrivers.ini");
            if (!File.Exists(path)) return;

            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = raw.Trim();
                // 빈 줄, 주석(# ;), [섹션] 줄은 건너뜀
                if (line.Length == 0 || line[0] == '#' || line[0] == ';' || line[0] == '[') continue;

                int equalsAt = line.IndexOf('=');
                if (equalsAt <= 0) continue;

                string key = line.Substring(0, equalsAt).Trim().ToLowerInvariant();
                string value = line.Substring(equalsAt + 1).Trim();
                bool flag = value.Equals("true", StringComparison.OrdinalIgnoreCase)
                         || value == "1"
                         || value.Equals("yes", StringComparison.OrdinalIgnoreCase);
                List<string> list = value.Split(',')
                                         .Select(x => x.Trim().Trim('"'))
                                         .Where(x => x.Length > 0)
                                         .ToList();
                switch (key)
                {
                    case "excludeclass": excludeClass.AddRange(list); break;
                    case "excludename": excludeName.AddRange(list); break;
                    case "restorepoint": model.RestorePoint = flag; break;
                    case "log": model.WriteLog = flag; break;
                    case "backup": model.Backup = flag; break;
                    case "language": if (value.Length > 0) language = value; break;
                    case "theme":
                        value = value.ToLowerInvariant();
                        if (value == "light" || value == "dark") Fluent.Choice = value;
                        break;
                    case "scanonstart": model.ScanOnStart = flag; break;
                    case "oldmonths":
                        int months;
                        if (int.TryParse(value, out months) && OldChoices.Contains(months)) model.OldMonths = months;
                        break;
                }
            }
        }

        // ini 의 한 값을 바꿔 저장 (없으면 끝에 추가). 주석과 다른 줄은 그대로 둠.
        static void SaveConfigValue(string key, string value)
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GhostDrivers.ini");
            try
            {
                List<string> lines = File.Exists(path)
                    ? File.ReadAllLines(path, Encoding.UTF8).ToList()
                    : new List<string>();

                int index = lines.FindIndex(line =>
                {
                    string trimmed = line.Trim();
                    int equalsAt = trimmed.IndexOf('=');
                    return equalsAt > 0
                        && trimmed.Substring(0, equalsAt).Trim().Equals(key, StringComparison.OrdinalIgnoreCase);
                });

                if (index >= 0) lines[index] = key + "=" + value;
                else lines.Add(key + "=" + value);

                File.WriteAllLines(path, lines, new UTF8Encoding(true));
            }
            catch
            {
                // 저장할 수 없는 폴더(예: 읽기 전용)여도 이번 실행 동안은 바뀐 상태로 둠
            }
        }

        // ── 화면 불러오기 ────────────────────────────────

        static Window LoadWindow()
        {
            string external = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "MainWindow.xaml");
            Stream stream = File.Exists(external)
                ? File.OpenRead(external)
                : Assembly.GetExecutingAssembly().GetManifestResourceStream("MainWindow.xaml");
            using (stream) return (Window)XamlReader.Load(stream);
        }

        static void Wire()
        {
            // 검색하면 결과가 보이도록 홈·설정 화면에서 장치 화면으로 넘어감
            Find<TextBox>("SearchBox").TextChanged += (s, e) =>
            {
                model.ApplyFilter(((TextBox)s).Text);
                if (model.HasScanned && (currentPage == HomePage || currentPage == SettingsPage))
                    Find<RadioButton>("NavDevices").IsChecked = true;
            };

            Find<RadioButton>("NavHome").Checked += (s, e) => ShowPage(HomePage);
            Find<RadioButton>("NavDevices").Checked += (s, e) => ShowPage(DevicesPage);
            Find<RadioButton>("NavApps").Checked += (s, e) => ShowPage(AppsPage);
            Find<RadioButton>("NavDrivers").Checked += (s, e) => ShowPage(DriversPage);
            Find<RadioButton>("NavRenumber").Checked += (s, e) => ShowPage(RenumberPage);
            Find<RadioButton>("NavTraces").Checked += (s, e) => ShowPage(TracesPage);
            Find<RadioButton>("NavSettings").Checked += (s, e) => ShowPage(SettingsPage);

            Find<Button>("DevSelectAll").Click += (s, e) => model.SetAllDevices(true);
            Find<Button>("DevSelectNone").Click += (s, e) => model.SetAllDevices(false);
            Find<Button>("DevSelectOld").Click += (s, e) => model.SelectOldDevices();
            Find<Button>("AppSelectAll").Click += (s, e) => model.SetAllApps(true);
            Find<Button>("AppSelectNone").Click += (s, e) => model.SetAllApps(false);
            Find<Button>("DrvSelectAll").Click += (s, e) => model.SetAllDrivers(true);
            Find<Button>("DrvSelectNone").Click += (s, e) => model.SetAllDrivers(false);

            Find<Button>("ScanButton").Click += async (s, e) => await Rescan();
            Find<Button>("RescanButton").Click += async (s, e) => await Rescan();
            Find<Button>("ReportButton").Click += (s, e) => SaveReport();
            Find<Button>("RestoreButton").Click += async (s, e) => await RestoreDrivers();
            Find<Button>("DevRescan").Click += async (s, e) => await RescanTab(false);
            Find<Button>("AppRescan").Click += async (s, e) => await RescanTab(true);
            Find<Button>("DrvRescan").Click += async (s, e) => await RescanTab(false);
            Find<Button>("NumRescan").Click += async (s, e) => await RescanTab(false);
            Find<Button>("TraceRescan").Click += async (s, e) => await RescanTab(false);
            foreach (string tab in new[] { "Devices", "Apps", "Drivers", "Renumber", "Traces" })
            {
                RadioButton nav = Find<RadioButton>("Nav" + tab);
                Find<Button>("Home" + tab).Click += (s, e) => nav.IsChecked = true;
            }
            Find<Button>("RemoveButton").Click += (s, e) => AskConfirm();
            Find<Button>("ConfirmCancel").Click += (s, e) => HideConfirm();
            Find<Button>("ConfirmOk").Click += async (s, e) =>
            {
                HideConfirm();
                await RemoveSelected();
            };

            WatchDevices();
            WireSettings();
            FillExamples();
            window.SizeChanged += (s, e) => FitExamples();

            ShowPage(HomePage);
        }

        // ── 설정 화면 ────────────────────────────────────

        static readonly int[] OldChoices = { 6, 12, 24 };
        static bool fillingSettings;   // 목록을 채우는 동안은 고른 것으로 치지 않음

        static void WireSettings()
        {
            FillSettings();

            OnChosen("LanguageBox", code =>
            {
                language = code == "" ? null : code;
                SaveConfigValue("Language", code);
                string target = language ?? Loc.FromWindows();
                if (target == Loc.Language) return;
                Loc.Use(target, window);
                model.RefreshTexts();
                FillExamples();
                FillSettings();
            });
            OnChosen("ThemeBox", choice =>
            {
                Fluent.Choice = choice;
                SaveConfigValue("Theme", choice);
                Fluent.ApplyTheme();
            });
            OnChosen("OldBox", months => model.OldMonths = int.Parse(months));

            Find<Button>("OpenFolderButton").Click += (s, e) =>
                Process.Start("explorer.exe", "\"" + AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\') + "\"");
            Find<Button>("ExcludeButton").Click += (s, e) => EditExcludes();
            Find<Button>("ExcludeCancel").Click += (s, e) => Find<FrameworkElement>("ExcludeOverlay").Visibility = Visibility.Collapsed;
            Find<Button>("ExcludeSave").Click += (s, e) => SaveExcludes();
        }

        // 고르는 목록과 제외 목록 요약을 채움 (언어가 바뀌면 다시)
        static void FillSettings()
        {
            fillingSettings = true;
            string automatic = Loc.T("Automatic");
            FillBox("LanguageBox", new[] { new[] { "", automatic } }.Concat(Loc.Languages), language ?? "");
            FillBox("ThemeBox", new[] { new[] { "", automatic }, new[] { "light", Loc.T("ThemeLight") }, new[] { "dark", Loc.T("ThemeDark") } }, Fluent.Choice);
            FillBox("OldBox", OldChoices.Select(m => new[] { m.ToString(), MainModel.PeriodText(m) }), model.OldMonths.ToString());
            fillingSettings = false;
            ShowExcludes();
        }

        static void FillBox(string name, IEnumerable<string[]> entries, string chosen)
        {
            ComboBox box = Find<ComboBox>(name);
            int index = 0, selected = 0;
            foreach (string[] entry in entries)
            {
                if (index == box.Items.Count) box.Items.Add(new ComboBoxItem());
                ComboBoxItem item = (ComboBoxItem)box.Items[index];
                item.Tag = entry[0];
                item.Content = entry[1];
                if (entry[0] == chosen) selected = index;
                index++;
            }
            box.SelectedIndex = -1;   // 바뀐 글자가 닫힌 상자에도 보이게 다시 고름
            box.SelectedIndex = selected;
        }

        static void OnChosen(string name, Action<string> apply)
        {
            ComboBox box = Find<ComboBox>(name);
            box.SelectionChanged += (s, e) =>
            {
                ComboBoxItem item = box.SelectedItem as ComboBoxItem;
                if (!fillingSettings && item != null) apply((string)item.Tag);
            };
        }

        // 설정을 바꾸면 바로 ini 에 저장
        static void SaveSettingsOnChange()
        {
            model.PropertyChanged += (s, e) =>
            {
                switch (e.PropertyName)
                {
                    case "RestorePoint": SaveConfigValue("RestorePoint", Flag(model.RestorePoint)); break;
                    case "Backup": SaveConfigValue("Backup", Flag(model.Backup)); break;
                    case "WriteLog": SaveConfigValue("Log", Flag(model.WriteLog)); break;
                    case "ScanOnStart": SaveConfigValue("ScanOnStart", Flag(model.ScanOnStart)); break;
                    case "OldMonths": SaveConfigValue("OldMonths", model.OldMonths.ToString()); break;
                }
            };
        }

        static string Flag(bool value)
        {
            return value ? "true" : "false";
        }

        // ── 모두 선택에서 뺄 장치 ────────────────────────

        static void ShowExcludes()
        {
            IEnumerable<string> names = excludeClass.Select(ClassCatalog.DisplayName).Concat(excludeName);
            Find<TextBlock>("ExcludedText").Text = names.Any() ? string.Join(", ", names) : Loc.T("ExcludedNone");
        }

        // Preview 가 리플렉션으로 이 이름을 찾으므로 이름·static·private 을 유지할 것
        static void EditExcludes()
        {
            Panel list = Find<Panel>("ExcludeList");
            list.Children.Clear();
            IEnumerable<string> classes = ClassCatalog.Classes.Concat(model.Groups.Select(g => g.ClassName)).Concat(excludeClass)
                .Where(c => !string.IsNullOrEmpty(c)).Distinct(StringComparer.OrdinalIgnoreCase);
            foreach (string name in classes.OrderBy(ClassCatalog.DisplayName, StringComparer.CurrentCultureIgnoreCase))
            {
                CheckBox check = new CheckBox();
                check.Style = (Style)window.FindResource("FluentCheckBox");
                check.Content = ClassCatalog.DisplayName(name);
                check.Tag = name;
                check.Margin = new Thickness(0, 0, 0, 10);
                check.Padding = new Thickness(10, 0, 0, 0);
                check.IsChecked = excludeClass.Contains(name, StringComparer.OrdinalIgnoreCase);
                list.Children.Add(check);
            }
            Find<TextBox>("ExcludeNames").Text = string.Join(", ", excludeName);
            Find<ScrollViewer>("ExcludeScroll").ScrollToTop();
            Find<FrameworkElement>("ExcludeOverlay").Visibility = Visibility.Visible;
        }

        static void SaveExcludes()
        {
            excludeClass.Clear();
            excludeClass.AddRange(Find<Panel>("ExcludeList").Children.OfType<CheckBox>().Where(c => c.IsChecked == true).Select(c => (string)c.Tag));
            excludeName.Clear();
            excludeName.AddRange(Find<TextBox>("ExcludeNames").Text.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0));
            SaveConfigValue("ExcludeClass", string.Join(",", excludeClass));
            SaveConfigValue("ExcludeName", string.Join(",", excludeName));
            model.ApplyExcludes(excludeClass, excludeName);
            ShowExcludes();
            Find<FrameworkElement>("ExcludeOverlay").Visibility = Visibility.Collapsed;
        }

        // 각 탭 오른쪽 위의 Windows 화면 예시 (언어가 바뀌면 다시 그림)
        static readonly string[] ExampleSlots = { "DevicesExample", "AppsExample", "DriversExample", "RenumberExample", "TracesExample" };

        static void FillExamples()
        {
            Find<ContentControl>("DevicesExample").Content = Examples.Devices();
            Find<ContentControl>("AppsExample").Content = Examples.Apps();
            Find<ContentControl>("DriversExample").Content = Examples.Drivers();
            Find<ContentControl>("RenumberExample").Content = Examples.Renumber();
            Find<ContentControl>("TracesExample").Content = Examples.Traces();
            FitExamples();
        }

        // 창 크기·언어에 맞춰 폭 계산 (레이아웃이 끝난 뒤)
        static void FitExamples()
        {
            window.Dispatcher.BeginInvoke(new Action(() =>
            {
                Examples.Fit(ExampleSlots.Select(name => Find<ContentControl>(name)).ToList());
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        // ── 화면 전환 ────────────────────────────────────

        public static void ShowPage(string page)
        {
            foreach (string name in AllPages)
                Find<FrameworkElement>(name).Visibility = name == page ? Visibility.Visible : Visibility.Collapsed;
            currentPage = page;
            if (page == DevicesPage) model.ActiveTab = MainModel.DevicesTab;
            if (page == AppsPage) model.ActiveTab = MainModel.AppsTab;
            if (page == DriversPage) model.ActiveTab = MainModel.DriversTab;
            if (page == RenumberPage) model.ActiveTab = MainModel.RenumberTab;
            if (page == TracesPage) model.ActiveTab = MainModel.TracesTab;
            bool isTab = page != HomePage && page != SettingsPage;
            Find<FrameworkElement>("ActionBar").Visibility = isTab ? Visibility.Visible : Visibility.Collapsed;
        }

        // ── 검사 ─────────────────────────────────────────

        static async Task Rescan()
        {
            changeCount++;
            model.IsBusy = true;
            model.IsScanning = true;
            model.ScanError = null;
            model.ContentState = "Loading";
            model.StatusText = "";
            try
            {
                model.ResetScan();
                ScanReporter reporter = new ScanReporter(true);
                Task<ScanResult> scan = Task.Run(() => DeviceScanner.Scan(reporter));
                await ShowScan(reporter, scan);
                ScanResult result = await scan;
                model.Load(result, excludeClass, excludeName);
                model.ApplyFilter(Find<TextBox>("SearchBox").Text);
            }
            catch (Exception ex)
            {
                model.ScanError = Loc.T("ScanFailed", ex.Message);
            }
            finally
            {
                model.HasScanned = true;
                model.IsScanning = false;
                model.IsBusy = false;
                if (refreshAgain) RefreshSoon();
            }
        }

        // 뒤에서 도는 검사의 기록을 단계마다 같은 시간에 걸쳐 보여 줌. 검사가 더 느리면 거기에 맞춰 기다림.
        static async Task ShowScan(ScanReporter reporter, Task scan)
        {
            const double StepSeconds = 1.1;
            for (int step = 0; step < ScanProgress.StepCount; step++)
            {
                Stopwatch clock = Stopwatch.StartNew();
                while (true)
                {
                    // 도중에 검사가 실패하면 이 단계는 끝나지 않음
                    bool done = reporter.IsFinished(step);
                    if (!done && scan.IsCompleted && !reporter.IsFinished(step)) return;

                    double position = Math.Min(1, clock.Elapsed.TotalSeconds / StepSeconds);
                    ScanProgress progress = reporter.At(step, position);
                    if (progress != null) model.ApplyScanProgress(progress);
                    if (done && position >= 1) break;
                    await Task.Delay(30);
                }
            }
        }

        // ── 다시 검사 · 자동 업데이트 ─────────────────────
        // 하던 일을 막지 않고 뒤에서 검사한 뒤 달라진 것만 반영함.

        static bool isRefreshing, refreshAgain;
        static int changeCount;   // 제거·전체 검사를 시작할 때마다 커짐. 그 전에 시작한 검사 결과는 버림.

        // 탭의 '다시 검사' 버튼. 앱 폴더까지 뒤지는 느린 검사는 앱 탭에서만.
        static async Task RescanTab(bool searchFolders)
        {
            if (!model.CanRescan) return;
            model.IsRefreshing = true;
            int started = changeCount;
            try
            {
                ScanResult result = await Task.Run(() => DeviceScanner.Scan(null, searchFolders));
                if (started == changeCount && CanApplyResult()) ApplyResult(result, false);
                else RefreshSoon();
            }
            catch (Exception ex)
            {
                model.StatusText = Loc.T("ScanFailed", ex.Message);
            }
            finally
            {
                model.IsRefreshing = false;
            }
        }

        // 조용히 다시 검사 (장치를 꽂거나 뺐을 때, 제거를 마쳤을 때)
        static async Task Refresh()
        {
            refreshAgain = true;
            if (isRefreshing) return;
            isRefreshing = true;
            try
            {
                while (refreshAgain && model.HasScanned && CanApplyResult())
                {
                    refreshAgain = false;
                    int started = changeCount;
                    ScanResult result = await Task.Run(() => DeviceScanner.Scan(null, false));
                    if (started == changeCount && CanApplyResult()) ApplyResult(result, true);
                    else refreshAgain = true;   // 하던 일이 끝나면 다시 (RefreshSoon)
                }
            }
            catch
            {
                // 자동 업데이트 실패는 조용히 넘어감. 다음 변화 때 다시 시도.
            }
            finally
            {
                isRefreshing = false;
            }
        }

        // 제거 중이거나 제거 확인 창이 떠 있을 땐 목록을 바꾸지 않음 (확인한 것과 지우는 것이 달라지지 않도록)
        static bool CanApplyResult()
        {
            return !model.IsBusy && Find<FrameworkElement>("ConfirmOverlay").Visibility != Visibility.Visible;
        }

        static void ApplyResult(ScanResult result, bool keepFailed)
        {
            model.Reload(result, excludeClass, excludeName, keepFailed);
            model.ApplyFilter(Find<TextBox>("SearchBox").Text);
        }

        // 장치를 꽂거나 빼면 Windows 가 신호를 여러 번 보내므로, 잠잠해진 뒤 한 번만 검사
        static DispatcherTimer refreshTimer;

        static void RefreshSoon()
        {
            refreshTimer.Stop();
            refreshTimer.Start();
        }

        static void WatchDevices()
        {
            refreshTimer = new DispatcherTimer();
            refreshTimer.Interval = TimeSpan.FromSeconds(1.5);
            refreshTimer.Tick += async (s, e) =>
            {
                refreshTimer.Stop();
                await Refresh();
            };
            window.SourceInitialized += (s, e) =>
                HwndSource.FromHwnd(new WindowInteropHelper(window).Handle).AddHook(OnWindowMessage);
        }

        static IntPtr OnWindowMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int WM_DEVICECHANGE = 0x0219;
            const int DBT_DEVNODES_CHANGED = 0x0007;
            if (msg == WM_DEVICECHANGE && wParam.ToInt64() == DBT_DEVNODES_CHANGED && model.HasScanned) RefreshSoon();
            return IntPtr.Zero;
        }

        // ── 제거 확인 ────────────────────────────────────

        // 지금 탭에서 지울 것과, 그 때문에 함께 지워지는 것
        //  - 장치 탭: 고른 장치 + 그 장치들만 쓰던 드라이버
        //  - 드라이버 탭: 고른 드라이버 + 그 드라이버를 쓰는 유령 장치
        //  - 앱 탭: 고른 앱 (앱이 설치한 드라이버는 앱과 함께 사라짐)
        class RemovalPlan
        {
            public List<DeviceItem> Devices = new List<DeviceItem>();
            public List<AppItem> Apps = new List<AppItem>();
            public List<DriverItem> Drivers = new List<DriverItem>();
            public List<RenumberItem> Renumbers = new List<RenumberItem>();
            public List<NumberItem> Numbers = new List<NumberItem>();

            // 지울 예전 네트워크 기록: 고른 것 + 바꿀 이름을 차지하고 있는 것
            public List<Guid> NetworksToDelete
            {
                get
                {
                    List<NetworkName> networks = Numbers.Where(n => n.Network != null).Select(n => n.Network).ToList();
                    return networks.Where(n => n.NewName == null).Select(n => n.Id)
                                   .Concat(networks.SelectMany(n => n.Blockers)).Distinct().ToList();
                }
            }
            public int LinkedCount;   // 함께 지워지는 수 (장치 탭이면 드라이버, 드라이버 탭이면 장치)
        }

        static RemovalPlan PlanRemoval()
        {
            RemovalPlan plan = new RemovalPlan();
            string tab = model.ActiveTab;
            if (tab == MainModel.DevicesTab)
            {
                plan.Devices = model.AllDevices.Where(d => d.IsPendingRemoval).ToList();
                plan.Drivers = model.DriversFreedBy(plan.Devices);
                plan.LinkedCount = plan.Drivers.Count;
            }
            if (tab == MainModel.DriversTab)
            {
                plan.Drivers = model.Drivers.Where(d => d.IsChecked && d.CanEdit).ToList();
                plan.Devices = model.DevicesUsing(plan.Drivers);
                plan.LinkedCount = plan.Devices.Count;
            }
            if (tab == MainModel.AppsTab)
                plan.Apps = model.Apps.Where(a => a.IsChecked && a.CanEdit).ToList();
            if (tab == MainModel.RenumberTab)
            {
                // 고른 장치 + 같은 이름의 유령 장치 (먼저 지워야 번호가 비음)
                plan.Renumbers = model.Renumbers.Where(r => r.IsChecked && r.CanEdit).ToList();
                plan.Devices = plan.Renumbers.SelectMany(r => r.RemainingGhosts).Where(g => g.CanEdit).Distinct().ToList();
                plan.LinkedCount = plan.Devices.Count;
                plan.Numbers = model.Networks.Where(n => n.IsChecked && n.CanEdit).ToList();
            }
            if (tab == MainModel.TracesTab)
                plan.Numbers = model.TraceItems.Where(n => n.IsChecked && n.CanEdit).ToList();
            return plan;
        }

        // Preview 가 리플렉션으로 이 이름을 찾으므로 이름·static·private 을 유지할 것
        static void AskConfirm()
        {
            RemovalPlan plan = PlanRemoval();
            string tab = model.ActiveTab;
            string message = null, linked = null;
            if (tab == MainModel.DevicesTab && plan.Devices.Count > 0)
            {
                message = Loc.N("ConfirmDevices", plan.Devices.Count);
                if (plan.LinkedCount > 0) linked = Loc.N("ConfirmLinkedDrivers", plan.LinkedCount);
            }
            else if (tab == MainModel.DriversTab && plan.Drivers.Count > 0)
            {
                message = Loc.N("ConfirmDrivers", plan.Drivers.Count);
                if (plan.LinkedCount > 0) linked = Loc.N("ConfirmLinkedDevices", plan.LinkedCount);
            }
            else if (tab == MainModel.AppsTab && plan.Apps.Count > 0)
            {
                message = Loc.N("ConfirmApps", plan.Apps.Count, string.Join(", ", plan.Apps.Select(a => a.Name)));
            }
            else if ((tab == MainModel.RenumberTab || tab == MainModel.TracesTab) && plan.Renumbers.Count + plan.Numbers.Count > 0)
            {
                message = ConfirmNumbers(plan);
                if (plan.LinkedCount > 0) linked = Loc.N("RenumberGhosts", plan.LinkedCount);
            }
            if (message == null) return;

            // 새 버전이 없는 드라이버를 지우면, 그 하드웨어를 다시 꽂을 때 드라이버를 새로 받아야 함
            int noNewer = plan.Drivers.Count(d => !d.IsOldVersion);
            string note = noNewer > 0 ? Loc.T("ConfirmNoNewer", noNewer) : null;
            if (tab == MainModel.RenumberTab && plan.Renumbers.Count > 0) note = Loc.T("RenumberWarn");
            if (plan.Numbers.Any(n => n.Filter != null)) note = Loc.T("FilterRestart");

            Find<TextBlock>("ConfirmTitle").Text = Loc.T("ConfirmTitle", model.ActionText);
            Find<TextBlock>("ConfirmMessage").Text = message;
            ShowConfirmLine("ConfirmLinked", linked);
            ShowConfirmLine("ConfirmNote", note);
            Find<TextBlock>("ConfirmFooter").Text = Loc.T("ConfirmIrreversible") + (model.RestorePoint ? Loc.T("ConfirmRestorePoint") : "");
            Find<Button>("ConfirmOk").Content = Loc.T(tab == MainModel.DriversTab ? "Delete" : tab == MainModel.RenumberTab || tab == MainModel.TracesTab ? "RenumberOk" : "Remove");
            Find<FrameworkElement>("ConfirmOverlay").Visibility = Visibility.Visible;
        }

        // 번호 정리 · 흔적 탭의 확인 문구: 하는 일마다 한 줄
        static string ConfirmNumbers(RemovalPlan plan)
        {
            List<string> lines = new List<string>();
            int renames = plan.Numbers.Count(n => n.NewName != null), deletes = plan.NetworksToDelete.Count;
            int filters = plan.Numbers.Count(n => n.Filter != null), ports = plan.Numbers.Count(n => n.Port > 0);
            if (plan.Renumbers.Count > 0) lines.Add(Loc.N("ConfirmRenumber", plan.Renumbers.Count));
            if (renames > 0) lines.Add(Loc.N("ConfirmNetworkRename", renames));
            if (deletes > 0) lines.Add(Loc.N("ConfirmNetworkDelete", deletes));
            if (filters > 0) lines.Add(Loc.N("ConfirmFilters", filters));
            if (ports > 0) lines.Add(Loc.N("ConfirmComPorts", ports));
            return string.Join("\n", lines);
        }

        static void ShowConfirmLine(string name, string text)
        {
            Find<TextBlock>(name + "Text").Text = text;
            Find<FrameworkElement>(name).Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
        }

        static void HideConfirm()
        {
            Find<FrameworkElement>("ConfirmOverlay").Visibility = Visibility.Collapsed;
            if (refreshAgain) RefreshSoon();   // 창이 떠 있는 동안 미뤄 둔 업데이트
        }

        // ── 제거 실행 ────────────────────────────────────

        // 한 번의 제거 작업 동안 쓰는 진행 상황과 결과 집계
        class Removal
        {
            public List<DriverItem> Drivers;   // 앱 강제 정리 중에 늘거나 줄 수 있음
            public int Total;
            public int Done;
            public int DevicesRemoved, DevicesFailed;
            public int AppsRemoved, AppsFailed;
            public int DriversDeleted, DriversFailed;
            public int Renumbered, RenumberFailed;
            public int TracesCleaned, TracesFailed, FiltersRemoved;
            public string InfFolder;
            public StreamWriter Log;
        }

        static async Task RemoveSelected()
        {
            // 지금 탭의 선택과, 그 때문에 함께 지워지는 것
            RemovalPlan plan = PlanRemoval();
            List<DeviceItem> devices = plan.Devices;
            List<AppItem> apps = plan.Apps;

            Removal run = new Removal();
            run.Drivers = plan.Drivers;
            run.Total = devices.Count + apps.Count + run.Drivers.Count + plan.Renumbers.Count + plan.Numbers.Count;
            run.InfFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF");
            run.Log = model.WriteLog ? OpenLog() : null;

            changeCount++;
            model.IsBusy = true;
            try
            {
                if (model.RestorePoint && !await MakeRestorePoint()) return;

                await RemoveDevices(run, devices);
                await RemoveApps(run, apps);
                await RemoveDrivers(run);
                await RenumberDevices(run, plan.Renumbers);
                await CleanNumbers(run, plan);

                model.StatusText = BuildSummary(run, devices.Count, apps.Count);
            }
            finally
            {
                if (run.Log != null) run.Log.Dispose();
                model.Progress = 0;
                model.IsBusy = false;
                model.DropRemoved();
                RefreshSoon();   // 덩달아 사라진 항목까지 반영
            }
        }

        // 복원 지점을 만들고, 실패하면 그래도 계속할지 묻는다. 그만두면 false.
        static async Task<bool> MakeRestorePoint()
        {
            model.StatusText = Loc.T("CreatingRestorePoint");
            string error = await Task.Run(() => DeviceScanner.CreateRestorePoint());
            if (error != null && !Confirm(Loc.T("ContinueWithoutRestorePoint", error)))
            {
                model.StatusText = Loc.T("Cancelled");
                return false;
            }
            return true;
        }

        static async Task RemoveDevices(Removal run, List<DeviceItem> devices)
        {
            foreach (DeviceItem device in devices)
            {
                model.StatusText = Loc.T("RemovingDevice", device.Name);
                string id = device.InstanceId;
                int result = await Task.Run(() => DeviceScanner.Remove(id));
                // 앱 제거 프로그램 등이 먼저 지운 장치도 목적은 이룬 것이므로 성공으로 침
                bool alreadyGone = result == DeviceScanner.ERROR_NOT_FOUND;
                if (result == 0 || alreadyGone)
                {
                    run.DevicesRemoved++;
                    device.SetStatus("Removed", Loc.T("StatusRemoved"));
                    Log(run.Log, alreadyGone ? "ALREADY_GONE" : "REMOVED", device.Source.ClassName, device.Name, id, "");
                }
                else
                {
                    run.DevicesFailed++;
                    device.SetStatus("Failed", DeviceScanner.DescribeError(result));
                    Log(run.Log, "FAILED", device.Source.ClassName, device.Name, id, ErrorCode(result));
                }
                StepProgress(run);
            }
        }

        // 앱의 제거 프로그램을 실행하고, 끝나지 않으면 (확인 후) 강제로 정리
        static async Task RemoveApps(Removal run, List<AppItem> apps)
        {
            foreach (AppItem item in apps)
            {
                InstalledApp app = item.App;
                model.StatusText = Loc.T("RemovingApp", app.Name);
                string detail = null;
                bool uninstalled = await Task.Run(() => AppLinker.Uninstall(app, out detail));
                Log(run.Log, uninstalled ? "APP_UNINSTALLED" : "APP_UNINSTALL_FAILED", "", app.Name, app.KeyPath, detail ?? "");

                if (uninstalled)
                {
                    run.AppsRemoved++;
                    item.SetStatus("Removed", Loc.T("StatusRemoved"));
                }
                else if (Confirm(ForceCleanQuestion(app, detail)))
                {
                    await ForceClean(run, item);
                }
                else
                {
                    run.AppsFailed++;
                    item.SetStatus("Failed", Loc.T("StatusNotRemoved"));
                }

                MarkDriversGoneWithApp(run, item);
                StepProgress(run);
            }
        }

        static string ForceCleanQuestion(InstalledApp app, string detail)
        {
            return Loc.T("ForceCleanQuestion", app.Name, detail != null ? " (" + detail + ")" : "");
        }

        static async Task ForceClean(Removal run, AppItem item)
        {
            InstalledApp app = item.App;
            model.StatusText = Loc.T("ForceCleaning", app.Name);
            List<string> cleaned = await Task.Run(() => AppLinker.ForceClean(app));
            foreach (string entry in cleaned)
                Log(run.Log, "APP_FORCE_CLEAN", "", app.Name, entry, "");
            run.AppsRemoved++;
            item.SetStatus("Removed", Loc.T("StatusForceCleaned"));

            // 강제 정리했다면 그 앱의 드라이버도 함께 지운다
            foreach (DriverItem driver in item.Drivers)
            {
                if (driver.CanEdit && !run.Drivers.Contains(driver))
                {
                    run.Drivers.Add(driver);
                    run.Total++;
                }
            }
        }

        // 앱을 지우면서 드라이버도 이미 사라졌으면, 따로 지울 필요 없이 '삭제됨'으로 표시
        static void MarkDriversGoneWithApp(Removal run, AppItem item)
        {
            foreach (DriverItem driver in item.Drivers)
            {
                if (!driver.CanEdit || InfExists(run, driver.InfName)) continue;

                driver.SetStatus("Removed", Loc.T("StatusDeletedWithApp"));
                Log(run.Log, "DRIVER_DELETED_WITH_APP", "", driver.Provider ?? "", driver.InfName, "");
                if (run.Drivers.Remove(driver)) run.Total--;
                run.DriversDeleted++;
            }
        }

        static async Task RemoveDrivers(Removal run)
        {
            foreach (DriverItem driver in run.Drivers)
            {
                // 함께 지우려던 장치 제거에 실패해 아직 쓰는 장치가 남았으면 드라이버는 남김
                if (driver.RemainingUsers.Count > 0)
                {
                    run.DriversFailed++;
                    driver.SetStatus("Failed", Loc.T("StatusSkippedInUse"));
                    StepProgress(run);
                    continue;
                }

                string inf = driver.InfName;
                if (!InfExists(run, inf))
                {
                    run.DriversDeleted++;
                    driver.SetStatus("Removed", Loc.T("StatusAlreadyDeleted"));
                    StepProgress(run);
                    continue;
                }

                if (model.Backup)
                {
                    model.StatusText = Loc.T("BackingUp", inf);
                    string original = driver.OriginalInf, version = driver.Version;
                    if (!await Task.Run(() => DriverBackup.Save(inf, original, version)))
                    {
                        // 백업하지 못한 드라이버는 지우지 않음
                        run.DriversFailed++;
                        driver.SetStatus("Failed", Loc.T("StatusBackupFailed"));
                        Log(run.Log, "BACKUP_FAILED", "", driver.Provider ?? "", inf, "");
                        StepProgress(run);
                        continue;
                    }
                }

                model.StatusText = Loc.T("DeletingDriver", driver.InfName);
                int result = await Task.Run(() => DeviceScanner.DeleteDriverPackage(inf));
                if (result == 0)
                {
                    run.DriversDeleted++;
                    driver.SetStatus("Removed", Loc.T("StatusDeleted"));
                    string infLabel = inf + (driver.OriginalInf != null ? " (" + driver.OriginalInf + ")" : "");
                    Log(run.Log, "DRIVER_DELETED", "", driver.Provider ?? "", infLabel, "");
                }
                else
                {
                    run.DriversFailed++;
                    driver.SetStatus("Failed", DeviceScanner.DescribeError(result));
                    Log(run.Log, "DRIVER_FAILED", "", driver.Provider ?? "", inf, ErrorCode(result));
                }
                StepProgress(run);
            }
        }

        // 연결된 장치를 다시 설치해 이름 번호를 당김 (같은 이름의 유령 장치는 RemoveDevices 에서 먼저 지움)
        static async Task RenumberDevices(Removal run, List<RenumberItem> items)
        {
            foreach (RenumberItem item in items)
            {
                NumberedDevice device = item.Source;
                model.StatusText = Loc.T("RenumberingDevice", device.Name);
                string newName = null;
                string id = device.InstanceId;
                int result = await Task.Run(() => Renumber.Reinstall(id, out newName));

                if (result != 0)
                {
                    run.RenumberFailed++;
                    item.SetStatus("Failed", result == Renumber.ERROR_NOT_BACK ? Loc.T("ErrNotBack") : DeviceScanner.DescribeError(result));
                    Log(run.Log, "RENUMBER_FAILED", device.ClassName, device.Name, id, ErrorCode(result));
                }
                else if (string.Equals(newName, device.Name, StringComparison.OrdinalIgnoreCase))
                {
                    run.RenumberFailed++;
                    item.SetStatus("Failed", Loc.T("RenumberUnchanged"));
                    Log(run.Log, "RENUMBER_UNCHANGED", device.ClassName, device.Name, id, "");
                }
                else
                {
                    run.Renumbered++;
                    item.SetStatus("Removed", newName);
                    Log(run.Log, "RENUMBERED", device.ClassName, device.Name, id, newName);
                }

                if (result == 0 && item.HasConnectionChange && item.RenameConnection)
                {
                    string target = device.NewConnectionName;
                    string error = await Task.Run(() => Renumber.RenameConnection(id, target));
                    Log(run.Log, error == null ? "CONNECTION_RENAMED" : "CONNECTION_RENAME_FAILED", device.ClassName,
                        device.ConnectionName ?? "", id, error ?? target);
                }
                StepProgress(run);
            }
        }

        // 네트워크 이름, 필터, COM 포트 번호를 정리
        static async Task CleanNumbers(Removal run, RemovalPlan plan)
        {
            if (plan.Numbers.Count == 0) return;
            model.StatusText = Loc.T(plan.Numbers.Any(n => n.Network != null) ? "CleaningNumbers" : "CleaningTraces");

            // 1) 예전 네트워크 기록을 지움 (백업하지 못하면 지우지 않음)
            Dictionary<Guid, string> errors = new Dictionary<Guid, string>();
            List<Guid> deletes = plan.NetworksToDelete;
            bool backedUp = deletes.Count == 0 || await Task.Run(() => Networks.Backup());
            foreach (Guid id in deletes)
            {
                Guid target = id;
                string error = backedUp ? await Task.Run(() => Networks.Delete(target)) : Loc.T("StatusBackupFailed");
                if (error != null) errors[id] = error;
                else
                    foreach (NumberItem gone in model.Networks.Where(n => n.Network.Id == target))
                        gone.SetStatus("Removed", Loc.T("StatusRemoved"));
                Log(run.Log, error == null ? "NETWORK_DELETED" : "NETWORK_DELETE_FAILED", "", "", id.ToString("B"), error ?? "");
            }

            foreach (NumberItem item in plan.Numbers)
            {
                string error = null;
                NetworkName network = item.Network;
                if (item.Filter != null)
                {
                    FilterEntry filter = item.Filter;
                    error = await Task.Run(() => Filters.Remove(filter));
                    if (error == null) run.FiltersRemoved++;
                    Log(run.Log, error == null ? "FILTER_REMOVED" : "FILTER_REMOVE_FAILED", filter.ClassName ?? "", filter.Service, filter.ClassKey + " " + filter.ValueName, error ?? "");
                }
                else if (network == null)
                {
                    int[] ports = { item.Port };
                    error = await Task.Run(() => ComPorts.Release(ports));
                    Log(run.Log, error == null ? "COM_RELEASED" : "COM_RELEASE_FAILED", "Ports", item.OldName, "", error ?? "");
                }
                else if (network.NewName == null) errors.TryGetValue(network.Id, out error);
                else
                {
                    // 2) 비워진 이름으로 바꿈
                    Guid blocked = network.Blockers.FirstOrDefault(errors.ContainsKey);
                    if (!errors.TryGetValue(blocked, out error))
                        error = await Task.Run(() => Networks.Rename(network.Id, network.NewName));
                    Log(run.Log, error == null ? "NETWORK_RENAMED" : "NETWORK_RENAME_FAILED", "", network.Name, network.Id.ToString("B"), error ?? network.NewName);
                }

                if (network == null)
                {
                    if (error == null) run.TracesCleaned++;
                    else run.TracesFailed++;
                }
                else if (error == null) run.Renumbered++;
                else run.RenumberFailed++;
                item.SetStatus(error == null ? "Removed" : "Failed", error ?? Loc.T("StatusRemoved"));
                StepProgress(run);
            }
        }

        // 예: "완료 — 장치 4개 제거, 2개 실패 · 드라이버 1개 삭제   로그: GhostDrivers_….log"
        static string BuildSummary(Removal run, int deviceCount, int appCount)
        {
            List<string> parts = new List<string>();
            if (deviceCount > 0)
                parts.Add(Loc.N("DoneDevices", run.DevicesRemoved) + FailedSuffix(run.DevicesFailed));
            if (appCount > 0)
                parts.Add(Loc.N("DoneApps", run.AppsRemoved) + FailedSuffix(run.AppsFailed));
            if (run.DriversDeleted + run.DriversFailed > 0)
                parts.Add(Loc.N("DoneDrivers", run.DriversDeleted) + FailedSuffix(run.DriversFailed));
            if (run.Renumbered + run.RenumberFailed > 0)
                parts.Add(Loc.N("DoneRenumbered", run.Renumbered) + FailedSuffix(run.RenumberFailed));
            if (run.TracesCleaned + run.TracesFailed > 0)
                parts.Add(Loc.N("DoneTraces", run.TracesCleaned) + FailedSuffix(run.TracesFailed));
            if (run.FiltersRemoved > 0) parts.Add(Loc.T("FilterRestart"));

            string summary = Loc.T("Done", string.Join(" · ", parts));
            if (run.Log != null)
                summary += Loc.T("DoneLog", Path.GetFileName(((FileStream)run.Log.BaseStream).Name));
            return summary;
        }

        static string FailedSuffix(int failed)
        {
            return failed > 0 ? Loc.T("DoneFailed", failed) : "";
        }

        static void StepProgress(Removal run)
        {
            run.Done++;
            model.Progress = 100.0 * run.Done / run.Total;
        }

        static bool InfExists(Removal run, string infName)
        {
            return File.Exists(Path.Combine(run.InfFolder, infName));
        }

        internal static string ErrorCode(int result)
        {
            return "0x" + result.ToString("X");
        }

        // ── 로그 파일 ────────────────────────────────────

        internal static StreamWriter OpenLog()
        {
            try
            {
                string fileName = "GhostDrivers_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".log";
                string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "log");
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, fileName);
                StreamWriter writer = new StreamWriter(path, false, new UTF8Encoding(true));
                string startedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                writer.WriteLine("# Ghost Drivers " + startedAt + " on " + Environment.MachineName);
                writer.WriteLine("# Result\tClass\tName\tInstanceId/Inf\tError");
                return writer;
            }
            catch
            {
                // 로그를 못 남겨도 제거 작업은 계속
                return null;
            }
        }

        // 탭으로 구분한 한 줄을 쓰고 바로 저장 (도중에 멈춰도 기록이 남도록)
        internal static void Log(StreamWriter writer, params string[] columns)
        {
            if (writer == null) return;
            writer.WriteLine(string.Join("\t", columns));
            writer.Flush();
        }

        // ── 보고서 · 드라이버 복원 ───────────────────────

        static void SaveReport()
        {
            Microsoft.Win32.SaveFileDialog dialog = new Microsoft.Win32.SaveFileDialog();
            dialog.FileName = "GhostDrivers_report_" + DateTime.Now.ToString("yyyyMMdd") + ".txt";
            dialog.Filter = "TXT|*.txt";
            if (dialog.ShowDialog(window) == true) Report.Save(model, dialog.FileName);
        }

        // 백업 폴더에서 INF 를 골라 다시 설치
        static async Task RestoreDrivers()
        {
            if (model.IsBusy) return;
            if (!Directory.Exists(DriverBackup.DriverFolder))
            {
                Tell(Loc.T("BackupNone"));
                return;
            }
            Microsoft.Win32.OpenFileDialog dialog = new Microsoft.Win32.OpenFileDialog();
            dialog.InitialDirectory = DriverBackup.DriverFolder;
            dialog.Filter = "INF|*.inf";
            dialog.Multiselect = true;
            if (dialog.ShowDialog(window) != true) return;

            changeCount++;
            model.IsBusy = true;
            int failed = 0;
            try
            {
                foreach (string path in dialog.FileNames)
                {
                    string inf = path;
                    if (!await Task.Run(() => DriverBackup.Restore(inf))) failed++;
                }
            }
            finally
            {
                model.IsBusy = false;
                RefreshSoon();
            }
            Tell(Loc.N("RestoreDone", dialog.FileNames.Length - failed) + FailedSuffix(failed));
        }

        static void Tell(string message)
        {
            MessageBox.Show(window, message, "Ghost Drivers", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        // ── 작은 도우미 ──────────────────────────────────

        static T Find<T>(string name) where T : class
        {
            T element = window.FindName(name) as T;
            if (element == null)
                throw new InvalidOperationException("MainWindow.xaml has no element with x:Name=\"" + name + "\".");
            return element;
        }

        static bool Confirm(string message)
        {
            MessageBoxResult answer = MessageBox.Show(window, message, "Ghost Drivers",
                                                      MessageBoxButton.YesNo, MessageBoxImage.Warning);
            return answer == MessageBoxResult.Yes;
        }
    }

#if PREVIEW
    // 개발용: 화면을 PNG로 저장 (빌드 시 /define:PREVIEW 일 때만 포함, 배포용 exe 에는 들어가지 않음)
    // 사용법: GhostDrivers.exe --preview 저장할.png [devices|apps|drivers|settings|confirm|collapsed|done|gallery] [dark]
    static class Preview
    {
        public static int Run(Application app, Window window, MainModel model, string[] args,
                              List<string> excludeClass, List<string> excludeName)
        {
            ScanResult result = DeviceScanner.Scan();
            if (result.Ghosts.Count == 0) AddSamples(result);
            model.Load(result, excludeClass, excludeName);
            model.IsBusy = false;

            string mode = args.Length >= 3 ? args[2] : "devices";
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
            if (mode == "settings")
            {
                ((RadioButton)window.FindName("NavSettings")).IsChecked = true;
                model.RestorePoint = true;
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
                model.Networks.Add(new NumberItem { Owner = model, Network = new NetworkName {
                    Name = "네트워크 2", NewName = "네트워크", IsConnected = true } });
                model.Networks.Add(new NumberItem { Owner = model, Network = new NetworkName {
                    Name = "네트워크 3", LastSeen = DateTime.Today.AddDays(-800) } });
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
