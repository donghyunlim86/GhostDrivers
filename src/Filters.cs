// 흔적 탭의 '장치를 막는 필터': 지운 프로그램이 장치 종류에 남긴 필터 드라이버(UpperFilters · LowerFilters) 이름을 찾아 뺍니다.
// 필터가 가리키는 프로그램 파일이 없으면 그 종류의 장치가 오류를 내며 멈출 수 있습니다 (예: CD/DVD 드라이브의 코드 39).
// 파일이 없는 것이 확실한 필터만 다루고, 빼기 전에 항상 백업합니다.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace GhostDrivers
{
    class FilterEntry
    {
        public string ClassKey;    // 장치 종류의 레지스트리 키 이름 {guid}
        public string ClassName;   // 예: CDROM
        public string ValueName;   // UpperFilters 또는 LowerFilters
        public string Service;     // 필터 이름, 예: GEARAspiWDM

        public string Key { get { return ClassKey + "|" + ValueName + "|" + Service; } }
    }

    static class Filters
    {
        const string ClassRoot = @"SYSTEM\CurrentControlSet\Control\Class";
        const string ServiceRoot = @"SYSTEM\CurrentControlSet\Services";
        static readonly string[] ValueNames = { "UpperFilters", "LowerFilters" };

        // Windows 자체 필터는 무슨 일이 있어도 건드리지 않음 (빼면 부팅이 안 될 수 있음)
        static readonly HashSet<string> WindowsFilters = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "partmgr", "volsnap", "fvevol", "iorate", "rdyboost", "volume", "EhStorClass", "storqosflt",
            "kbdclass", "mouclass", "ksthunk", "scfilter", "WpdUpFltr", "FsDepends",
        };

        // ── 찾기 ─────────────────────────────────────────

        public static List<FilterEntry> Find(ScanReporter reporter)
        {
            List<FilterEntry> found = new List<FilterEntry>();
            // 32비트로 돌면 System32 가 다른 폴더로 바뀌어 파일 확인을 믿을 수 없음
            if (Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess) return found;
            try
            {
                using (RegistryKey machine = OpenMachine())
                using (RegistryKey classes = machine.OpenSubKey(ClassRoot))
                {
                    string[] keys = classes.GetSubKeyNames();
                    for (int i = 0; i < keys.Length; i++)
                    {
                        using (RegistryKey key = classes.OpenSubKey(keys[i]))
                        {
                            string className = key.GetValue("Class") as string;
                            reporter.Report(ScanProgress.Traces, i, keys.Length, found.Count, () => className);
                            foreach (string valueName in ValueNames)
                                foreach (string service in (key.GetValue(valueName) as string[]) ?? new string[0])
                                    if (IsBroken(machine, service))
                                        found.Add(new FilterEntry { ClassKey = keys[i], ClassName = className, ValueName = valueName, Service = service });
                        }
                    }
                }
                return found;
            }
            catch
            {
                // 확실하지 않으면 아무것도 권하지 않음
                return new List<FilterEntry>();
            }
        }

        // 필터의 서비스 등록이 없거나, 등록은 있는데 드라이버 파일이 없음
        static bool IsBroken(RegistryKey machine, string service)
        {
            if (string.IsNullOrWhiteSpace(service) || service.IndexOf('\\') >= 0 || WindowsFilters.Contains(service)) return false;
            using (RegistryKey key = machine.OpenSubKey(ServiceRoot + "\\" + service))
            {
                if (key == null) return true;
                string image = key.GetValue("ImagePath", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                string path = DriverPath(image, service);
                return path != null && !File.Exists(path) && DriveIsReady(path);
            }
        }

        // 서비스의 ImagePath 를 실제 파일 경로로. 알 수 없는 꼴이면 null (= 건드리지 않음).
        public static string DriverPath(string image, string service)
        {
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (string.IsNullOrWhiteSpace(image)) return Path.Combine(windows, @"System32\drivers", service + ".sys");

            string path = Environment.ExpandEnvironmentVariables(image.Trim().Trim('"'));
            if (path.StartsWith(@"\??\")) path = path.Substring(4);
            if (path.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase)) path = Path.Combine(windows, path.Substring(12));
            else if (path.StartsWith(@"System32\", StringComparison.OrdinalIgnoreCase)) path = Path.Combine(windows, path);

            bool isLocalPath = path.Length > 3 && char.IsLetter(path[0]) && path[1] == ':' && path[2] == '\\';
            bool isDriver = path.EndsWith(".sys", StringComparison.OrdinalIgnoreCase);
            return isLocalPath && isDriver && path.IndexOfAny(Path.GetInvalidPathChars()) < 0 ? path : null;
        }

        // 드라이브째 안 보이는 것이면 파일이 없다고 볼 수 없음
        static bool DriveIsReady(string path)
        {
            return Directory.Exists(Path.GetPathRoot(path));
        }

        // ── 빼기 ─────────────────────────────────────────

        // 성공하면 null, 실패하면 이유
        public static string Remove(FilterEntry entry)
        {
            try
            {
                using (RegistryKey machine = OpenMachine())
                using (RegistryKey key = machine.OpenSubKey(ClassRoot + "\\" + entry.ClassKey, true))
                {
                    string[] current = key == null ? null : key.GetValue(entry.ValueName) as string[];
                    if (current == null || !current.Contains(entry.Service, StringComparer.OrdinalIgnoreCase)) return null;   // 이미 없음
                    if (!IsBroken(machine, entry.Service)) return Loc.T("StatusSkippedInUse");   // 검사한 뒤 다시 설치됨
                    if (!Backup(entry, current)) return Loc.T("StatusBackupFailed");

                    string[] rest = Without(current, entry.Service);
                    if (rest.Length == 0) key.DeleteValue(entry.ValueName);
                    else key.SetValue(entry.ValueName, rest, RegistryValueKind.MultiString);
                    return null;
                }
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        // 남은 필터의 순서는 그대로 (순서가 바뀌면 다르게 동작할 수 있음)
        public static string[] Without(string[] current, string service)
        {
            return current.Where(s => !string.Equals(s, service, StringComparison.OrdinalIgnoreCase)).ToArray();
        }

        // ── 백업 ─────────────────────────────────────────

        // 지금 값을 DriverBackup\Filters 에 .reg 파일로 저장. 두 번 누르면 되돌려짐.
        static bool Backup(FilterEntry entry, string[] current)
        {
            try
            {
                string folder = Path.Combine(DriverBackup.Root, "Filters");
                Directory.CreateDirectory(folder);
                string name = (entry.ClassName ?? entry.ClassKey) + " " + entry.ValueName + " " + DateTime.Now.ToString("yyyyMMdd_HHmmss");
                foreach (char bad in Path.GetInvalidFileNameChars()) name = name.Replace(bad, '_');
                string path = Path.Combine(folder, name + ".reg");
                for (int i = 2; File.Exists(path); i++) path = Path.Combine(folder, name + " (" + i + ").reg");
                File.WriteAllText(path, RegFile(entry, current), Encoding.Unicode);
                return new FileInfo(path).Length > 0;
            }
            catch
            {
                return false;
            }
        }

        public static string RegFile(FilterEntry entry, string[] values)
        {
            string multi = string.Concat(values.Select(v => v + "\0")) + "\0";
            string hex = string.Join(",", Encoding.Unicode.GetBytes(multi).Select(b => b.ToString("x2")));
            return "Windows Registry Editor Version 5.00\r\n\r\n[HKEY_LOCAL_MACHINE\\" + ClassRoot + "\\" + entry.ClassKey + "]\r\n\""
                 + entry.ValueName + "\"=hex(7):" + hex + "\r\n";
        }

        static RegistryKey OpenMachine()
        {
            return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        }
    }
}
