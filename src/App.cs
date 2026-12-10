// 프로그램의 시작점. 창을 띄우고, 버튼·메뉴를 동작에 연결하고, 검사와 제거를 실행합니다.
// 화면 모양은 MainWindow.xaml, 색상은 Theme.Light.xaml / Theme.Dark.xaml 에 있습니다.
// exe 옆에 같은 이름의 .xaml 파일이 있으면 그 파일을 우선 사용합니다(빌드 없이 디자인 수정 가능).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

[assembly: AssemblyVersion("1.2.0")]
[assembly: AssemblyTitle("Ghost Drivers")]

namespace GhostDrivers
{
    static partial class App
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
        static List<string> excludeClass = new List<string> { "Bluetooth" };   // 꺼져 있는 블루투스 기기를 지우면 페어링이 풀려서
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
            bool justUpdated = args.Length == 1 && args[0] == UpdatedFlag;
            if (args.Length > 0 && args[0] != "--preview" && !justUpdated)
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
            ghost.SetBinding(GhostIcon.MoodProperty, "HomeMood");
            Find<Border>("StartIcon").Child = ghost;
            GhostIcon beggar = new GhostIcon { HasTile = false, Width = 142, Height = 142 };
            beggar.SetBinding(GhostIcon.MoodProperty, "AboutMood");
            Find<Canvas>("AboutGhost").Children.Add(beggar);
            Wire();

#if PREVIEW
            if (args.Length >= 2 && args[0] == "--preview")
                return Preview.Run(app, window, model, args, excludeClass, excludeName);
#endif
            model.InStartMenu = StartMenu.IsAdded;
            SaveSettingsOnChange();
            WireUpdate(justUpdated);
            if (model.ScanOnStart) window.ContentRendered += async (s, e) => await Rescan();
            return app.Run(window);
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

            WireCoffee();
            WatchDevices();
            WireSettings();
            ((FrameworkElement)Find<FrameworkElement>(DevicesPage).Parent).SizeChanged += (s, e) => FitExamples();
            Find<ItemsControl>("DeviceList").ItemTemplateSelector = new DeviceRowTemplate();

            ShowPage(HomePage);
        }

        // ── 화면 전환 ────────────────────────────────────

        public static void ShowPage(string page)
        {
            foreach (string name in AllPages)
                Find<FrameworkElement>(name).Visibility = name == page ? Visibility.Visible : Visibility.Collapsed;
            currentPage = page;
            if (page != HomePage) model.HomeMood = GhostMood.Driving;
            if (page == DevicesPage) model.ActiveTab = MainModel.DevicesTab;
            if (page == AppsPage) model.ActiveTab = MainModel.AppsTab;
            if (page == DriversPage) model.ActiveTab = MainModel.DriversTab;
            if (page == RenumberPage) model.ActiveTab = MainModel.RenumberTab;
            if (page == TracesPage) model.ActiveTab = MainModel.TracesTab;
            bool isTab = page != HomePage && page != SettingsPage;
            Find<FrameworkElement>("ActionBar").Visibility = isTab ? Visibility.Visible : Visibility.Collapsed;
            ShowExample(page);
        }

        // ── 탭 오른쪽 위의 예시 그림 ─────────────────────

        // 그리는 데 시간이 걸려서 탭을 처음 열 때 그림
        static readonly Dictionary<string, Func<FrameworkElement>> examples = new Dictionary<string, Func<FrameworkElement>>
        {
            { DevicesPage, Examples.Devices },
            { AppsPage, Examples.Apps },
            { DriversPage, Examples.Drivers },
            { RenumberPage, Examples.Renumber },
            { TracesPage, Examples.Traces },
        };

        static ContentControl ExampleSlot(string page)
        {
            return Find<ContentControl>(page.Replace("Page", "Example"));
        }

        static void ShowExample(string page)
        {
            if (!examples.ContainsKey(page)) return;
            ContentControl slot = ExampleSlot(page);
            if (slot.Content == null) slot.Content = examples[page]();
            FitExamples();
        }

        // 언어가 바뀌면 새 언어로 다시 그리게 비움
        static void ClearExamples()
        {
            foreach (string page in examples.Keys) ExampleSlot(page).Content = null;
            ShowExample(currentPage);
        }

        // 창 크기에 맞춰 폭 계산
        static void FitExamples()
        {
            if (examples.ContainsKey(currentPage)) Examples.Fit(examples.Keys.Select(ExampleSlot).ToList());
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
}
