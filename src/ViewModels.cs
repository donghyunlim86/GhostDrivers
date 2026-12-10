// 화면에 바인딩되는 상태 모델.
// 유령 장치·드라이버·앱 목록과 선택 상태, 진행 상황을 담고, 바뀌면 화면에 알립니다.
// XAML의 {Binding 이름} 은 여기의 속성 이름을 가리키므로 이름을 바꾸면 화면이 끊깁니다.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;

namespace GhostDrivers
{
    // ── 바인딩 기반 ──────────────────────────────────────
    abstract class Observable : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        // 모든 바인딩을 다시 읽게 함 (언어를 바꿨을 때)
        public void RefreshAll()
        {
            Raise("");
        }

        protected void Raise(params string[] names)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler == null) return;
            foreach (string name in names)
                handler(this, new PropertyChangedEventArgs(name));
        }

        // 값을 넣고 알림을 보냄. 값이 같아도 알림은 보냄 (원래 동작 그대로).
        protected void Set<T>(ref T field, T value, params string[] names)
        {
            field = value;
            Raise(names);
        }
    }

    // ── 날짜와 용량을 짧은 글자로 ────────────────────────
    static class Format
    {
        // 예: "2년 전 연결"
        public static string Seen(DateTime? date)
        {
            if (date == null) return null;
            int days = (int)(DateTime.Today - date.Value.Date).TotalDays;
            if (days < 1) return Loc.T("SeenToday");
            if (days < 30) return Loc.N("SeenDays", days);
            if (days < 365) return Loc.N("SeenMonths", days / 30);
            return Loc.N("SeenYears", days / 365);
        }

        public static string SeenTip(DateTime? date)
        {
            return date == null ? null : Loc.T("SeenTip", date.Value.ToString("yyyy-MM-dd"));
        }

        // 예: "864 MB". 1 MB 가 안 되면 null.
        public static string Size(long bytes)
        {
            double megabytes = bytes / 1048576.0;
            if (megabytes < 1) return null;
            CultureInfo culture = CultureInfo.GetCultureInfo(Loc.Language);
            return megabytes < 1000
                ? Loc.T("SizeMB", Math.Round(megabytes).ToString("0", culture))
                : Loc.T("SizeGB", (megabytes / 1024).ToString("0.0", culture));
        }
    }

    // ── 유령 장치 한 줄 ──────────────────────────────────
    // 결과 상태: "" (대기), "Removed", "Failed", "Skipped"
    class DeviceItem : Observable
    {
        public GroupItem Group;
        public MainModel Owner;
        public GhostDevice Source;

        bool isChecked;
        bool matches = true;
        string status = "";

        // ini 의 ExcludeClass / ExcludeName 에 걸린 장치: '모두 선택' 할 때 건너뜀
        public bool IsExcluded;

        public string Name { get { return Source.Name; } }
        public string InstanceId { get { return Source.InstanceId; } }
        public string LastSeenText { get { return Format.Seen(Source.LastSeen); } }
        public string LastSeenTip { get { return Format.SeenTip(Source.LastSeen); } }
        public string Glyph { get { return Group == null ? "" : Group.Glyph; } }

        public string DriverLabel
        {
            get
            {
                if (!DeviceScanner.IsOemInf(Source.InfName)) return null;
                if (Source.Provider == null) return Source.InfName;
                return Source.InfName + " · " + Source.Provider;
            }
        }

        public Visibility DriverVisibility
        {
            get { return DriverLabel == null ? Visibility.Collapsed : Visibility.Visible; }
        }

        public bool IsChecked
        {
            get { return isChecked; }
            set
            {
                if (isChecked == value || !CanEdit) return;
                isChecked = value;
                Raise("IsChecked");
                if (Group != null) Group.Refresh();
                if (Owner != null) Owner.OnSelectionChanged();
            }
        }

        public bool Matches
        {
            get { return matches; }
            set { Set(ref matches, value, "Visibility"); }
        }

        public Visibility Visibility { get { return matches ? Visibility.Visible : Visibility.Collapsed; } }

        public string Status { get { return status; } }
        public string StatusText { get; private set; }
        public bool CanEdit { get { return status == ""; } }
        public bool IsPendingRemoval { get { return isChecked && CanEdit; } }

        // 그룹·전체 선택처럼 여러 줄을 한꺼번에 바꿀 때: 상위 갱신은 호출한 쪽이 한 번만 함
        public void SetCheckedSilently(bool value)
        {
            if (!CanEdit || isChecked == value) return;
            isChecked = value;
            Raise("IsChecked");
        }

        public void SetStatus(string newStatus, string text)
        {
            status = newStatus;
            StatusText = text;
            Raise("Status", "StatusText", "CanEdit");
        }
    }

    // ── 장치 클래스별 묶음 ───────────────────────────────
    class GroupItem : Observable
    {
        public MainModel Owner;

        bool isExpanded = true;

        public string ClassName { get; set; }
        public string DisplayName { get { return ClassCatalog.DisplayName(ClassName); } }
        public string Glyph { get; set; }
        public ObservableCollection<DeviceItem> Devices { get; set; }

        public string Description
        {
            get { return string.IsNullOrEmpty(ClassName) ? Loc.T("GroupNoClass") : ClassName; }
        }

        public string CountText
        {
            get
            {
                int selected = CountChecked();
                if (selected == Devices.Count) return Loc.T("GroupCount", Devices.Count);
                return Loc.T("GroupCountPartial", selected, Devices.Count);
            }
        }

        // 일부만 선택되면 null (체크박스의 '중간' 상태)
        public bool? IsChecked
        {
            get
            {
                int selected = CountChecked();
                if (selected == 0) return false;
                return selected == Devices.Count ? (bool?)true : null;
            }
            set
            {
                bool check = value == true;
                foreach (DeviceItem device in Devices.Where(x => x.Matches))
                    device.SetCheckedSilently(check);
                Refresh();
                Owner.OnSelectionChanged();
            }
        }

        public bool IsExpanded
        {
            get { return isExpanded; }
            set { Set(ref isExpanded, value, "IsExpanded", "RowsVisibility"); }
        }

        public Visibility Visibility
        {
            get { return Devices.Any(d => d.Matches) ? Visibility.Visible : Visibility.Collapsed; }
        }

        public Visibility RowsVisibility { get { return isExpanded ? Visibility.Visible : Visibility.Collapsed; } }

        public void Refresh()
        {
            Raise("IsChecked", "CountText", "Visibility");
        }

        int CountChecked()
        {
            return Devices.Count(d => d.IsChecked);
        }
    }

    // ── 별도 설치 드라이버(oem*.inf) 한 줄 ───────────────
    class DriverItem : Observable
    {
        public MainModel Owner;
        public List<DeviceItem> Users = new List<DeviceItem>();

        bool isChecked;
        bool matches = true;
        string status = "";

        public string InfName { get; set; }
        public string OriginalInf { get; set; }
        public string Provider { get; set; }
        public string Version { get; set; }
        public string ClassName { get; set; }
        public bool IsOldVersion { get; set; }
        public long Size { get; set; }
        public string SizeText { get { return Format.Size(Size); } }

        // 장치 종류 이름·아이콘 (언어를 바꾸면 이름도 바뀌도록 읽을 때 계산)
        public string ClassDisplay { get { return ClassName == null ? null : ClassCatalog.DisplayName(ClassName); } }
        public string Glyph { get { return ClassCatalog.Glyph(ClassName); } }
        public InstalledApp App { get; set; }
        public bool AppShared { get; set; }

        public string OriginalLabel { get { return OriginalInf == null ? null : "(" + OriginalInf + ")"; } }

        public Visibility OldVersionVisibility
        {
            get { return IsOldVersion ? Visibility.Visible : Visibility.Collapsed; }
        }

        public string AppText
        {
            get
            {
                if (App == null) return null;
                return Loc.T("DriverApp", App.Name);
            }
        }

        // 설치 앱 줄에 마우스를 올리면 나오는 설명
        public string AppNote
        {
            get
            {
                if (App == null) return null;
                return Loc.T(AppShared ? "DriverAppSharedTip" : "DriverAppRemovableTip");
            }
        }

        public Visibility AppVisibility { get { return App == null ? Visibility.Collapsed : Visibility.Visible; } }

        public string Detail
        {
            get
            {
                List<string> parts = new List<string>();
                if (Provider != null) parts.Add(Provider);
                if (ClassDisplay != null) parts.Add(ClassDisplay);
                if (Version != null) parts.Add("v" + Version);
                if (Users.Count == 0) parts.Add(Loc.T("DriverNoUsers"));
                return string.Join("  ·  ", parts);
            }
        }

        // 이 드라이버를 쓰는 유령 장치 중 아직 남은 것 (드라이버를 지우면 함께 지워짐)
        public List<DeviceItem> RemainingUsers
        {
            get { return Users.Where(u => u.Status != "Removed").ToList(); }
        }

        // 예: "유령 장치 4개 · 함께 지워짐"
        public string LinkedText
        {
            get
            {
                int count = RemainingUsers.Count;
                return count == 0 ? null : Loc.N("DriverLinkedDevices", count);
            }
        }

        public Visibility LinkedVisibility
        {
            get { return LinkedText != null && CanEdit ? Visibility.Visible : Visibility.Collapsed; }
        }

        // 연결 줄에 마우스를 올리면 나오는 장치 이름 (10개까지)
        public string UsersText
        {
            get
            {
                List<string> names = RemainingUsers.Select(u => u.Name).Distinct().ToList();
                return string.Join("\n", names.Take(10)) + (names.Count > 10 ? "\n" + Loc.T("UsersMore").Trim() : "");
            }
        }

        public bool CanToggle { get { return CanEdit; } }

        public bool IsChecked
        {
            get { return isChecked; }
            set
            {
                if (!CanToggle) return;
                isChecked = value;
                Raise("IsChecked");
                Owner.OnSelectionChanged();
            }
        }

        public bool Matches
        {
            get { return matches; }
            set { Set(ref matches, value, "Visibility"); }
        }

        public Visibility Visibility { get { return matches ? Visibility.Visible : Visibility.Collapsed; } }

        public string Status { get { return status; } }
        public string StatusText { get; private set; }
        public bool CanEdit { get { return status == ""; } }

        public void SetCheckedSilently(bool value)
        {
            if (!CanToggle) return;
            isChecked = value;
            Raise("IsChecked");
        }

        public void SetStatus(string newStatus, string text)
        {
            status = newStatus;
            StatusText = text;
            Raise("Status", "StatusText", "CanToggle", "LinkedText", "LinkedVisibility");
        }

        // 장치가 지워지면 연결 줄도 바뀜
        public void Refresh()
        {
            Raise("IsChecked", "CanToggle", "LinkedText", "LinkedVisibility", "UsersText");
        }
    }

    // ── 드라이버를 설치한 앱 (앱 탭의 한 줄) ─────────────
    class AppItem : Observable
    {
        public MainModel Owner;
        public InstalledApp App;
        public List<DriverItem> Drivers = new List<DriverItem>();

        bool isChecked;
        bool matches = true;
        string status = "";

        public string Name { get { return App.Name; } }

        public string Detail
        {
            get
            {
                List<string> parts = new List<string>();
                if (App.Publisher != null) parts.Add(App.Publisher);
                if (App.Version != null) parts.Add("v" + App.Version);
                parts.Add(App.MsiProductCode != null ? "Windows Installer" : Loc.T("AppUninstaller"));
                return string.Join("  ·  ", parts);
            }
        }

        public string DriversText
        {
            get { return Loc.T("AppDrivers", string.Join(", ", Drivers.Select(d => InfWithOriginal(d)))); }
        }

        public bool IsChecked
        {
            get { return isChecked; }
            set
            {
                if (!CanEdit) return;
                isChecked = value;
                Raise("IsChecked");
                Owner.OnSelectionChanged();
            }
        }

        public bool Matches
        {
            get { return matches; }
            set { Set(ref matches, value, "Visibility"); }
        }

        public Visibility Visibility { get { return matches ? Visibility.Visible : Visibility.Collapsed; } }

        public string Status { get { return status; } }
        public string StatusText { get; private set; }
        public bool CanEdit { get { return status == ""; } }

        public void SetCheckedSilently(bool value)
        {
            if (!CanEdit) return;
            isChecked = value;
            Raise("IsChecked");
        }

        public void SetStatus(string newStatus, string text)
        {
            status = newStatus;
            StatusText = text;
            Raise("Status", "StatusText", "CanEdit");
        }

        // oem12.inf (vendor.inf)
        static string InfWithOriginal(DriverItem driver)
        {
            if (driver.OriginalInf == null) return driver.InfName;
            return driver.InfName + " (" + driver.OriginalInf + ")";
        }
    }

    // ── 장치 번호 정리 탭의 한 줄 (번호가 붙은 연결된 장치) ──
    class RenumberItem : Observable
    {
        public MainModel Owner;
        public NumberedDevice Source;
        public List<DeviceItem> Ghosts = new List<DeviceItem>();   // 함께 지울 같은 이름의 유령 장치

        bool isChecked;
        bool matches = true;
        bool renameConnection = true;
        string status = "";

        public string Glyph { get { return ClassCatalog.Glyph(Source.ClassName); } }
        public string OldName { get { return Source.Name; } }
        public string NewName { get { return Source.NewName; } }
        public Visibility NewNameVisibility { get { return Source.Blocked ? Visibility.Collapsed : Visibility.Visible; } }

        public List<DeviceItem> RemainingGhosts { get { return Ghosts.Where(g => g.Status != "Removed").ToList(); } }

        public string GhostsText
        {
            get
            {
                int count = RemainingGhosts.Count;
                return count == 0 ? null : Loc.N("RenumberGhosts", count);
            }
        }
        public Visibility GhostsVisibility { get { return Visible(GhostsText != null && !Source.Blocked); } }
        public int GhostCount { get { return RemainingGhosts.Count; } }

        // 같은 장치가 하나 더 연결돼 있어 번호를 없앨 수는 없고 당기기만 함
        public string KeepText
        {
            get { return Source.NewNumber > 1 ? Loc.T("RenumberKeep", Source.Number, Source.NewNumber) : null; }
        }
        public Visibility KeepVisibility { get { return Visible(KeepText != null && !Source.Blocked); } }

        // 다시 설치하는 동안 무엇이 끊기는지
        public string WarnText
        {
            get
            {
                if (Source.Blocked) return null;
                switch (Source.ClassName.ToLowerInvariant())
                {
                    case "net": return Loc.T("RenumberWarnNet");
                    case "media":
                    case "audioendpoint": return Loc.T("RenumberWarnAudio");
                    case "display":
                    case "monitor": return Loc.T("RenumberWarnDisplay");
                    case "mouse":
                    case "keyboard":
                    case "hidclass": return Loc.T("RenumberWarnInput");
                    default: return Loc.T("RenumberWarn");
                }
            }
        }
        public Visibility WarnVisibility { get { return Visible(WarnText != null); } }

        public string BlockedText { get { return Source.Blocked ? Loc.T("RenumberBlocked") : null; } }
        public Visibility BlockedVisibility { get { return Visible(Source.Blocked); } }

        // 네트워크 연결 이름: "이더넷 2" → "이더넷"
        public string OldConnectionName { get { return Source.ConnectionName; } }
        public string NewConnectionName { get { return Source.NewConnectionName; } }
        public bool HasConnectionChange
        {
            get { return !Source.Blocked && Source.ConnectionName != null && Source.NewConnectionName != Source.ConnectionName; }
        }
        public Visibility ConnectionVisibility { get { return Visible(HasConnectionChange); } }

        public bool RenameConnection
        {
            get { return renameConnection; }
            set { Set(ref renameConnection, value, "RenameConnection"); }
        }

        public bool IsChecked
        {
            get { return isChecked; }
            set
            {
                if (!CanEdit) return;
                isChecked = value;
                Raise("IsChecked");
                Owner.OnSelectionChanged();
            }
        }

        public bool Matches
        {
            get { return matches; }
            set { Set(ref matches, value, "Visibility"); }
        }

        public Visibility Visibility { get { return matches ? Visibility.Visible : Visibility.Collapsed; } }

        public string Status { get { return status; } }
        public string StatusText { get; private set; }
        public bool CanEdit { get { return status == "" && !Source.Blocked; } }

        public void SetCheckedSilently(bool value)
        {
            if (!CanEdit) return;
            isChecked = value;
            Raise("IsChecked");
        }

        public void SetStatus(string newStatus, string text)
        {
            status = newStatus;
            StatusText = text;
            Raise("Status", "StatusText", "CanEdit");
        }

        public void Refresh()
        {
            Raise("GhostsText", "GhostsVisibility", "GhostCount");
        }

        static Visibility Visible(bool value)
        {
            return value ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    // ── 네트워크 이름(번호 정리 탭) · COM 포트와 필터(흔적 탭) 한 줄 ────
    class NumberItem : Observable
    {
        public MainModel Owner;
        public NetworkName Network;   // 네트워크 이름이면
        public int Port;              // COM 포트면 그 번호
        public FilterEntry Filter;    // 필터면

        bool isChecked;
        bool matches = true;
        string status = "";

        public string Key { get { return Network != null ? Network.Id.ToString() : Filter != null ? Filter.Key : OldName; } }
        public string Glyph { get { return ClassCatalog.Glyph(Network != null ? "Net" : Filter != null ? Filter.ClassName : "Ports"); } }
        public string OldName { get { return Network != null ? Network.Name : Filter != null ? Filter.Service : "COM" + Port; } }
        public string Detail { get { return Filter == null ? null : ClassCatalog.DisplayName(Filter.ClassName); } }
        public Visibility DetailVisibility { get { return Detail != null ? Visibility.Visible : Visibility.Collapsed; } }
        public string NewName { get { return Network == null ? null : Network.NewName; } }
        public Visibility NewNameVisibility { get { return NewName != null ? Visibility.Visible : Visibility.Collapsed; } }

        // 사라질 이름 (바뀌거나 지워짐)은 줄을 그음
        public bool IsStruck { get { return Network != null; } }

        public string Note
        {
            get
            {
                if (Filter != null) return Loc.T("FilterMissing");
                if (Network == null) return Loc.T("ComUnused");
                return Network.IsConnected ? Loc.T("NetConnected") : Format.Seen(Network.LastSeen);
            }
        }
        public string NoteTip { get { return Network == null ? null : Format.SeenTip(Network.LastSeen); } }

        public bool IsChecked
        {
            get { return isChecked; }
            set
            {
                if (!CanEdit) return;
                isChecked = value;
                Raise("IsChecked");
                Owner.OnSelectionChanged();
            }
        }

        public bool Matches
        {
            get { return matches; }
            set { Set(ref matches, value, "Visibility"); }
        }

        public Visibility Visibility { get { return matches ? Visibility.Visible : Visibility.Collapsed; } }

        public string Status { get { return status; } }
        public string StatusText { get; private set; }
        public bool CanEdit { get { return status == ""; } }

        public void SetCheckedSilently(bool value)
        {
            if (!CanEdit) return;
            isChecked = value;
            Raise("IsChecked");
        }

        public void SetStatus(string newStatus, string text)
        {
            status = newStatus;
            StatusText = text;
            Raise("Status", "StatusText", "CanEdit");
        }
    }

    // ── 창 전체 ──────────────────────────────────────────
    // ── 검사 진행 화면의 단계 (장치 · 드라이버 패키지 · 앱 · 번호 정리 · 흔적) ──

    class ScanStepItem : Observable
    {
        public const string Waiting = "Waiting";
        public const string Active = "Active";
        public const string Done = "Done";

        readonly string nameKey;
        public ScanStepItem(string glyph, string nameKey)
        {
            Glyph = glyph;
            this.nameKey = nameKey;
        }

        public string Glyph { get; private set; }
        public string Name { get { return Loc.T(nameKey); } }

        string state = Waiting;
        public string State
        {
            get { return state; }
            set { Set(ref state, value, "State", "Caption"); }
        }

        int found;
        public int Found
        {
            get { return found; }
            set { Set(ref found, value, "Found", "Caption"); }
        }

        public string Caption
        {
            get { return state == Waiting ? Loc.T("ScanWaiting") : Loc.N("ScanFound", found); }
        }
    }
    class MainModel : Observable
    {
        public List<DeviceItem> AllDevices = new List<DeviceItem>();

        string statusText = "";
        double progress;
        bool isBusy;
        string contentState = "Loading";   // "Loading" | "Empty" | "List"
        bool restorePoint;
        bool writeLog = true;
        bool backup;
        bool scanOnStart;
        int oldMonths = 12;

        public MainModel()
        {
            Groups = new ObservableCollection<GroupItem>();
            Drivers = new ObservableCollection<DriverItem>();
            Apps = new ObservableCollection<AppItem>();
            Renumbers = new ObservableCollection<RenumberItem>();
            Networks = new ObservableCollection<NumberItem>();
            ComPortItems = new ObservableCollection<NumberItem>();
            FilterItems = new ObservableCollection<NumberItem>();
        }

        // ── 목록 ─────────────────────────────────────────

        public ObservableCollection<GroupItem> Groups { get; private set; }
        public ObservableCollection<DriverItem> Drivers { get; private set; }
        public ObservableCollection<AppItem> Apps { get; private set; }
        public ObservableCollection<RenumberItem> Renumbers { get; private set; }
        public ObservableCollection<NumberItem> Networks { get; private set; }
        public ObservableCollection<NumberItem> ComPortItems { get; private set; }
        public ObservableCollection<NumberItem> FilterItems { get; private set; }
        public IEnumerable<NumberItem> TraceItems { get { return FilterItems.Concat(ComPortItems); } }
        IEnumerable<NumberItem> NumberItems { get { return Networks.Concat(TraceItems); } }

        // ── 화면 상태 ────────────────────────────────────

        public string StatusText
        {
            get { return statusText; }
            set { Set(ref statusText, value, "StatusText"); }
        }

        public double Progress
        {
            get { return progress; }
            set { Set(ref progress, value, "Progress", "ProgressVisibility"); }
        }

        public bool IsBusy
        {
            get { return isBusy; }
            set { Set(ref isBusy, value, "IsBusy", "IsIdle", "ProgressVisibility", "CanRemove", "CanRescan"); }
        }

        // 탭의 '다시 검사'를 눌러 검사하는 중
        bool isRefreshing;
        public bool IsRefreshing
        {
            get { return isRefreshing; }
            set { Set(ref isRefreshing, value, "IsRefreshing", "CanRescan"); }
        }

        public bool CanRescan { get { return !isBusy && !isRefreshing; } }

        public bool IsIdle { get { return !isBusy; } }

        // ── 검사 진행 ────────────────────────────────────

        static readonly string[] ScanTitleKeys = { "ScanningDevices", "ScanningDrivers", "ScanningApps", "ScanningRenumber", "ScanningTraces" };

        readonly ObservableCollection<ScanStepItem> scanSteps = new ObservableCollection<ScanStepItem>
        {
            new ScanStepItem("", "NavDevices"),
            new ScanStepItem("", "NavDrivers"),
            new ScanStepItem("", "NavApps"),
            new ScanStepItem("#", "NavRenumber"),
            new ScanStepItem("Traces", "NavTraces"),
        };
        public ObservableCollection<ScanStepItem> ScanSteps { get { return scanSteps; } }

        ScanProgress scan = new ScanProgress();
        public string ScanTitle { get { return Loc.T(ScanTitleKeys[scan.Step]); } }
        public string ScanCount { get { return scan.Total > 1 ? scan.Done + " / " + scan.Total : ""; } }
        public string ScanCurrent { get { return scan.Current ?? ""; } }
        public double ScanPercent { get { return scan.Percent ?? 100 * scan.Fraction; } }

        public void ResetScan()
        {
            ApplyScanProgress(new ScanProgress());
            foreach (ScanStepItem step in scanSteps)
            {
                step.State = ScanStepItem.Waiting;
                step.Found = 0;
            }
            scanSteps[0].State = ScanStepItem.Active;
        }

        public void ApplyScanProgress(ScanProgress progress)
        {
            scan = progress;
            for (int i = 0; i < scanSteps.Count; i++)
            {
                if (i < progress.Step) scanSteps[i].State = ScanStepItem.Done;
                if (i == progress.Step)
                {
                    scanSteps[i].State = progress.Total > 0 && progress.Done >= progress.Total
                        ? ScanStepItem.Done : ScanStepItem.Active;
                    scanSteps[i].Found = progress.Found;
                }
            }
            Raise("ScanTitle", "ScanCount", "ScanCurrent", "ScanPercent");
        }

        // 한 번이라도 검사했는지 (그 전엔 시작 화면을 보여 줌)
        bool hasScanned;
        public bool HasScanned
        {
            get { return hasScanned; }
            set { Set(ref hasScanned, value, "HasScanned", "IntroVisibility", "ScanVisibility", "HomeVisibility", "CountsVisibility", "HomeFreeVisibility"); }
        }

        bool isScanning;
        public bool IsScanning
        {
            get { return isScanning; }
            set { Set(ref isScanning, value, "IsScanning", "ScanVisibility", "HomeVisibility", "CountsVisibility", "HomeFreeVisibility"); }
        }

        string scanError;
        public string ScanError
        {
            get { return scanError; }
            set { Set(ref scanError, value, "ScanError", "CountsVisibility", "HomeFreeVisibility"); }
        }

        // 홈: 첫 검사 전엔 소개 + 검사 버튼, 검사 후엔 탭별 개수 + 다시 검사 버튼 (검사 중엔 진행 표시만)
        public Visibility IntroVisibility { get { return hasScanned ? Visibility.Collapsed : Visibility.Visible; } }
        public Visibility ScanVisibility { get { return !hasScanned && !isScanning ? Visibility.Visible : Visibility.Collapsed; } }
        public Visibility HomeVisibility { get { return hasScanned && !isScanning ? Visibility.Visible : Visibility.Collapsed; } }
        public Visibility CountsVisibility
        {
            get { return scanError == null ? HomeVisibility : Visibility.Collapsed; }
        }

        public Visibility ProgressVisibility
        {
            get { return isBusy && progress > 0 ? Visibility.Visible : Visibility.Collapsed; }
        }

        public string ContentState
        {
            get { return contentState; }
            set { Set(ref contentState, value, "ContentState", "DeviceEmptyText", "DriverEmptyText", "AppEmptyText", "RenumberEmptyText"); }
        }

        public string AppVersion
        {
            get { return Loc.T("Version", typeof(MainModel).Assembly.GetName().Version.ToString(3)); }
        }

        // ── 설정 ─────────────────────────────────────────

        public bool RestorePoint
        {
            get { return restorePoint; }
            set { Set(ref restorePoint, value, "RestorePoint", "RestorePointText"); }
        }

        public string RestorePointText { get { return Loc.T(restorePoint ? "On" : "Off"); } }

        public bool WriteLog
        {
            get { return writeLog; }
            set { Set(ref writeLog, value, "WriteLog", "WriteLogText"); }
        }

        public string WriteLogText { get { return Loc.T(writeLog ? "On" : "Off"); } }

        public bool Backup
        {
            get { return backup; }
            set { Set(ref backup, value, "Backup", "BackupText"); }
        }

        public string BackupText { get { return Loc.T(backup ? "On" : "Off"); } }

        public bool ScanOnStart
        {
            get { return scanOnStart; }
            set { Set(ref scanOnStart, value, "ScanOnStart", "ScanOnStartText"); }
        }

        public string ScanOnStartText { get { return Loc.T(scanOnStart ? "On" : "Off"); } }

        // '오래된 것 선택'의 기준 (개월)
        public int OldMonths
        {
            get { return oldMonths; }
            set { Set(ref oldMonths, value, "OldMonths", "SelectOldText", "SelectOldTip"); }
        }

        public string SelectOldText { get { return Loc.T("SelectOld", PeriodText(oldMonths)); } }
        public string SelectOldTip { get { return Loc.T("SelectOldTip", PeriodText(oldMonths)); } }

        // 예: 6개월, 1년
        public static string PeriodText(int months)
        {
            return months % 12 == 0 ? Loc.N("PeriodYears", months / 12) : Loc.N("PeriodMonths", months);
        }

        // ── 개수와 안내 문구 ─────────────────────────────

        public int DeviceCount { get { return AllDevices.Count; } }
        public int DriverCount { get { return Drivers.Count; } }
        public int AppCount { get { return Apps.Count; } }
        public int RenumberCount { get { return Renumbers.Count + Networks.Count; } }
        public int TraceCount { get { return TraceItems.Count(); } }

        // 번호 정리 · 흔적 탭의 묶음 제목
        public Visibility DeviceNamesVisibility { get { return Renumbers.Any(x => x.Matches) ? Visibility.Visible : Visibility.Collapsed; } }
        public Visibility NetworksVisibility { get { return Networks.Any(x => x.Matches) ? Visibility.Visible : Visibility.Collapsed; } }
        public Visibility FiltersVisibility { get { return FilterItems.Any(x => x.Matches) ? Visibility.Visible : Visibility.Collapsed; } }
        public Visibility ComPortsVisibility { get { return ComPortItems.Any(x => x.Matches) ? Visibility.Visible : Visibility.Collapsed; } }

        // 홈: 안 쓰는 드라이버를 모두 지우면 늘어나는 공간, 예: "정리하면 1.9 GB 확보"
        public string HomeFreeText
        {
            get
            {
                string size = Format.Size(Drivers.Sum(d => d.Size));
                return size == null ? null : Loc.T("HomeFree", size);
            }
        }
        public Visibility HomeFreeVisibility { get { return HomeFreeText == null ? Visibility.Collapsed : CountsVisibility; } }

        public string RenumberEmptyText
        {
            get
            {
                if (RenumberCount != 0 || contentState == "Loading") return null;
                return Loc.T("RenumberEmpty");
            }
        }

        public string TraceEmptyText
        {
            get
            {
                if (TraceCount != 0 || contentState == "Loading") return null;
                return Loc.T("TracesEmpty");
            }
        }

        // 검사가 끝났는데 비어 있을 때만 보이는 문구
        public string DeviceEmptyText { get { return contentState == "Empty" ? Loc.T("NoGhosts") : null; } }

        public string DriverEmptyText
        {
            get
            {
                if (Drivers.Count != 0 || contentState == "Loading") return null;
                return Loc.T("DriversEmpty");
            }
        }

        public string AppEmptyText
        {
            get
            {
                if (Apps.Count != 0 || contentState == "Loading") return null;
                return Loc.T("AppsEmpty");
            }
        }

        // ── 선택 ─────────────────────────────────────────

        public int SelectedDeviceCount { get { return AllDevices.Count(d => d.IsPendingRemoval); } }
        public int SelectedDriverCount { get { return Drivers.Count(d => d.IsChecked && d.CanEdit); } }
        public int SelectedAppCount { get { return Apps.Count(a => a.IsChecked && a.CanEdit); } }
        public int SelectedRenumberCount { get { return Renumbers.Count(r => r.IsChecked && r.CanEdit) + Networks.Count(n => n.IsChecked && n.CanEdit); } }
        public int SelectedTraceCount { get { return TraceItems.Count(n => n.IsChecked && n.CanEdit); } }

        public string RenumberSelectionText
        {
            get { return SelectionText(Renumbers.Count(r => !r.Source.Blocked) + Networks.Count, SelectedRenumberCount); }
        }

        public string TraceSelectionText
        {
            get { return SelectionText(TraceCount, SelectedTraceCount); }
        }

        public string DeviceSelectionText
        {
            get { return SelectionText(AllDevices.Count, SelectedDeviceCount); }
        }

        public string DriverSelectionText
        {
            get
            {
                string size = Format.Size(Drivers.Where(d => d.IsChecked && d.CanEdit).Sum(d => d.Size));
                return SelectionText(Drivers.Count, SelectedDriverCount) + (size == null ? "" : "  ·  " + size);
            }
        }

        public string AppSelectionText
        {
            get { return SelectionText(Apps.Count, SelectedAppCount); }
        }

        // ── 지금 보고 있는 탭 ────────────────────────────
        // 제거 버튼은 이 탭에서 선택한 것만 지움. 탭마다 하나씩 순서대로 정리하는 흐름.

        public const string DevicesTab = "Devices";
        public const string AppsTab = "Apps";
        public const string DriversTab = "Drivers";
        public const string RenumberTab = "Renumber";
        public const string TracesTab = "Traces";

        string activeTab = DevicesTab;

        public string ActiveTab
        {
            get { return activeTab; }
            set { Set(ref activeTab, value, "ActiveTab", "ActionText", "CanRemove"); }
        }

        public int PendingDeviceCount { get { return activeTab == DevicesTab ? SelectedDeviceCount : 0; } }
        public int PendingAppCount { get { return activeTab == AppsTab ? SelectedAppCount : 0; } }
        public int PendingDriverCount { get { return activeTab == DriversTab ? SelectedDriverCount : 0; } }
        public int PendingRenumberCount { get { return activeTab == RenumberTab ? SelectedRenumberCount : 0; } }
        public int PendingTraceCount { get { return activeTab == TracesTab ? SelectedTraceCount : 0; } }

        // 예: "장치 3개 제거"
        public string ActionText
        {
            get
            {
                if (PendingDeviceCount > 0) return Loc.N("ActionDevices", PendingDeviceCount);
                if (PendingAppCount > 0) return Loc.N("ActionApps", PendingAppCount);
                if (PendingDriverCount > 0) return Loc.N("ActionDrivers", PendingDriverCount);
                if (PendingRenumberCount > 0) return Loc.N("ActionRenumber", PendingRenumberCount);
                if (PendingTraceCount > 0) return Loc.N("ActionTraces", PendingTraceCount);
                return Loc.T("ActionNone");
            }
        }

        public bool CanRemove
        {
            get
            {
                if (isBusy) return false;
                return PendingDeviceCount > 0 || PendingAppCount > 0 || PendingDriverCount > 0 || PendingRenumberCount > 0 || PendingTraceCount > 0;
            }
        }

        // ── 함께 지워지는 것 ─────────────────────────────

        // 드라이버를 지우면: 그 드라이버를 쓰는 유령 장치도 함께
        public List<DeviceItem> DevicesUsing(IEnumerable<DriverItem> drivers)
        {
            return drivers.SelectMany(d => d.RemainingUsers).Where(u => u.CanEdit).Distinct().ToList();
        }

        // 장치를 지우면: 그 장치들이 쓰던 드라이버 중, 남은 장치가 더 이상 쓰지 않게 되는 것만 함께
        // (같은 드라이버를 쓰는 다른 장치가 남아 있으면 드라이버는 남김)
        public List<DriverItem> DriversFreedBy(ICollection<DeviceItem> devices)
        {
            return Drivers.Where(d => d.CanEdit
                                   && d.RemainingUsers.Count > 0
                                   && d.RemainingUsers.All(devices.Contains))
                          .ToList();
        }

        public void OnSelectionChanged()
        {
            foreach (DriverItem driver in Drivers)
                driver.Refresh();
            foreach (RenumberItem item in Renumbers)
                item.Refresh();
            Raise("ActionText", "CanRemove", "DeviceSelectionText", "DriverSelectionText", "AppSelectionText", "RenumberSelectionText", "TraceSelectionText");
        }

        public void SetAllDevices(bool value)
        {
            // 모두 선택은 ini 의 제외 목록을 건너뜀 (직접 체크하는 건 가능)
            foreach (DeviceItem device in AllDevices.Where(x => x.Matches && !(value && x.IsExcluded)))
                device.SetCheckedSilently(value);
            foreach (GroupItem group in Groups)
                group.Refresh();
            OnSelectionChanged();
        }

        // 마지막 연결이 설정한 기간보다 오래된 장치를 선택에 더함 (날짜를 모르는 장치는 빼고)
        public void SelectOldDevices()
        {
            DateTime limit = DateTime.Now.AddMonths(-oldMonths);
            foreach (DeviceItem device in AllDevices.Where(x => x.Matches && !x.IsExcluded && x.Source.LastSeen < limit))
                device.SetCheckedSilently(true);
            foreach (GroupItem group in Groups)
                group.Refresh();
            OnSelectionChanged();
        }

        public void SetAllApps(bool value)
        {
            foreach (AppItem app in Apps.Where(x => x.Matches))
                app.SetCheckedSilently(value);
            OnSelectionChanged();
        }

        public void SetAllDrivers(bool value)
        {
            foreach (DriverItem driver in Drivers.Where(x => x.Matches))
                driver.SetCheckedSilently(value);
            OnSelectionChanged();
        }

        // 언어를 바꾼 뒤: 코드에서 만든 글자를 새 언어로 다시 그림
        public void RefreshTexts()
        {
            RefreshAll();
            foreach (GroupItem group in Groups) group.RefreshAll();
            foreach (DriverItem driver in Drivers) driver.RefreshAll();
            foreach (AppItem app in Apps) app.RefreshAll();
            foreach (RenumberItem item in Renumbers) item.RefreshAll();
            foreach (NumberItem item in NumberItems) item.RefreshAll();
            foreach (DeviceItem device in AllDevices) device.RefreshAll();
            foreach (ScanStepItem step in scanSteps) step.RefreshAll();
        }

        public void RaiseAll()
        {
            Raise("ActionText", "CanRemove");
        }

        // ── 제거 후 정리 ─────────────────────────────────

        // 지운 항목은 목록에서 뺌 (실패한 항목은 사유와 함께 남김). 다시 검사하지 않아도 목록이 맞게 보이도록.
        public void DropRemoved()
        {
            loaded = null;
            AllDevices.RemoveAll(d => d.Status == "Removed");
            foreach (GroupItem group in Groups.ToList())
            {
                foreach (DeviceItem device in group.Devices.Where(d => d.Status == "Removed").ToList())
                    group.Devices.Remove(device);
                if (group.Devices.Count == 0) Groups.Remove(group);
                else group.Refresh();
            }
            foreach (DriverItem driver in Drivers.Where(d => d.Status == "Removed").ToList())
                Drivers.Remove(driver);
            foreach (AppItem app in Apps.ToList())
            {
                app.Drivers.RemoveAll(d => d.Status == "Removed");
                // 앱을 지웠거나, 그 앱이 설치한 드라이버가 다른 탭에서 모두 지워졌으면 목록에서 뺌
                if (app.Status == "Removed" || app.Drivers.Count == 0) Apps.Remove(app);
            }
            foreach (RenumberItem item in Renumbers.Where(r => r.Status == "Removed").ToList())
                Renumbers.Remove(item);
            foreach (NumberItem item in NumberItems.Where(n => n.Status == "Removed").ToList())
            {
                Networks.Remove(item);
                ComPortItems.Remove(item);
                FilterItems.Remove(item);
            }

            ContentState = AllDevices.Count == 0 ? "Empty" : "List";
            Raise("DeviceCount", "DriverCount", "DriverEmptyText", "AppCount", "AppEmptyText",
                  "RenumberCount", "RenumberEmptyText", "DeviceNamesVisibility", "NetworksVisibility",
                  "TraceCount", "TraceEmptyText", "FiltersVisibility", "ComPortsVisibility",
                  "HomeFreeText", "HomeFreeVisibility");
            foreach (AppItem app in Apps) app.RefreshAll();
            OnSelectionChanged();
        }

        // ── 데이터 채우기 ────────────────────────────────

        public void Load(ScanResult result, IList<string> excludeClass, IList<string> excludeName)
        {
            loaded = Signature(result);
            Groups.Clear();
            Drivers.Clear();
            Apps.Clear();
            Renumbers.Clear();
            Networks.Clear();
            ComPortItems.Clear();
            FilterItems.Clear();
            AllDevices.Clear();

            LoadDevices(result, excludeClass, excludeName);
            LoadDrivers(result);
            LoadApps();
            LoadRenumbers(result);
            LoadNumbers(result);

            ContentState = AllDevices.Count == 0 ? "Empty" : "List";
            Raise("DeviceCount", "DriverCount", "DriverEmptyText", "AppCount", "AppEmptyText",
                  "RenumberCount", "RenumberEmptyText", "DeviceNamesVisibility", "NetworksVisibility",
                  "TraceCount", "TraceEmptyText", "FiltersVisibility", "ComPortsVisibility",
                  "HomeFreeText", "HomeFreeVisibility");
            OnSelectionChanged();
        }

        // 다시 검사한 결과로 바꾸되 체크·접은 묶음은 그대로 둠. 달라진 게 없으면 목록을 건드리지 않음.
        // keepFailed: 제거에 실패한 항목의 사유도 그대로 둠 (자동 업데이트). false 면 다시 시도할 수 있게 지움.
        public void Reload(ScanResult result, IList<string> excludeClass, IList<string> excludeName, bool keepFailed)
        {
            if (keepFailed && Signature(result) == loaded) return;

            HashSet<string> devices = Keys(AllDevices.Where(d => d.IsChecked), DeviceKey);
            HashSet<string> drivers = Keys(Drivers.Where(d => d.IsChecked), DriverKey);
            HashSet<string> apps = Keys(Apps.Where(a => a.IsChecked), AppKey);
            HashSet<string> renumbers = Keys(Renumbers.Where(r => r.IsChecked), RenumberKey);
            HashSet<string> numbers = Keys(NumberItems.Where(n => n.IsChecked), n => n.Key);
            HashSet<string> keepConnection = Keys(Renumbers.Where(r => !r.RenameConnection), RenumberKey);
            HashSet<string> collapsed = Keys(Groups.Where(g => !g.IsExpanded), g => g.ClassName);

            Dictionary<string, string> failedDevices = Failed(AllDevices, d => d.Status, DeviceKey, d => d.StatusText);
            Dictionary<string, string> failedDrivers = Failed(Drivers, d => d.Status, DriverKey, d => d.StatusText);
            Dictionary<string, string> failedApps = Failed(Apps, a => a.Status, AppKey, a => a.StatusText);
            Dictionary<string, string> failedRenumbers = Failed(Renumbers, r => r.Status, RenumberKey, r => r.StatusText);

            Dictionary<string, string> failedNumbers = Failed(NumberItems, n => n.Status, n => n.Key, n => n.StatusText);

            Load(result, excludeClass, excludeName);

            string reason;
            foreach (DeviceItem device in AllDevices)
            {
                if (keepFailed && failedDevices.TryGetValue(DeviceKey(device), out reason)) device.SetStatus("Failed", reason);
                if (devices.Contains(DeviceKey(device))) device.SetCheckedSilently(true);
            }
            foreach (DriverItem driver in Drivers)
            {
                if (keepFailed && failedDrivers.TryGetValue(DriverKey(driver), out reason)) driver.SetStatus("Failed", reason);
                if (drivers.Contains(DriverKey(driver))) driver.SetCheckedSilently(true);
            }
            foreach (AppItem app in Apps)
            {
                if (keepFailed && failedApps.TryGetValue(AppKey(app), out reason)) app.SetStatus("Failed", reason);
                if (apps.Contains(AppKey(app))) app.SetCheckedSilently(true);
            }
            foreach (RenumberItem item in Renumbers)
            {
                if (keepFailed && failedRenumbers.TryGetValue(RenumberKey(item), out reason)) item.SetStatus("Failed", reason);
                if (renumbers.Contains(RenumberKey(item))) item.SetCheckedSilently(true);
                if (keepConnection.Contains(RenumberKey(item))) item.RenameConnection = false;
            }
            foreach (NumberItem item in NumberItems)
            {
                if (keepFailed && failedNumbers.TryGetValue(item.Key, out reason)) item.SetStatus("Failed", reason);
                if (numbers.Contains(item.Key)) item.SetCheckedSilently(true);
            }
            foreach (GroupItem group in Groups)
            {
                if (collapsed.Contains(group.ClassName)) group.IsExpanded = false;
                group.Refresh();
            }
            OnSelectionChanged();
        }

        static string DeviceKey(DeviceItem device) { return device.InstanceId; }
        static string DriverKey(DriverItem driver) { return driver.InfName + "|" + driver.OriginalInf + "|" + driver.Version; }
        static string AppKey(AppItem app) { return app.App.Id; }
        static string RenumberKey(RenumberItem item) { return item.Source.InstanceId; }

        static HashSet<string> Keys<T>(IEnumerable<T> items, Func<T, string> key)
        {
            return new HashSet<string>(items.Select(key), StringComparer.OrdinalIgnoreCase);
        }

        static Dictionary<string, string> Failed<T>(IEnumerable<T> items, Func<T, string> status, Func<T, string> key, Func<T, string> text)
        {
            Dictionary<string, string> failed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (T item in items.Where(x => status(x) == "Failed")) failed[key(item)] = text(item);
            return failed;
        }

        // 검사 결과를 한 줄로 요약한 것. 지난번과 같으면 화면을 바꿀 필요가 없음 (제거한 뒤에는 null).
        string loaded;

        static string Signature(ScanResult result)
        {
            List<string> parts = new List<string>();
            foreach (GhostDevice g in result.Ghosts)
                parts.Add(string.Join("|", "D", g.InstanceId, g.Name, g.ClassName, g.InfName, g.LastSeen));
            foreach (OemPackage p in result.Candidates)
                parts.Add(string.Join("|", "P", p.InfName, p.Version, p.IsOldVersion, p.App == null ? "" : p.App.Id, p.AppShared,
                                      string.Join(",", p.GhostUsers)));
            foreach (NumberedDevice n in result.Numbered)
                parts.Add(string.Join("|", "N", n.InstanceId, n.Name, n.NewNumber, n.ConnectionName, string.Join(",", n.GhostIds)));
            foreach (NetworkName n in result.Networks)
                parts.Add(string.Join("|", "W", n.Id, n.Name, n.NewName, n.IsConnected, string.Join(",", n.Blockers)));
            parts.Add("C|" + string.Join(",", result.ComPorts));
            foreach (FilterEntry f in result.Filters)
                parts.Add("F|" + f.Key);
            parts.Sort(StringComparer.Ordinal);
            return string.Join("\n", parts);
        }

        void LoadNumbers(ScanResult result)
        {
            foreach (NetworkName network in result.Networks)
                Networks.Add(new NumberItem { Owner = this, Network = network });
            foreach (int port in result.ComPorts)
                ComPortItems.Add(new NumberItem { Owner = this, Port = port });
            foreach (FilterEntry filter in result.Filters)
                FilterItems.Add(new NumberItem { Owner = this, Filter = filter });
        }

        void LoadRenumbers(ScanResult result)
        {
            Dictionary<string, DeviceItem> devicesById =
                AllDevices.ToDictionary(d => d.InstanceId, StringComparer.OrdinalIgnoreCase);
            foreach (NumberedDevice numbered in result.Numbered)
            {
                RenumberItem item = new RenumberItem();
                item.Owner = this;
                item.Source = numbered;
                foreach (string id in numbered.GhostIds)
                {
                    DeviceItem ghost;
                    if (devicesById.TryGetValue(id, out ghost)) item.Ghosts.Add(ghost);
                }
                Renumbers.Add(item);
            }
        }

        // 장치 클래스별로 묶어 이름순으로
        void LoadDevices(ScanResult result, IList<string> excludeClass, IList<string> excludeName)
        {
            var byClass = result.Ghosts
                .GroupBy(x => x.ClassName ?? "")
                .OrderBy(x => ClassCatalog.DisplayName(x.Key));

            foreach (var classDevices in byClass)
            {
                GroupItem group = new GroupItem();
                group.Owner = this;
                group.ClassName = classDevices.Key;
                group.Glyph = ClassCatalog.Glyph(classDevices.Key);
                group.Devices = new ObservableCollection<DeviceItem>();

                foreach (GhostDevice ghost in classDevices.OrderBy(x => x.Name))
                {
                    DeviceItem device = new DeviceItem();
                    device.Source = ghost;
                    device.Group = group;
                    device.Owner = this;
                    device.IsExcluded = IsExcluded(ghost, excludeClass, excludeName);
                    group.Devices.Add(device);
                    AllDevices.Add(device);
                }
                Groups.Add(group);
            }
        }

        // 드라이버 후보: 연결된 장치가 쓰지 않는 별도 설치 드라이버(oem*.inf)
        //  1) 유령 장치만 쓰는 것  2) 아무 장치도 안 쓰는 것
        //  (확장 드라이버·프린터 드라이버 사용 여부까지 DeviceScanner 에서 걸러짐)
        void LoadDrivers(ScanResult result)
        {
            Dictionary<string, DeviceItem> devicesById =
                AllDevices.ToDictionary(d => d.InstanceId, StringComparer.OrdinalIgnoreCase);

            List<DriverItem> list = new List<DriverItem>();
            foreach (OemPackage package in result.Candidates)
            {
                DriverItem driver = new DriverItem();
                driver.Owner = this;
                driver.InfName = package.InfName;
                driver.OriginalInf = package.OriginalInf;
                driver.Provider = package.Provider;
                driver.Version = package.Version;
                driver.ClassName = package.ClassName;
                foreach (string id in package.GhostUsers)
                {
                    DeviceItem user;
                    if (devicesById.TryGetValue(id, out user)) driver.Users.Add(user);
                }
                driver.IsOldVersion = package.IsOldVersion;
                driver.Size = package.Size;
                driver.App = package.App;
                driver.AppShared = package.AppShared;
                list.Add(driver);
            }

            foreach (DriverItem driver in list.OrderBy(x => x.InfName, new NaturalInfComparer()))
                Drivers.Add(driver);
        }

        // 앱: 지울 수 있는 드라이버를 설치한 앱 (연결된 장치가 쓰는 드라이버도 설치한 앱은 제외)
        void LoadApps()
        {
            var byApp = Drivers
                .Where(d => d.App != null && !d.AppShared)
                .GroupBy(d => d.App.Id)
                .OrderBy(g => g.First().App.Name);

            foreach (var appDrivers in byApp)
            {
                AppItem app = new AppItem();
                app.Owner = this;
                app.App = appDrivers.First().App;
                app.Drivers.AddRange(appDrivers);
                Apps.Add(app);
            }
        }

        // 설정에서 제외 목록을 바꿨을 때
        public void ApplyExcludes(IList<string> excludeClass, IList<string> excludeName)
        {
            foreach (DeviceItem device in AllDevices)
                device.IsExcluded = IsExcluded(device.Source, excludeClass, excludeName);
        }

        static bool IsExcluded(GhostDevice ghost, IList<string> excludeClass, IList<string> excludeName)
        {
            if (excludeClass.Any(c => c.Equals(ghost.ClassName, StringComparison.OrdinalIgnoreCase))) return true;
            return excludeName.Any(n => ContainsText(ghost.Name, n) || ContainsText(ghost.InstanceId, n));
        }

        // ── 검색 필터 ────────────────────────────────────

        public void ApplyFilter(string text)
        {
            text = (text ?? "").Trim();

            foreach (DeviceItem device in AllDevices)
                device.Matches = DeviceMatches(device, text);
            foreach (GroupItem group in Groups)
                group.Refresh();
            foreach (DriverItem driver in Drivers)
                driver.Matches = DriverMatches(driver, text);
            foreach (AppItem app in Apps)
                app.Matches = AppMatches(app, text);
            foreach (RenumberItem item in Renumbers)
                item.Matches = text.Length == 0 || ContainsText(item.OldName, text) || ContainsText(item.OldConnectionName ?? "", text);
            foreach (NumberItem item in NumberItems)
                item.Matches = text.Length == 0 || ContainsText(item.OldName, text) || ContainsText(item.Detail ?? "", text);
            Raise("DeviceNamesVisibility", "NetworksVisibility", "FiltersVisibility", "ComPortsVisibility");
        }

        static bool DeviceMatches(DeviceItem device, string text)
        {
            return text.Length == 0
                || ContainsText(device.Name, text)
                || ContainsText(device.InstanceId, text)
                || ContainsText(device.Group.DisplayName, text)
                || ContainsText(device.Source.ClassName ?? "", text)
                || ContainsText(device.DriverLabel ?? "", text);
        }

        static bool DriverMatches(DriverItem driver, string text)
        {
            return text.Length == 0
                || ContainsText(driver.InfName, text)
                || ContainsText(driver.OriginalInf ?? "", text)
                || ContainsText(driver.Detail, text)
                || ContainsText(driver.UsersText, text)
                || ContainsText(driver.AppText ?? "", text);
        }

        static bool AppMatches(AppItem app, string text)
        {
            return text.Length == 0
                || ContainsText(app.Name, text)
                || ContainsText(app.Detail, text)
                || ContainsText(app.DriversText, text);
        }

        // ── 도우미 ───────────────────────────────────────

        static string SelectionText(int total, int selected)
        {
            return total == 0 ? "" : Loc.T("Selection", total, selected);
        }

        static bool ContainsText(string source, string text)
        {
            return source.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    // ── 드라이버 정렬 ────────────────────────────────────
    // oem2.inf < oem10.inf 순으로 (숫자를 글자가 아니라 수로 비교)
    class NaturalInfComparer : IComparer<string>
    {
        public int Compare(string a, string b)
        {
            int numberA, numberB;
            bool hasA = TryParseDigits(a, out numberA);
            bool hasB = TryParseDigits(b, out numberB);
            if (hasA && hasB && numberA != numberB) return numberA.CompareTo(numberB);
            return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        }

        static bool TryParseDigits(string text, out int number)
        {
            return int.TryParse(new string(text.Where(char.IsDigit).ToArray()), out number);
        }
    }
}
