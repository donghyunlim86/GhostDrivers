// 장치를 검사해 '유령 장치'(지금은 연결되지 않은 장치)와 지워도 되는 드라이버 패키지를 찾고,
// 실제로 제거하는 일을 맡습니다. 화면과는 무관한, 프로그램의 실제 동작이 모두 여기 있습니다.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace GhostDrivers
{
    // ── 검사 결과 데이터 ─────────────────────────────────

    class GhostDevice
    {
        public string InstanceId;
        public string Name;
        public string ClassName;
        public string InfName;        // 예: oem42.inf (없으면 null)
        public string OriginalInf;    // 드라이버 저장소의 원래 파일명, 예: iigd_dch.inf
        public string Provider;
        public string DriverVersion;
        public string DriverDate;
        public DateTime? LastSeen;    // 마지막으로 연결돼 있던 때 (모르면 null)
    }

    class ScanResult
    {
        public int Total;
        public List<GhostDevice> Ghosts = new List<GhostDevice>();

        // 현재 연결된 장치가 쓰고 있는 INF
        public HashSet<string> InfsUsedByPresent = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 모든 장치(연결 + 유령)가 쓰고 있는 INF
        public HashSet<string> InfsUsedByAny = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 지울 수 있는 별도 설치 드라이버(oem*.inf) = 연결된 장치·프린터가 쓰지 않는 것
        public List<OemPackage> Candidates = new List<OemPackage>();

        // 이름 뒤에 Windows 가 번호(#2 …)를 붙인, 연결된 장치
        public List<NumberedDevice> Numbered = new List<NumberedDevice>();

        // 번호가 붙은 네트워크 이름과 그 예전 기록
        public List<NetworkName> Networks = new List<NetworkName>();

        // 장치 없이 예약만 남은 COM 포트 번호
        public List<int> ComPorts = new List<int>();

        // 지운 프로그램이 남긴, 파일 없는 필터
        public List<FilterEntry> Filters = new List<FilterEntry>();
    }

    class OemPackage
    {
        public string InfName;
        public string OriginalInf;
        public string Provider;
        public string ClassName;
        public string Version;
        public string Date;
        public string StorePath;      // 드라이버 저장소 안의 INF 전체 경로
        public long Size;             // 저장소에서 차지하는 용량 (바이트)
        public bool InUse;            // 연결된 장치·프린터가 사용 중
        public bool IsOldVersion;     // 같은 드라이버의 더 새 버전(또는 같은 버전이 사용 중)이 있음
        public InstalledApp App;      // 이 드라이버를 설치한 앱 (없으면 null)
        public bool AppShared;        // 그 앱이 사용 중인 드라이버도 설치함 → 앱은 제거하지 않음
        public List<string> GhostUsers = new List<string>();   // 이 드라이버를 쓰는 유령 장치 InstanceId
    }

    // 검사 진행 상황: 몇 번째 단계(0 장치, 1 앱, 2 드라이버 패키지, 3 장치 번호, 4 흔적)의 어디쯤인지
    class ScanProgress
    {
        public const int Devices = 0;
        public const int Apps = 1;
        public const int Drivers = 2;
        public const int Renumber = 3;
        public const int Traces = 4;
        public const int StepCount = 5;

        public int Step;
        public int Done;
        public int Total;
        public int Found;
        public string Current;     // 지금 확인 중인 것의 이름
        public double? Percent;    // 막대 위치 (없으면 Done / Total)

        public double Fraction { get { return Total == 0 ? 0 : (double)Done / Total; } }
        public ScanProgress Copy() { return (ScanProgress)MemberwiseClone(); }
    }

    // 검사하면서 있었던 일을 적어 둠. 화면은 이 기록을 단계마다 같은 시간에 걸쳐 보여 줌 (App.ShowScan).
    // 단계별 실제 시간은 크게 다르지만, 앞 단계를 보여 주는 동안 뒤 단계가 이미 진행되므로 검사가 느려지지 않음.
    class ScanReporter
    {
        const int IntervalMs = 5;   // 너무 촘촘한 기록은 건너뜀
        readonly bool recording;
        readonly List<ScanProgress>[] steps = new List<ScanProgress>[ScanProgress.StepCount];
        readonly bool[] finished = new bool[ScanProgress.StepCount];
        readonly Stopwatch clock = Stopwatch.StartNew();
        long last = -IntervalMs;

        public ScanReporter(bool recording)
        {
            this.recording = recording;
            for (int i = 0; i < steps.Length; i++) steps[i] = new List<ScanProgress>();
        }

        // 이름은 실제로 적을 때만 구함 (장치 이름 읽기는 비용이 있음)
        public void Report(int step, int done, int total, int found, Func<string> current, bool force = false)
        {
            if (!recording) return;
            // 드라이버 패키지는 수가 적으니 모두 적음
            long now = clock.ElapsedMilliseconds;
            if (!force && step == ScanProgress.Apps && now - last < IntervalMs) return;
            last = now;

            ScanProgress progress = new ScanProgress();
            progress.Step = step;
            progress.Done = done;
            progress.Total = total;
            progress.Found = found;
            progress.Current = current == null ? null : current();
            lock (steps) steps[step].Add(progress);
        }

        public void Finish(int step, int total, int found)
        {
            if (!recording) return;
            Report(step, total, total, found, null, true);
            lock (steps) finished[step] = true;
        }

        public bool IsFinished(int step)
        {
            lock (steps) return finished[step];
        }

        // position(0~1)까지 온 기록 중 가장 나중 것. 아직 거기까지 검사하지 못했으면 지금 하고 있는 것. 없으면 null.
        public ScanProgress At(int step, double position)
        {
            lock (steps)
            {
                ScanProgress found = steps[step].LastOrDefault(p => p.Fraction <= position);
                if (found == null) return null;
                ScanProgress shown = found.Copy();
                // 막대는 부드럽게 움직이되 실제 진행보다 앞서지 않음
                shown.Percent = 100 * (finished[step] ? position : Math.Min(position, steps[step].Last().Fraction));
                return shown;
            }
        }
    }

    static class DeviceScanner
    {
        public const int ERROR_NOW_PRESENT = -1;   // 검사 이후 장치가 다시 연결됨
        public const int ERROR_NOT_FOUND = -2;
        const int ERROR_NO_SUCH_DEVINST = unchecked((int)0xE000020B);

        // ── 검사 ─────────────────────────────────────────

        // searchFolders: 앱 폴더까지 새로 뒤짐 (느림). false 면 지난번에 찾은 파일로 빠르게.
        public static ScanResult Scan(ScanReporter reporter = null, bool searchFolders = true)
        {
            ScanResult result = new ScanResult();
            if (reporter == null) reporter = new ScanReporter(false);

            IntPtr deviceSet = Native.SetupDiGetClassDevs(IntPtr.Zero, null, IntPtr.Zero, Native.DIGCF_ALLCLASSES);
            if (deviceSet == Native.INVALID_HANDLE_VALUE)
            {
                throw new InvalidOperationException(
                    Loc.T("ScanListFailed", Marshal.GetLastWin32Error()));
            }

            try
            {
                // 드라이버(INF) 이름 → 그 드라이버를 쓰는 유령 장치들의 InstanceId
                Dictionary<string, List<string>> ghostUsersByInf =
                    new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

                result.Total = CollectDevices(deviceSet, result, ghostUsersByInf, reporter);
                FindRemovablePackages(result, ghostUsersByInf, reporter, searchFolders);
                result.Numbered = Renumber.Find(result.Ghosts, reporter);
                result.Networks = GhostDrivers.Networks.Find();
                reporter.Finish(ScanProgress.Renumber, 1, result.Numbered.Count + result.Networks.Count);
                result.Filters = GhostDrivers.Filters.Find(reporter);
                result.ComPorts = GhostDrivers.ComPorts.FindUnused();
                reporter.Finish(ScanProgress.Traces, 1, result.Filters.Count + result.ComPorts.Count);
            }
            finally
            {
                Native.SetupDiDestroyDeviceInfoList(deviceSet);
            }
            return result;
        }

        // 1단계: 모든 장치를 훑으며 어떤 INF 가 쓰이는지 기록하고, 유령 장치를 모읍니다.
        // 훑은 장치 수를 돌려줍니다.
        static int CollectDevices(IntPtr deviceSet, ScanResult result,
                                  Dictionary<string, List<string>> ghostUsersByInf, ScanReporter reporter)
        {
            Native.SP_DEVINFO_DATA device = Native.NewData();
            Dictionary<string, string> originalInfCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            // 진행 막대용으로 전체 수를 먼저 셈 (목록만 훑어 빠름)
            int total = 0;
            while (Native.SetupDiEnumDeviceInfo(deviceSet, (uint)total, ref device)) total++;
            reporter.Report(ScanProgress.Devices, 0, total, 0, null, true);

            uint index = 0;
            for (; Native.SetupDiEnumDeviceInfo(deviceSet, index, ref device); index++)
            {
                Native.SP_DEVINFO_DATA current = device;
                reporter.Report(ScanProgress.Devices, (int)index, total, result.Ghosts.Count,
                                () => GetProperty(deviceSet, ref current, Native.SPDRP_FRIENDLYNAME)
                                   ?? GetProperty(deviceSet, ref current, Native.SPDRP_DEVICEDESC));

                bool isGhost = IsGhost(device.DevInst);
                Dictionary<string, string> driverInfo = ReadDriverKey(deviceSet, ref device);
                string mainInf = ValueOrNull(driverInfo, "InfPath");

                // 기본 드라이버 + 확장 드라이버 모두 '사용 중'으로 봄
                List<string> usedInfs = GetStringList(deviceSet, ref device, Native.DEVPKEY_Device_DriverExtensionInfs);
                if (mainInf != null)
                {
                    usedInfs.Insert(0, mainInf);
                }

                foreach (string inf in usedInfs)
                {
                    result.InfsUsedByAny.Add(inf);
                    if (!isGhost)
                    {
                        result.InfsUsedByPresent.Add(inf);
                    }
                }

                if (!isGhost)
                {
                    continue;
                }

                GhostDevice ghost = new GhostDevice();
                ghost.InstanceId = GetInstanceId(deviceSet, ref device);
                RecordGhostUser(ghostUsersByInf, usedInfs, ghost.InstanceId);

                ghost.ClassName = GetProperty(deviceSet, ref device, Native.SPDRP_CLASS) ?? "";
                ghost.Name = GetProperty(deviceSet, ref device, Native.SPDRP_FRIENDLYNAME)
                          ?? GetProperty(deviceSet, ref device, Native.SPDRP_DEVICEDESC)
                          ?? ghost.InstanceId;

                ghost.InfName = mainInf;
                if (IsOemInf(mainInf))
                {
                    // 같은 oem*.inf 를 여러 장치가 쓰는 일이 많아, 저장소 조회 결과를 재사용합니다.
                    string originalInf;
                    if (!originalInfCache.TryGetValue(mainInf, out originalInf))
                    {
                        originalInf = OriginalInfName(mainInf);
                        originalInfCache[mainInf] = originalInf;
                    }
                    ghost.OriginalInf = originalInf;
                }

                ghost.Provider = ValueOrNull(driverInfo, "ProviderName");
                ghost.DriverVersion = ValueOrNull(driverInfo, "DriverVersion");
                ghost.DriverDate = ValueOrNull(driverInfo, "DriverDate");
                ghost.LastSeen = Latest(GetDate(deviceSet, ref device, Native.DEVPKEY_Device_LastArrivalDate),
                                        GetDate(deviceSet, ref device, Native.DEVPKEY_Device_LastRemovalDate));
                result.Ghosts.Add(ghost);
            }
            reporter.Finish(ScanProgress.Devices, total, result.Ghosts.Count);
            return (int)index;
        }

        static void RecordGhostUser(Dictionary<string, List<string>> ghostUsersByInf,
                                    List<string> usedInfs, string instanceId)
        {
            foreach (string inf in usedInfs)
            {
                List<string> users;
                if (!ghostUsersByInf.TryGetValue(inf, out users))
                {
                    users = new List<string>();
                    ghostUsersByInf[inf] = users;
                }
                if (!users.Contains(instanceId))
                {
                    users.Add(instanceId);
                }
            }
        }

        // 2단계: 드라이버 저장소의 oem*.inf 중 연결된 장치·설치된 프린터가 쓰지 않는 것을 찾습니다.
        // (유령 장치만 쓰는 것 + 아무것도 안 쓰고 남은 것)
        static void FindRemovablePackages(ScanResult result, Dictionary<string, List<string>> ghostUsersByInf,
                                          ScanReporter reporter, bool searchFolders)
        {
            HashSet<string> printerInfs = PrinterDriverInfPaths();
            string infFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF");

            string[] infPaths = Directory.GetFiles(infFolder, "oem*.inf");
            int removable = 0;
            List<OemPackage> allPackages = new List<OemPackage>();
            for (int i = 0; i < infPaths.Length; i++)
            {
                string infPath = infPaths[i];
                string infName = Path.GetFileName(infPath);
                reporter.Report(ScanProgress.Drivers, i, infPaths.Length, removable, () => infName);
                if (!IsOemInf(infName))
                {
                    continue;
                }

                OemPackage package = ReadInfVersion(infPath);
                package.InfName = infName;
                package.StorePath = DriverStorePath(infName);
                package.OriginalInf = package.StorePath == null ? null : Path.GetFileName(package.StorePath);
                package.InUse = result.InfsUsedByPresent.Contains(infName)
                             || (package.StorePath != null && printerInfs.Contains(package.StorePath));

                List<string> ghostUsers;
                if (ghostUsersByInf.TryGetValue(infName, out ghostUsers))
                {
                    package.GhostUsers = ghostUsers;
                }
                allPackages.Add(package);
                if (!package.InUse) removable++;
            }
            reporter.Finish(ScanProgress.Drivers, infPaths.Length, removable);

            MarkOldVersions(allPackages);
            AppLinker.Link(allPackages, reporter, searchFolders);
            reporter.Finish(ScanProgress.Apps, 1, CountRemovableApps(allPackages));

            foreach (OemPackage package in allPackages)
            {
                if (!package.InUse)
                {
                    package.Size = FolderSize(package.StorePath);
                    result.Candidates.Add(package);
                }
            }
        }

        // 앱 탭에 나올 앱 수 (지울 수 있는 드라이버를 설치했고, 사용 중인 드라이버는 안 깐 앱)
        static int CountRemovableApps(List<OemPackage> allPackages)
        {
            return allPackages.Where(p => !p.InUse && p.App != null && !p.AppShared)
                              .Select(p => p.App.Id)
                              .Distinct()
                              .Count();
        }

        // 원래 파일명이 같은 드라이버끼리 비교해 '옛 버전' 표시
        //  - 더 새 버전이 있으면 옛 버전
        //  - 버전이 같으면 사용 중인 쪽을 남기고 나머지는 옛 버전(중복)
        static void MarkOldVersions(List<OemPackage> allPackages)
        {
            foreach (OemPackage package in allPackages)
            {
                if (package.OriginalInf == null || package.InUse)
                {
                    continue;
                }

                foreach (OemPackage other in allPackages)
                {
                    bool sameDriver = other != package
                        && string.Equals(other.OriginalInf, package.OriginalInf, StringComparison.OrdinalIgnoreCase);
                    if (!sameDriver)
                    {
                        continue;
                    }

                    int comparison = CompareVersion(other, package);
                    if (comparison > 0 || (comparison == 0 && other.InUse))
                    {
                        package.IsOldVersion = true;
                        break;
                    }
                }
            }
        }

        // 버전 번호로 먼저 비교하고, 같거나 읽을 수 없으면 날짜로 비교합니다.
        public static int CompareVersion(OemPackage a, OemPackage b)
        {
            Version versionA, versionB;
            if (a.Version != null && b.Version != null
                && Version.TryParse(a.Version, out versionA)
                && Version.TryParse(b.Version, out versionB))
            {
                int comparison = versionA.CompareTo(versionB);
                if (comparison != 0)
                {
                    return comparison;
                }
            }

            DateTime dateA, dateB;
            if (DateTime.TryParse(a.Date, CultureInfo.InvariantCulture, DateTimeStyles.None, out dateA)
             && DateTime.TryParse(b.Date, CultureInfo.InvariantCulture, DateTimeStyles.None, out dateB))
            {
                return dateA.CompareTo(dateB);
            }
            return 0;
        }

        // ── 제거 ─────────────────────────────────────────

        /// <summary>인스턴스 ID로 장치를 열어 제거합니다. 성공 시 0, 실패 시 오류 코드.</summary>
        public static int Remove(string instanceId)
        {
            IntPtr deviceSet = Native.SetupDiCreateDeviceInfoList(IntPtr.Zero, IntPtr.Zero);
            if (deviceSet == Native.INVALID_HANDLE_VALUE)
            {
                return Marshal.GetLastWin32Error();
            }

            try
            {
                Native.SP_DEVINFO_DATA device = Native.NewData();
                if (!Native.SetupDiOpenDeviceInfo(deviceSet, instanceId, IntPtr.Zero, 0, ref device))
                {
                    int openError = Marshal.GetLastWin32Error();
                    return openError == ERROR_NO_SUCH_DEVINST ? ERROR_NOT_FOUND : openError;
                }
                // 검사 후 다시 꽂힌 장치는 건드리지 않습니다.
                if (!IsGhost(device.DevInst))
                {
                    return ERROR_NOW_PRESENT;
                }

                // 장치 관리자의 '디바이스 제거'와 같은 경로. 실패하면 기본 제거로 재시도.
                if (Native.SetupDiCallClassInstaller(Native.DIF_REMOVE, deviceSet, ref device))
                {
                    return 0;
                }
                int firstError = Marshal.GetLastWin32Error();
                if (Native.SetupDiRemoveDevice(deviceSet, ref device))
                {
                    return 0;
                }
                return firstError == 0 ? Marshal.GetLastWin32Error() : firstError;
            }
            finally
            {
                Native.SetupDiDestroyDeviceInfoList(deviceSet);
            }
        }

        /// <summary>
        /// 드라이버 저장소에서 oemNN.inf 패키지를 삭제합니다. (pnputil /delete-driver 와 동일, 강제 삭제 아님)
        /// 어떤 장치든 아직 쓰고 있으면 Windows가 거부합니다.
        /// </summary>
        public static int DeleteDriverPackage(string infName)
        {
            if (!IsOemInf(infName))
            {
                return ERROR_NOT_FOUND;
            }
            if (Native.SetupUninstallOEMInf(infName, 0, IntPtr.Zero))
            {
                return 0;
            }
            return Marshal.GetLastWin32Error();
        }

        // 성공하면 null, 실패하면 사용자에게 보여줄 메시지를 돌려줍니다.
        public static string CreateRestorePoint()
        {
            try
            {
                using (ManagementClass systemRestore = new ManagementClass(@"\\.\root\default", "SystemRestore", null))
                {
                    // 12 = MODIFY_SETTINGS, 100 = BEGIN_SYSTEM_CHANGE
                    object[] arguments = new object[] { "Ghost Drivers", 12u, 100u };
                    object returned = systemRestore.InvokeMethod("CreateRestorePoint", arguments);
                    uint returnCode = Convert.ToUInt32(returned);
                    return returnCode == 0
                        ? null
                        : Loc.T("RestorePointFailedCode", returnCode);
                }
            }
            catch (Exception ex)
            {
                return Loc.T("RestorePointFailed", ex.Message);
            }
        }

        public static string DescribeError(int code)
        {
            if (code == ERROR_NOW_PRESENT) return Loc.T("ErrNowPresent");
            if (code == ERROR_NOT_FOUND) return Loc.T("ErrNotFound");
            if (code == 5) return Loc.T("ErrAccessDenied");
            if (code == unchecked((int)0xE000023D)) return Loc.T("ErrInUse");   // ERROR_INF_IN_USE_BY_DEVICES
            return Loc.T("ErrCode", code.ToString("X"));
        }

        // ── INF 파일과 드라이버 저장소 ───────────────────

        public static bool IsOemInf(string inf)
        {
            return inf != null
                && inf.StartsWith("oem", StringComparison.OrdinalIgnoreCase)
                && inf.EndsWith(".inf", StringComparison.OrdinalIgnoreCase)
                && inf.IndexOf('\\') < 0;
        }

        // INF 의 [Version] 에서 제공자·클래스·버전을 읽음. %문자열% 은 [Strings] 로 치환.
        static OemPackage ReadInfVersion(string path)
        {
            OemPackage package = new OemPackage();
            Dictionary<string, string> versionSection = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> stringsSection = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                Dictionary<string, string> currentSection = null;
                foreach (string rawLine in File.ReadAllLines(path, Encoding.Default))
                {
                    // 따옴표 안의 ';' 는 주석이 아니므로, 따옴표가 없는 줄만 주석을 잘라냅니다.
                    string line = rawLine;
                    int commentStart = line.IndexOf(';');
                    if (commentStart >= 0 && line.IndexOf('"') < 0)
                    {
                        line = line.Substring(0, commentStart);
                    }
                    line = line.Trim();
                    if (line.Length == 0)
                    {
                        continue;
                    }

                    if (line[0] == '[')
                    {
                        string sectionName = line.Trim('[', ']').Trim();
                        if (sectionName.Equals("Version", StringComparison.OrdinalIgnoreCase))
                            currentSection = versionSection;
                        else if (sectionName.Equals("Strings", StringComparison.OrdinalIgnoreCase))
                            currentSection = stringsSection;
                        else
                            currentSection = null;
                        continue;
                    }
                    if (currentSection == null)
                    {
                        continue;
                    }

                    int equalsAt = line.IndexOf('=');
                    if (equalsAt <= 0)
                    {
                        continue;
                    }
                    string key = line.Substring(0, equalsAt).Trim();
                    string value = line.Substring(equalsAt + 1).Trim().Trim('"');
                    if (!currentSection.ContainsKey(key))
                    {
                        currentSection[key] = value;
                    }
                }
            }
            catch
            {
                return package;
            }

            package.Provider = ResolveInfString(ValueOrNull(versionSection, "Provider"), stringsSection);
            package.ClassName = ResolveInfString(ValueOrNull(versionSection, "Class"), stringsSection);
            ParseDriverVer(ValueOrNull(versionSection, "DriverVer"), out package.Date, out package.Version);
            return package;
        }

        // "%ProviderName%" 처럼 [Strings] 를 가리키는 값이면 실제 문자열로 바꿉니다.
        static string ResolveInfString(string value, Dictionary<string, string> stringsSection)
        {
            if (value == null)
            {
                return null;
            }
            string resolved;
            bool isReference = value.Length > 2 && value[0] == '%' && value[value.Length - 1] == '%';
            if (isReference && stringsSection.TryGetValue(value.Trim('%'), out resolved))
            {
                return resolved;
            }
            return value;
        }

        // "MM/dd/yyyy,1.2.3.4" → 날짜, 버전
        public static void ParseDriverVer(string dv, out string date, out string version)
        {
            date = null;
            version = null;
            if (dv == null)
            {
                return;
            }

            int comma = dv.IndexOf(',');
            date = (comma >= 0 ? dv.Substring(0, comma) : dv).Trim();
            if (comma >= 0)
            {
                version = dv.Substring(comma + 1).Trim().Trim('"');
            }
        }

        // INF 파일에서 DriverVer 한 줄만 빠르게 읽음
        public static string ReadDriverVerLine(string path)
        {
            try
            {
                foreach (string rawLine in File.ReadLines(path, Encoding.Default))
                {
                    // UTF-16 INF 를 ANSI 로 읽으면 글자 사이에 \0 이 끼므로 걷어냅니다.
                    string line = rawLine.Replace("\0", "").Trim();
                    if (!line.StartsWith("DriverVer", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    int equalsAt = line.IndexOf('=');
                    if (equalsAt > 0)
                    {
                        string value = line.Substring(equalsAt + 1);
                        int commentStart = value.IndexOf(';');
                        return (commentStart >= 0 ? value.Substring(0, commentStart) : value).Trim();
                    }
                }
            }
            catch { }
            return null;
        }

        // oem35.inf → 드라이버 저장소 경로(...\FileRepository\iigd_dch.inf_amd64_xxx\iigd_dch.inf) → iigd_dch.inf
        static string OriginalInfName(string oemInf)
        {
            string storePath = DriverStorePath(oemInf);
            return storePath == null ? null : Path.GetFileName(storePath);
        }

        static string DriverStorePath(string oemInf)
        {
            string infPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF", oemInf);
            StringBuilder buffer = new StringBuilder(520);
            int requiredSize;
            if (!Native.SetupGetInfDriverStoreLocation(infPath, IntPtr.Zero, null, buffer, buffer.Capacity, out requiredSize))
            {
                // 버퍼가 작았던 경우에만 한 번 더 시도합니다.
                if (requiredSize <= buffer.Capacity)
                {
                    return null;
                }
                buffer = new StringBuilder(requiredSize);
                if (!Native.SetupGetInfDriverStoreLocation(infPath, IntPtr.Zero, null, buffer, buffer.Capacity, out requiredSize))
                {
                    return null;
                }
            }
            return buffer.Length == 0 ? null : buffer.ToString();
        }

        // 프린터 스풀러에 설치된 드라이버의 INF 경로 (드라이버 저장소 전체 경로)
        // 레지스트리 구조: Environments\<환경>\Drivers\<버전>\<드라이버 이름>\InfPath
        static HashSet<string> PrinterDriverInfPaths()
        {
            const string environmentsPath = @"SYSTEM\CurrentControlSet\Control\Print\Environments";
            HashSet<string> infPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (RegistryKey environments = Registry.LocalMachine.OpenSubKey(environmentsPath))
                {
                    if (environments == null)
                    {
                        return infPaths;
                    }

                    foreach (string environment in environments.GetSubKeyNames())
                    {
                        using (RegistryKey drivers = environments.OpenSubKey(environment + @"\Drivers"))
                        {
                            if (drivers == null)
                            {
                                continue;
                            }

                            foreach (string versionName in drivers.GetSubKeyNames())
                            {
                                using (RegistryKey versionKey = drivers.OpenSubKey(versionName))
                                {
                                    if (versionKey == null)
                                    {
                                        continue;
                                    }

                                    foreach (string driverName in versionKey.GetSubKeyNames())
                                    {
                                        using (RegistryKey driverKey = versionKey.OpenSubKey(driverName))
                                        {
                                            object infPath = driverKey == null ? null : driverKey.GetValue("InfPath");
                                            if (infPath != null && infPath.ToString().Length > 0)
                                            {
                                                infPaths.Add(infPath.ToString());
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            return infPaths;
        }

        // ── SetupAPI 도우미 ──────────────────────────────

        internal static bool IsGhost(uint devInst)
        {
            uint status, problem;
            // 연결되지 않은 장치는 devnode가 없어서 CR_NO_SUCH_DEVINST 를 돌려줍니다.
            return Native.CM_Get_DevNode_Status(out status, out problem, devInst, 0) == Native.CR_NO_SUCH_DEVINST;
        }

        // 장치의 드라이버 레지스트리 키에서 필요한 값만 읽습니다. 키가 없으면 null.
        static Dictionary<string, string> ReadDriverKey(IntPtr deviceSet, ref Native.SP_DEVINFO_DATA device)
        {
            IntPtr keyHandle = Native.SetupDiOpenDevRegKey(deviceSet, ref device,
                Native.DICS_FLAG_GLOBAL, 0, Native.DIREG_DRV, Native.KEY_READ);
            if (keyHandle == Native.INVALID_HANDLE_VALUE || keyHandle == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                using (RegistryKey key = RegistryKey.FromHandle(new SafeRegistryHandle(keyHandle, true)))
                {
                    Dictionary<string, string> values = new Dictionary<string, string>();
                    foreach (string name in new[] { "InfPath", "ProviderName", "DriverVersion", "DriverDate" })
                    {
                        object value = key.GetValue(name);
                        if (value != null && value.ToString().Trim().Length > 0)
                        {
                            values[name] = value.ToString().Trim();
                        }
                    }
                    return values;
                }
            }
            catch
            {
                return null;
            }
        }

        internal static string GetInstanceId(IntPtr deviceSet, ref Native.SP_DEVINFO_DATA device)
        {
            StringBuilder buffer = new StringBuilder(512);
            int requiredSize;
            if (!Native.SetupDiGetDeviceInstanceId(deviceSet, ref device, buffer, buffer.Capacity, out requiredSize))
            {
                buffer = new StringBuilder(requiredSize + 1);
                if (!Native.SetupDiGetDeviceInstanceId(deviceSet, ref device, buffer, buffer.Capacity, out requiredSize))
                {
                    return "";
                }
            }
            return buffer.ToString();
        }

        // SPDRP_* 문자열 속성 하나를 읽습니다. 비어 있으면 null.
        internal static string GetProperty(IntPtr deviceSet, ref Native.SP_DEVINFO_DATA device, uint property)
        {
            uint type, size;
            // 첫 호출은 필요한 버퍼 크기만 알아냅니다.
            Native.SetupDiGetDeviceRegistryProperty(deviceSet, ref device, property, out type, null, 0, out size);
            if (size == 0)
            {
                return null;
            }

            byte[] buffer = new byte[size];
            if (!Native.SetupDiGetDeviceRegistryProperty(deviceSet, ref device, property, out type, buffer, size, out size))
            {
                return null;
            }

            string text = Encoding.Unicode.GetString(buffer);
            int terminator = text.IndexOf('\0');
            if (terminator >= 0)
            {
                text = text.Substring(0, terminator);
            }
            text = text.Trim();
            return text.Length == 0 ? null : text;
        }

        // DEVPROPKEY 로 된 문자열 목록 속성(\0 으로 구분)을 읽습니다.
        static List<string> GetStringList(IntPtr deviceSet, ref Native.SP_DEVINFO_DATA device, Native.DEVPROPKEY key)
        {
            List<string> list = new List<string>();
            uint type, size;
            // 첫 호출은 필요한 버퍼 크기만 알아냅니다.
            Native.SetupDiGetDeviceProperty(deviceSet, ref device, ref key, out type, null, 0, out size, 0);
            if (size == 0)
            {
                return list;
            }

            byte[] buffer = new byte[size];
            if (!Native.SetupDiGetDeviceProperty(deviceSet, ref device, ref key, out type, buffer, size, out size, 0))
            {
                return list;
            }

            foreach (string item in Encoding.Unicode.GetString(buffer, 0, (int)size).Split('\0'))
            {
                if (item.Trim().Length > 0)
                {
                    list.Add(item.Trim());
                }
            }
            return list;
        }

        // 드라이버 패키지 폴더의 용량. 패키지 내용은 바뀌지 않으므로 한 번만 셈.
        static readonly Dictionary<string, long> folderSizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        static long FolderSize(string infPath)
        {
            if (infPath == null) return 0;
            string folder = Path.GetDirectoryName(infPath);
            lock (folderSizes)
            {
                long size;
                if (folderSizes.TryGetValue(folder, out size)) return size;
                try
                {
                    size = new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).Sum(x => x.Length);
                }
                catch
                {
                    return 0;
                }
                folderSizes[folder] = size;
                return size;
            }
        }

        // 날짜 속성(FILETIME)을 읽습니다. 없으면 null.
        static DateTime? GetDate(IntPtr deviceSet, ref Native.SP_DEVINFO_DATA device, Native.DEVPROPKEY key)
        {
            uint type, size;
            byte[] buffer = new byte[8];
            if (!Native.SetupDiGetDeviceProperty(deviceSet, ref device, ref key, out type, buffer, 8, out size, 0) || size != 8) return null;
            long ticks = BitConverter.ToInt64(buffer, 0);
            if (ticks <= 0) return null;
            try
            {
                return DateTime.FromFileTime(ticks);
            }
            catch
            {
                return null;
            }
        }

        static DateTime? Latest(DateTime? a, DateTime? b)
        {
            if (a == null || b == null) return a ?? b;
            return a > b ? a : b;
        }

        static string ValueOrNull(Dictionary<string, string> values, string key)
        {
            string value;
            return values != null && values.TryGetValue(key, out value) ? value : null;
        }
    }
}
