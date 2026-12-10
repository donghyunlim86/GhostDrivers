// 목록 한 줄 한 줄의 상태: 장치, 장치 묶음, 드라이버, 앱, 번호 정리, 흔적, 검사 단계.
// XAML의 {Binding 이름} 은 여기의 속성 이름을 가리키므로 이름을 바꾸면 화면이 끊깁니다.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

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

    // ── 장치 목록에서 묶음 제목과 장치 줄을 다른 모양으로 ──
    class DeviceRowTemplate : DataTemplateSelector
    {
        public override DataTemplate SelectTemplate(object item, DependencyObject container)
        {
            return (DataTemplate)((FrameworkElement)container).FindResource(item is GroupItem ? "DeviceGroupRow" : "DeviceRow");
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

        public bool Matches = true;   // 검색에 걸림

        // 펼친 카드 안에서 맨 위·맨 아래 줄 (테두리와 둥근 모서리)
        public bool IsFirst { get; private set; }
        public bool IsLast { get; private set; }

        public void SetPlace(bool isFirst, bool isLast)
        {
            if (IsFirst == isFirst && IsLast == isLast) return;
            IsFirst = isFirst;
            IsLast = isLast;
            Raise("IsFirst", "IsLast");
        }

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
            set
            {
                Set(ref isExpanded, value, "IsExpanded");
                Owner.UpdateDeviceRows();
            }
        }

        public void Refresh()
        {
            Raise("IsChecked", "CountText");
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
}
