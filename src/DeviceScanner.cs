// 장치 검사, 유령 장치 제거, 드라이버 패키지 삭제를 담당합니다. (화면과 무관한 실제 동작)
using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace GhostDrivers
{
    class GhostDevice
    {
        public string InstanceId;
        public string Name;
        public string ClassName;
        public string InfName;       // 예: oem42.inf (없으면 null)
        public string OriginalInf;   // 드라이버 저장소의 원래 파일명, 예: iigd_dch.inf
        public string Provider;
        public string DriverVersion;
        public string DriverDate;
    }

    class ScanResult
    {
        public int Total;
        public List<GhostDevice> Ghosts = new List<GhostDevice>();
        // 현재 연결된 장치가 쓰고 있는 INF (소문자)
        public HashSet<string> InfsUsedByPresent = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // 모든 장치(연결 + 유령)가 쓰고 있는 INF
        public HashSet<string> InfsUsedByAny = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // 지울 수 있는 별도 설치 드라이버(oem*.inf) = 연결된 장치·프린터가 쓰지 않는 것
        public List<OemPackage> Candidates = new List<OemPackage>();
    }

    class OemPackage
    {
        public string InfName;
        public string OriginalInf;
        public string Provider;
        public string ClassName;
        public string Version;
        public string Date;
        public string StorePath;     // 드라이버 저장소 안의 INF 전체 경로
        public bool InUse;           // 연결된 장치·프린터가 사용 중
        public bool IsOldVersion;    // 같은 드라이버의 더 새 버전(또는 같은 버전이 사용 중)이 있음
        public InstalledApp App;     // 이 드라이버를 설치한 앱 (없으면 null)
        public bool AppShared;       // 그 앱이 사용 중인 드라이버도 설치함 → 앱은 제거하지 않음
        public List<string> GhostUsers = new List<string>();   // 이 드라이버를 쓰는 유령 장치 InstanceId
    }

    static class DeviceScanner
    {
        public const int ERROR_NOW_PRESENT = -1;   // 검사 이후 장치가 다시 연결됨
        public const int ERROR_NOT_FOUND = -2;

        public static ScanResult Scan()
        {
            ScanResult r = new ScanResult();
            IntPtr set = Native.SetupDiGetClassDevs(IntPtr.Zero, null, IntPtr.Zero, Native.DIGCF_ALLCLASSES);
            if (set == Native.INVALID_HANDLE_VALUE)
                throw new InvalidOperationException("장치 목록을 가져오지 못했습니다. (Win32 오류 " + Marshal.GetLastWin32Error() + ")");
            try
            {
                Native.SP_DEVINFO_DATA data = Native.NewData();
                Dictionary<string, string> originals = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, List<string>> ghostUsers = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                uint i = 0;
                for (; Native.SetupDiEnumDeviceInfo(set, i, ref data); i++)
                {
                    bool ghost = IsGhost(data.DevInst);
                    Dictionary<string, string> drv = ReadDriverKey(set, ref data);
                    string inf = Get(drv, "InfPath");
                    // 기본 드라이버 + 확장 드라이버 모두 '사용 중'으로 봄
                    List<string> infs = GetStringList(set, ref data, Native.DEVPKEY_Device_DriverExtensionInfs);
                    if (inf != null) infs.Insert(0, inf);
                    foreach (string x in infs)
                    {
                        r.InfsUsedByAny.Add(x);
                        if (!ghost) r.InfsUsedByPresent.Add(x);
                    }
                    if (!ghost) continue;

                    GhostDevice g = new GhostDevice();
                    g.InstanceId = GetInstanceId(set, ref data);
                    foreach (string x in infs)
                    {
                        List<string> l;
                        if (!ghostUsers.TryGetValue(x, out l)) ghostUsers[x] = l = new List<string>();
                        if (!l.Contains(g.InstanceId)) l.Add(g.InstanceId);
                    }
                    g.ClassName = GetProperty(set, ref data, Native.SPDRP_CLASS) ?? "";
                    g.Name = GetProperty(set, ref data, Native.SPDRP_FRIENDLYNAME)
                          ?? GetProperty(set, ref data, Native.SPDRP_DEVICEDESC)
                          ?? g.InstanceId;
                    g.InfName = inf;
                    if (IsOemInf(inf))
                    {
                        string orig;
                        if (!originals.TryGetValue(inf, out orig)) originals[inf] = orig = OriginalInfName(inf);
                        g.OriginalInf = orig;
                    }
                    g.Provider = Get(drv, "ProviderName");
                    g.DriverVersion = Get(drv, "DriverVersion");
                    g.DriverDate = Get(drv, "DriverDate");
                    r.Ghosts.Add(g);
                }
                r.Total = (int)i;

                // 드라이버 저장소의 oem*.inf 중 연결된 장치·설치된 프린터가 쓰지 않는 것
                // (유령 장치만 쓰는 것 + 아무것도 안 쓰고 남은 것)
                HashSet<string> printerInfs = PrinterDriverInfPaths();
                string infDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF");
                List<OemPackage> all = new List<OemPackage>();
                foreach (string path in System.IO.Directory.GetFiles(infDir, "oem*.inf"))
                {
                    string inf = System.IO.Path.GetFileName(path);
                    if (!IsOemInf(inf)) continue;
                    OemPackage p = ReadInfVersion(path);
                    p.InfName = inf;
                    p.StorePath = DriverStorePath(inf);
                    p.OriginalInf = p.StorePath == null ? null : System.IO.Path.GetFileName(p.StorePath);
                    p.InUse = r.InfsUsedByPresent.Contains(inf) || (p.StorePath != null && printerInfs.Contains(p.StorePath));
                    List<string> users;
                    if (ghostUsers.TryGetValue(inf, out users)) p.GhostUsers = users;
                    all.Add(p);
                }
                MarkOldVersions(all);
                AppLinker.Link(all);
                foreach (OemPackage p in all) if (!p.InUse) r.Candidates.Add(p);
            }
            finally { Native.SetupDiDestroyDeviceInfoList(set); }
            return r;
        }

        // 원래 파일명이 같은 드라이버끼리 비교해 '옛 버전' 표시
        //  - 더 새 버전이 있으면 옛 버전
        //  - 버전이 같으면 사용 중인 쪽을 남기고 나머지는 옛 버전(중복)
        static void MarkOldVersions(List<OemPackage> all)
        {
            foreach (OemPackage p in all)
            {
                if (p.OriginalInf == null || p.InUse) continue;
                foreach (OemPackage q in all)
                {
                    if (q == p || !string.Equals(q.OriginalInf, p.OriginalInf, StringComparison.OrdinalIgnoreCase)) continue;
                    int c = CompareVersion(q, p);
                    if (c > 0 || (c == 0 && q.InUse)) { p.IsOldVersion = true; break; }
                }
            }
        }

        public static int CompareVersion(OemPackage a, OemPackage b)
        {
            Version va, vb;
            if (a.Version != null && b.Version != null && Version.TryParse(a.Version, out va) && Version.TryParse(b.Version, out vb))
            {
                int c = va.CompareTo(vb);
                if (c != 0) return c;
            }
            DateTime da, db;
            if (DateTime.TryParse(a.Date, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out da)
             && DateTime.TryParse(b.Date, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out db))
                return da.CompareTo(db);
            return 0;
        }

        // 프린터 스풀러에 설치된 드라이버의 INF 경로 (드라이버 저장소 전체 경로)
        static HashSet<string> PrinterDriverInfPaths()
        {
            HashSet<string> s = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (RegistryKey envs = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Print\Environments"))
                {
                    if (envs == null) return s;
                    foreach (string env in envs.GetSubKeyNames())
                        using (RegistryKey drivers = envs.OpenSubKey(env + @"\Drivers"))
                        {
                            if (drivers == null) continue;
                            foreach (string ver in drivers.GetSubKeyNames())
                                using (RegistryKey vk = drivers.OpenSubKey(ver))
                                {
                                    if (vk == null) continue;
                                    foreach (string name in vk.GetSubKeyNames())
                                        using (RegistryKey dk = vk.OpenSubKey(name))
                                        {
                                            object v = dk == null ? null : dk.GetValue("InfPath");
                                            if (v != null && v.ToString().Length > 0) s.Add(v.ToString());
                                        }
                                }
                        }
                }
            }
            catch { }
            return s;
        }

        static List<string> GetStringList(IntPtr set, ref Native.SP_DEVINFO_DATA data, Native.DEVPROPKEY key)
        {
            List<string> list = new List<string>();
            uint type, size;
            Native.SetupDiGetDeviceProperty(set, ref data, ref key, out type, null, 0, out size, 0);
            if (size == 0) return list;
            byte[] buf = new byte[size];
            if (!Native.SetupDiGetDeviceProperty(set, ref data, ref key, out type, buf, size, out size, 0)) return list;
            foreach (string s in Encoding.Unicode.GetString(buf, 0, (int)size).Split('\0'))
                if (s.Trim().Length > 0) list.Add(s.Trim());
            return list;
        }

        // INF 의 [Version] 에서 제공자·클래스·버전을 읽음. %문자열% 은 [Strings] 로 치환.
        static OemPackage ReadInfVersion(string path)
        {
            OemPackage p = new OemPackage();
            Dictionary<string, string> ver = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> str = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                Dictionary<string, string> cur = null;
                foreach (string raw in System.IO.File.ReadAllLines(path, Encoding.Default))
                {
                    string line = raw;
                    int sc = line.IndexOf(';');
                    if (sc >= 0 && line.IndexOf('"') < 0) line = line.Substring(0, sc);
                    line = line.Trim();
                    if (line.Length == 0) continue;
                    if (line[0] == '[')
                    {
                        string sec = line.Trim('[', ']').Trim();
                        cur = sec.Equals("Version", StringComparison.OrdinalIgnoreCase) ? ver
                            : sec.Equals("Strings", StringComparison.OrdinalIgnoreCase) ? str : null;
                        continue;
                    }
                    if (cur == null) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim().Trim('"');
                    if (!cur.ContainsKey(k)) cur[k] = v;
                }
            }
            catch { return p; }
            Func<string, string> resolve = v =>
            {
                if (v == null) return null;
                string s;
                if (v.Length > 2 && v[0] == '%' && v[v.Length - 1] == '%' && str.TryGetValue(v.Trim('%'), out s)) return s;
                return v;
            };
            p.Provider = resolve(Get(ver, "Provider"));
            p.ClassName = resolve(Get(ver, "Class"));
            ParseDriverVer(Get(ver, "DriverVer"), out p.Date, out p.Version);
            return p;
        }

        // "MM/dd/yyyy,1.2.3.4" → 날짜, 버전
        public static void ParseDriverVer(string dv, out string date, out string version)
        {
            date = version = null;
            if (dv == null) return;
            int c = dv.IndexOf(',');
            date = (c >= 0 ? dv.Substring(0, c) : dv).Trim();
            if (c >= 0) version = dv.Substring(c + 1).Trim().Trim('"');
        }

        // INF 파일에서 DriverVer 한 줄만 빠르게 읽음
        public static string ReadDriverVerLine(string path)
        {
            try
            {
                foreach (string raw in System.IO.File.ReadLines(path, Encoding.Default))
                {
                    string line = raw.Replace("\0", "").Trim();
                    if (line.StartsWith("DriverVer", StringComparison.OrdinalIgnoreCase))
                    {
                        int eq = line.IndexOf('=');
                        if (eq > 0) { string v = line.Substring(eq + 1); int sc = v.IndexOf(';'); return (sc >= 0 ? v.Substring(0, sc) : v).Trim(); }
                    }
                }
            }
            catch { }
            return null;
        }

        /// <summary>인스턴스 ID로 장치를 열어 제거합니다. 성공 시 0, 실패 시 오류 코드.</summary>
        public static int Remove(string instanceId)
        {
            IntPtr set = Native.SetupDiCreateDeviceInfoList(IntPtr.Zero, IntPtr.Zero);
            if (set == Native.INVALID_HANDLE_VALUE) return Marshal.GetLastWin32Error();
            try
            {
                Native.SP_DEVINFO_DATA data = Native.NewData();
                if (!Native.SetupDiOpenDeviceInfo(set, instanceId, IntPtr.Zero, 0, ref data)) return ERROR_NOT_FOUND;
                if (!IsGhost(data.DevInst)) return ERROR_NOW_PRESENT;

                // 장치 관리자의 '디바이스 제거'와 같은 경로. 실패하면 기본 제거로 재시도.
                if (Native.SetupDiCallClassInstaller(Native.DIF_REMOVE, set, ref data)) return 0;
                int err = Marshal.GetLastWin32Error();
                if (Native.SetupDiRemoveDevice(set, ref data)) return 0;
                return err == 0 ? Marshal.GetLastWin32Error() : err;
            }
            finally { Native.SetupDiDestroyDeviceInfoList(set); }
        }

        /// <summary>
        /// 드라이버 저장소에서 oemNN.inf 패키지를 삭제합니다. (pnputil /delete-driver 와 동일, 강제 삭제 아님)
        /// 어떤 장치든 아직 쓰고 있으면 Windows가 거부합니다.
        /// </summary>
        public static int DeleteDriverPackage(string infName)
        {
            if (!IsOemInf(infName)) return ERROR_NOT_FOUND;
            if (Native.SetupUninstallOEMInf(infName, 0, IntPtr.Zero)) return 0;
            return Marshal.GetLastWin32Error();
        }

        public static bool IsOemInf(string inf)
        {
            return inf != null && inf.StartsWith("oem", StringComparison.OrdinalIgnoreCase)
                && inf.EndsWith(".inf", StringComparison.OrdinalIgnoreCase) && inf.IndexOf('\\') < 0;
        }

        public static string CreateRestorePoint()
        {
            try
            {
                using (ManagementClass mc = new ManagementClass(@"\\.\root\default", "SystemRestore", null))
                {
                    // 12 = MODIFY_SETTINGS, 100 = BEGIN_SYSTEM_CHANGE
                    object r = mc.InvokeMethod("CreateRestorePoint", new object[] { "Ghost Drivers", 12u, 100u });
                    uint rc = Convert.ToUInt32(r);
                    return rc == 0 ? null : "복원 지점 생성 실패 (코드 " + rc + "). 시스템 보호가 꺼져 있을 수 있습니다.";
                }
            }
            catch (Exception ex) { return "복원 지점 생성 실패: " + ex.Message; }
        }

        public static string DescribeError(int code)
        {
            if (code == ERROR_NOW_PRESENT) return "지금 연결되어 있음";
            if (code == ERROR_NOT_FOUND) return "찾을 수 없음";
            if (code == 5) return "권한 없음";
            if (code == unchecked((int)0xE000023D)) return "다른 장치가 사용 중";   // ERROR_INF_IN_USE_BY_DEVICES
            return "오류 0x" + code.ToString("X");
        }

        // ── 내부 도우미 ───────────────────────────────

        static bool IsGhost(uint devInst)
        {
            uint status, problem;
            // 연결되지 않은 장치는 devnode가 없어서 CR_NO_SUCH_DEVINST 를 돌려줍니다.
            return Native.CM_Get_DevNode_Status(out status, out problem, devInst, 0) == Native.CR_NO_SUCH_DEVINST;
        }

        // oem35.inf → 드라이버 저장소 경로(...\FileRepository\iigd_dch.inf_amd64_xxx\iigd_dch.inf) → iigd_dch.inf
        static string OriginalInfName(string oemInf)
        {
            string p = DriverStorePath(oemInf);
            return p == null ? null : System.IO.Path.GetFileName(p);
        }

        static string DriverStorePath(string oemInf)
        {
            string path = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF", oemInf);
            StringBuilder sb = new StringBuilder(520);
            int req;
            if (!Native.SetupGetInfDriverStoreLocation(path, IntPtr.Zero, null, sb, sb.Capacity, out req))
            {
                if (req <= sb.Capacity) return null;
                sb = new StringBuilder(req);
                if (!Native.SetupGetInfDriverStoreLocation(path, IntPtr.Zero, null, sb, sb.Capacity, out req)) return null;
            }
            return sb.Length == 0 ? null : sb.ToString();
        }

        static string Get(Dictionary<string, string> d, string key)
        {
            string v;
            return d != null && d.TryGetValue(key, out v) ? v : null;
        }

        static Dictionary<string, string> ReadDriverKey(IntPtr set, ref Native.SP_DEVINFO_DATA data)
        {
            IntPtr h = Native.SetupDiOpenDevRegKey(set, ref data, Native.DICS_FLAG_GLOBAL, 0, Native.DIREG_DRV, Native.KEY_READ);
            if (h == Native.INVALID_HANDLE_VALUE || h == IntPtr.Zero) return null;
            try
            {
                using (RegistryKey key = RegistryKey.FromHandle(new SafeRegistryHandle(h, true)))
                {
                    Dictionary<string, string> d = new Dictionary<string, string>();
                    foreach (string name in new[] { "InfPath", "ProviderName", "DriverVersion", "DriverDate" })
                    {
                        object v = key.GetValue(name);
                        if (v != null && v.ToString().Trim().Length > 0) d[name] = v.ToString().Trim();
                    }
                    return d;
                }
            }
            catch { return null; }
        }

        static string GetInstanceId(IntPtr set, ref Native.SP_DEVINFO_DATA data)
        {
            StringBuilder sb = new StringBuilder(512);
            int req;
            if (!Native.SetupDiGetDeviceInstanceId(set, ref data, sb, sb.Capacity, out req))
            {
                sb = new StringBuilder(req + 1);
                if (!Native.SetupDiGetDeviceInstanceId(set, ref data, sb, sb.Capacity, out req)) return "";
            }
            return sb.ToString();
        }

        static string GetProperty(IntPtr set, ref Native.SP_DEVINFO_DATA data, uint prop)
        {
            uint type, size;
            Native.SetupDiGetDeviceRegistryProperty(set, ref data, prop, out type, null, 0, out size);
            if (size == 0) return null;
            byte[] buf = new byte[size];
            if (!Native.SetupDiGetDeviceRegistryProperty(set, ref data, prop, out type, buf, size, out size)) return null;
            string s = Encoding.Unicode.GetString(buf);
            int nul = s.IndexOf('\0');
            if (nul >= 0) s = s.Substring(0, nul);
            s = s.Trim();
            return s.Length == 0 ? null : s;
        }
    }
}
