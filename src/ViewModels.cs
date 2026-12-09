// 화면에 바인딩되는 상태 모델. XAML의 {Binding 이름} 은 여기의 속성 이름을 가리킵니다.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;

namespace GhostDrivers
{
    abstract class Observable : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        protected void Raise(params string[] names)
        {
            PropertyChangedEventHandler h = PropertyChanged;
            if (h == null) return;
            foreach (string n in names) h(this, new PropertyChangedEventArgs(n));
        }
    }

    // 결과 상태: "" (대기), "Removed", "Failed", "Skipped"
    class DeviceItem : Observable
    {
        public GroupItem Group;
        public MainModel Owner;
        public GhostDevice Source;

        public string Name { get { return Source.Name; } }
        public string InstanceId { get { return Source.InstanceId; } }
        public string DriverLabel
        {
            get
            {
                if (!DeviceScanner.IsOemInf(Source.InfName)) return null;
                return Source.Provider == null ? Source.InfName : Source.InfName + " · " + Source.Provider;
            }
        }
        public Visibility DriverVisibility { get { return DriverLabel == null ? Visibility.Collapsed : Visibility.Visible; } }

        bool isChecked = true;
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
        public void SetCheckedSilently(bool v) { if (CanEdit && isChecked != v) { isChecked = v; Raise("IsChecked"); } }
        public string Glyph { get { return Group == null ? "" : Group.Glyph; } }

        bool matches = true;
        public bool Matches { get { return matches; } set { matches = value; Raise("Visibility"); } }
        public Visibility Visibility { get { return matches ? Visibility.Visible : Visibility.Collapsed; } }

        string status = "";
        public string Status { get { return status; } }
        public string StatusText { get; private set; }
        public void SetStatus(string s, string text) { status = s; StatusText = text; Raise("Status", "StatusText", "CanEdit"); }
        public bool CanEdit { get { return status == ""; } }
        public bool IsPendingRemoval { get { return isChecked && CanEdit; } }
    }

    class GroupItem : Observable
    {
        public string ClassName { get; set; }
        public string DisplayName { get; set; }
        public string Glyph { get; set; }
        public List<DeviceItem> Devices { get; set; }
        public MainModel Owner;

        public string CountText
        {
            get
            {
                int sel = Devices.Count(d => d.IsChecked);
                return sel == Devices.Count ? Devices.Count + "개" : sel + " / " + Devices.Count + "개";
            }
        }
        public string Description { get { return string.IsNullOrEmpty(ClassName) ? "클래스 없음" : ClassName; } }

        public bool? IsChecked
        {
            get
            {
                int sel = Devices.Count(d => d.IsChecked);
                if (sel == 0) return false;
                return sel == Devices.Count ? (bool?)true : null;
            }
            set
            {
                bool v = value == true;
                foreach (DeviceItem d in Devices.Where(x => x.Matches)) d.SetCheckedSilently(v);
                Refresh();
                Owner.OnSelectionChanged();
            }
        }

        bool isExpanded = true;
        public bool IsExpanded { get { return isExpanded; } set { isExpanded = value; Raise("IsExpanded", "RowsVisibility"); } }

        public Visibility Visibility { get { return Devices.Any(d => d.Matches) ? Visibility.Visible : Visibility.Collapsed; } }
        public Visibility RowsVisibility { get { return isExpanded ? Visibility.Visible : Visibility.Collapsed; } }

        public void Refresh() { Raise("IsChecked", "CountText", "Visibility"); }
    }

    class DriverItem : Observable
    {
        public MainModel Owner;
        public string InfName { get; set; }
        public string OriginalInf { get; set; }
        public string OriginalLabel { get { return OriginalInf == null ? null : "(" + OriginalInf + ")"; } }
        public string Provider { get; set; }
        public string Version { get; set; }
        public string ClassDisplay { get; set; }
        public bool IsOldVersion { get; set; }
        public InstalledApp App { get; set; }
        public bool AppShared { get; set; }
        public List<DeviceItem> Users = new List<DeviceItem>();

        public Visibility OldVersionVisibility { get { return IsOldVersion ? Visibility.Visible : Visibility.Collapsed; } }
        public string AppText
        {
            get
            {
                if (App == null) return null;
                return "설치 앱: " + App.Name + (AppShared ? "  ·  연결된 장치가 쓰는 드라이버도 설치한 앱이라 앱 탭에 나오지 않음" : "  ·  앱 탭에서 함께 제거 가능");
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
                parts.Add(Users.Count == 0 ? "사용하는 장치 없음" : "유령 장치 " + Users.Count + "개가 사용");
                return string.Join("  ·  ", parts);
            }
        }
        public string UsersText { get { return string.Join(", ", Users.Select(u => u.Name).Distinct().Take(4)) + (Users.Select(u => u.Name).Distinct().Count() > 4 ? " 외" : ""); } }

        // 남겨두기로 한 유령 장치가 이 드라이버를 쓰면 삭제할 수 없음
        public bool IsBlocked { get { return Users.Any(u => !u.IsChecked && u.Status != "Removed"); } }
        public Visibility BlockedVisibility { get { return IsBlocked && CanEdit ? Visibility.Visible : Visibility.Collapsed; } }
        public bool CanToggle { get { return CanEdit && !IsBlocked; } }

        bool isChecked;
        public bool IsChecked
        {
            get { return isChecked && !IsBlocked; }
            set { if (!CanToggle) return; isChecked = value; Raise("IsChecked"); Owner.OnSelectionChanged(); }
        }
        public void SetCheckedSilently(bool v) { if (CanToggle) { isChecked = v; Raise("IsChecked"); } }

        bool matches = true;
        public bool Matches { get { return matches; } set { matches = value; Raise("Visibility"); } }
        public Visibility Visibility { get { return matches ? Visibility.Visible : Visibility.Collapsed; } }

        string status = "";
        public string Status { get { return status; } }
        public string StatusText { get; private set; }
        public void SetStatus(string s, string text) { status = s; StatusText = text; Raise("Status", "StatusText", "CanToggle", "BlockedVisibility"); }
        public bool CanEdit { get { return status == ""; } }

        public void Refresh() { Raise("IsChecked", "CanToggle", "BlockedVisibility"); }
    }

    // 드라이버를 설치한 앱 (앱 탭의 한 줄)
    class AppItem : Observable
    {
        public MainModel Owner;
        public InstalledApp App;
        public List<DriverItem> Drivers = new List<DriverItem>();
        public string Name { get { return App.Name; } }
        public string Detail
        {
            get
            {
                List<string> parts = new List<string>();
                if (App.Publisher != null) parts.Add(App.Publisher);
                if (App.Version != null) parts.Add("v" + App.Version);
                parts.Add(App.MsiProductCode != null ? "Windows Installer" : "제거 프로그램 실행");
                return string.Join("  ·  ", parts);
            }
        }
        public string DriversText
        {
            get { return "설치한 드라이버: " + string.Join(", ", Drivers.Select(d => d.InfName + (d.OriginalInf != null ? " (" + d.OriginalInf + ")" : ""))); }
        }

        bool isChecked;
        public bool IsChecked
        {
            get { return isChecked; }
            set { if (!CanEdit) return; isChecked = value; Raise("IsChecked"); Owner.OnSelectionChanged(); }
        }
        public void SetCheckedSilently(bool v) { if (CanEdit) { isChecked = v; Raise("IsChecked"); } }

        bool matches = true;
        public bool Matches { get { return matches; } set { matches = value; Raise("Visibility"); } }
        public Visibility Visibility { get { return matches ? Visibility.Visible : Visibility.Collapsed; } }

        string status = "";
        public string Status { get { return status; } }
        public string StatusText { get; private set; }
        public void SetStatus(string s, string text) { status = s; StatusText = text; Raise("Status", "StatusText", "CanEdit"); }
        public bool CanEdit { get { return status == ""; } }
    }

    class MainModel : Observable
    {
        public ObservableCollection<GroupItem> Groups { get; private set; }
        public ObservableCollection<DriverItem> Drivers { get; private set; }
        public ObservableCollection<AppItem> Apps { get; private set; }
        public List<DeviceItem> AllDevices = new List<DeviceItem>();

        public MainModel()
        {
            Groups = new ObservableCollection<GroupItem>();
            Drivers = new ObservableCollection<DriverItem>();
            Apps = new ObservableCollection<AppItem>();
            summary = "장치를 검사하는 중…";
        }

        // ── 화면 상태 ──
        string summary;
        public string Summary { get { return summary; } set { summary = value; Raise("Summary"); } }

        string statusText = "";
        public string StatusText { get { return statusText; } set { statusText = value; Raise("StatusText"); } }

        double progress;
        public double Progress { get { return progress; } set { progress = value; Raise("Progress", "ProgressVisibility"); } }

        bool isBusy = true;
        public bool IsBusy { get { return isBusy; } set { isBusy = value; Raise("IsBusy", "IsIdle", "ProgressVisibility", "CanRemove"); } }
        public bool IsIdle { get { return !isBusy; } }
        public Visibility ProgressVisibility { get { return isBusy && progress > 0 ? Visibility.Visible : Visibility.Collapsed; } }

        // "Loading" | "Empty" | "List"
        string contentState = "Loading";
        public string ContentState { get { return contentState; } set { contentState = value; Raise("ContentState", "DriverEmptyText", "AppEmptyText"); } }

        bool restorePoint;
        public bool RestorePoint { get { return restorePoint; } set { restorePoint = value; Raise("RestorePoint", "RestorePointText"); } }
        public string RestorePointText { get { return restorePoint ? "켬" : "끔"; } }
        bool writeLog = true;
        public bool WriteLog { get { return writeLog; } set { writeLog = value; Raise("WriteLog", "WriteLogText"); } }
        public string WriteLogText { get { return writeLog ? "켬" : "끔"; } }

        public int DeviceCount { get { return AllDevices.Count; } }
        public int DriverCount { get { return Drivers.Count; } }
        public int AppCount { get { return Apps.Count; } }
        public string AppSelectionText { get { return Apps.Count == 0 ? "" : Apps.Count + "개 중 " + SelectedAppCount + "개 선택됨"; } }
        public string AppSummary { get { return "지울 수 있는 드라이버를 설치한 앱 " + Apps.Count + "개"; } }
        public string AppEmptyText { get { return Apps.Count == 0 && contentState != "Loading" ? "드라이버를 설치한 앱을 찾지 못했습니다." : null; } }
        public int SelectedAppCount { get { return Apps.Count(a => a.IsChecked && a.CanEdit); } }
        public string DeviceSelectionText { get { return AllDevices.Count == 0 ? "" : AllDevices.Count + "개 중 " + SelectedDeviceCount + "개 선택됨"; } }
        public string DriverSelectionText { get { return Drivers.Count == 0 ? "" : Drivers.Count + "개 중 " + SelectedDriverCount + "개 선택됨"; } }
        public string DriverSummary { get { return "연결된 장치가 쓰지 않는 별도 설치 드라이버 " + Drivers.Count + "개"; } }
        public string AppVersion { get { return "버전 " + typeof(MainModel).Assembly.GetName().Version.ToString(3); } }
        public string DriverEmptyText { get { return Drivers.Count == 0 && contentState != "Loading" ? "지울 수 있는 별도 설치 드라이버(oem*.inf)가 없습니다." : null; } }

        public int SelectedDeviceCount { get { return AllDevices.Count(d => d.IsPendingRemoval); } }
        public int SelectedDriverCount { get { return Drivers.Count(d => d.IsChecked && d.CanEdit); } }

        public string ActionText
        {
            get
            {
                int dv = SelectedDeviceCount, ap = SelectedAppCount, dr = SelectedDriverCount;
                if (dv == 0 && ap == 0 && dr == 0) return "선택한 항목 없음";
                string s = dv > 0 ? "장치 " + dv + "개" : "";
                if (ap > 0) s += (s.Length > 0 ? " · " : "") + "앱 " + ap + "개";
                if (dr > 0) s += (s.Length > 0 ? " · " : "") + "드라이버 " + dr + "개";
                return s + " 제거";
            }
        }
        public bool CanRemove { get { return !isBusy && (SelectedDeviceCount > 0 || SelectedAppCount > 0 || SelectedDriverCount > 0); } }

        public void OnSelectionChanged()
        {
            foreach (DriverItem d in Drivers) d.Refresh();
            Raise("ActionText", "CanRemove", "DeviceSelectionText", "DriverSelectionText", "AppSelectionText");
        }

        // ── 데이터 채우기 ──
        public void Load(ScanResult r, IList<string> excludeClass, IList<string> excludeName)
        {
            Groups.Clear(); Drivers.Clear(); Apps.Clear(); AllDevices.Clear();

            foreach (var g in r.Ghosts.GroupBy(x => x.ClassName ?? "").OrderBy(x => ClassCatalog.DisplayName(x.Key)))
            {
                GroupItem gi = new GroupItem();
                gi.Owner = this;
                gi.ClassName = g.Key;
                gi.DisplayName = ClassCatalog.DisplayName(g.Key);
                gi.Glyph = ClassCatalog.Glyph(g.Key);
                gi.Devices = new List<DeviceItem>();
                foreach (GhostDevice d in g.OrderBy(x => x.Name))
                {
                    DeviceItem di = new DeviceItem();
                    di.Source = d; di.Group = gi; di.Owner = this;
                    // ini 의 제외 목록은 숨기지 않고 '선택 해제' 상태로 시작합니다.
                    bool excluded = excludeClass.Any(c => c.Equals(d.ClassName, StringComparison.OrdinalIgnoreCase))
                                 || excludeName.Any(n => d.Name.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0
                                                      || d.InstanceId.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (excluded) di.SetCheckedSilently(false);
                    gi.Devices.Add(di);
                    AllDevices.Add(di);
                }
                Groups.Add(gi);
            }

            // 드라이버 후보: 연결된 장치가 쓰지 않는 별도 설치 드라이버(oem*.inf)
            //  1) 유령 장치만 쓰는 것  2) 아무 장치도 안 쓰는 것
            //  (확장 드라이버·프린터 드라이버 사용 여부까지 DeviceScanner 에서 걸러짐)
            Dictionary<string, DeviceItem> byId = AllDevices.ToDictionary(d => d.InstanceId, StringComparer.OrdinalIgnoreCase);
            List<DriverItem> list = new List<DriverItem>();
            foreach (OemPackage p in r.Candidates)
            {
                DriverItem dr = new DriverItem();
                dr.Owner = this;
                dr.InfName = p.InfName;
                dr.OriginalInf = p.OriginalInf;
                dr.Provider = p.Provider;
                dr.Version = p.Version;
                dr.ClassDisplay = p.ClassName == null ? null : ClassCatalog.DisplayName(p.ClassName);
                foreach (string id in p.GhostUsers) { DeviceItem u; if (byId.TryGetValue(id, out u)) dr.Users.Add(u); }
                dr.IsOldVersion = p.IsOldVersion;
                dr.App = p.App;
                dr.AppShared = p.AppShared;
                if (p.IsOldVersion) dr.SetCheckedSilently(true);   // 옛 버전은 처음부터 선택
                list.Add(dr);
            }
            foreach (DriverItem dr in list.OrderBy(x => x.InfName, new NaturalInfComparer())) Drivers.Add(dr);

            // 앱: 지울 수 있는 드라이버를 설치한 앱 (연결된 장치가 쓰는 드라이버도 설치한 앱은 제외)
            //     그 앱의 드라이버가 모두 옛 버전이면 처음부터 선택
            foreach (var g in Drivers.Where(d => d.App != null && !d.AppShared).GroupBy(d => d.App.Id).OrderBy(g => g.First().App.Name))
            {
                AppItem ai = new AppItem();
                ai.Owner = this;
                ai.App = g.First().App;
                ai.Drivers.AddRange(g);
                if (g.All(d => d.IsOldVersion)) ai.SetCheckedSilently(true);
                Apps.Add(ai);
            }

            ContentState = AllDevices.Count == 0 ? "Empty" : "List";
            Summary = r.Total + "개 장치 중 연결되지 않은 유령 장치 " + AllDevices.Count + "개를 찾았습니다.";
            Raise("DeviceCount", "DriverCount", "DriverEmptyText", "DriverSummary", "AppCount", "AppEmptyText", "AppSummary");
            OnSelectionChanged();
        }

        public void ApplyFilter(string text)
        {
            text = (text ?? "").Trim();
            foreach (DeviceItem d in AllDevices)
                d.Matches = text.Length == 0
                    || d.Name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0
                    || d.InstanceId.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0
                    || d.Group.DisplayName.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0
                    || (d.Source.ClassName ?? "").IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0
                    || (d.DriverLabel ?? "").IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
            foreach (GroupItem g in Groups) g.Refresh();
            foreach (DriverItem dr in Drivers)
                dr.Matches = text.Length == 0
                    || dr.InfName.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0
                    || (dr.OriginalInf ?? "").IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0
                    || dr.Detail.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0
                    || dr.UsersText.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0
                    || (dr.AppText ?? "").IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
            foreach (AppItem a in Apps)
                a.Matches = text.Length == 0
                    || a.Name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0
                    || a.Detail.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0
                    || a.DriversText.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public void SetAllDevices(bool v)
        {
            foreach (DeviceItem d in AllDevices.Where(x => x.Matches)) d.SetCheckedSilently(v);
            foreach (GroupItem g in Groups) g.Refresh();
            OnSelectionChanged();
        }

        public void SetAllApps(bool v)
        {
            foreach (AppItem a in Apps.Where(x => x.Matches)) a.SetCheckedSilently(v);
            OnSelectionChanged();
        }

        public void SetAllDrivers(bool v)
        {
            foreach (DriverItem d in Drivers.Where(x => x.Matches)) d.SetCheckedSilently(v);
            OnSelectionChanged();
        }

        public void RaiseAll() { Raise("ActionText", "CanRemove", "Summary"); }
    }

    // oem2.inf < oem10.inf 순으로 정렬
    class NaturalInfComparer : IComparer<string>
    {
        public int Compare(string a, string b)
        {
            int na, nb;
            bool pa = int.TryParse(new string(a.Where(char.IsDigit).ToArray()), out na);
            bool pb = int.TryParse(new string(b.Where(char.IsDigit).ToArray()), out nb);
            if (pa && pb && na != nb) return na.CompareTo(nb);
            return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        }
    }
}
