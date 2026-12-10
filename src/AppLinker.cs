// 드라이버를 설치한 '앱'(설치된 앱 목록의 항목) 찾기, 앱 제거, 강제 정리.
//
// 연결 기준: 앱 폴더(설치 위치·아이콘 위치·제거 프로그램 위치) 안에
//            드라이버 저장소의 원래 INF와 '파일명 + DriverVer'가 같은 INF가 있으면 그 앱이 설치한 드라이버로 봄.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace GhostDrivers
{
    // ── 설치된 앱 하나 ───────────────────────────────────
    class InstalledApp
    {
        public string Name;
        public string Publisher;
        public string Version;
        public RegistryHive Hive;
        public RegistryView View;
        public string KeyPath;              // SOFTWARE\...\Uninstall\<이름>
        public string UninstallString;
        public string QuietUninstallString;
        public string MsiProductCode;       // MSI 설치 앱이면 {GUID}
        public List<string> Folders = new List<string>();

        public string Id { get { return Hive + "|" + View + "|" + KeyPath; } }
    }

    static class AppLinker
    {
        const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

        // 앱 폴더에서 찾은 INF 파일들. 폴더를 모두 뒤지는 게 검사 시간의 대부분이라, 빠른 검사에서는 지난번 것을 다시 씀.
        static List<string> lastInfFiles;

        // ── 연결 ─────────────────────────────────────────

        public static void Link(List<OemPackage> packages, ScanReporter reporter, bool searchFolders)
        {
            reporter.Report(ScanProgress.Apps, 0, 1, 0, null, true);
            List<InstalledApp> apps;
            try
            {
                apps = ReadApps();
            }
            catch
            {
                return;
            }
            if (apps.Count == 0) return;

            Dictionary<string, List<OemPackage>> byOriginalInf = GroupByOriginalInf(packages);
            Dictionary<InstalledApp, List<OemPackage>> owned = FindOwnedPackages(apps, byOriginalInf, reporter, searchFolders);

            foreach (KeyValuePair<InstalledApp, List<OemPackage>> entry in owned)
            {
                // 앱이 사용 중인 드라이버도 깔았으면 앱은 건드리지 않음
                bool shared = entry.Value.Any(p => p.InUse);
                foreach (OemPackage package in entry.Value)
                {
                    if (package.App != null) continue;
                    package.App = entry.Key;
                    package.AppShared = shared;
                }
            }
        }

        // 원래 INF 이름 → 패키지들
        static Dictionary<string, List<OemPackage>> GroupByOriginalInf(List<OemPackage> packages)
        {
            Dictionary<string, List<OemPackage>> byName =
                new Dictionary<string, List<OemPackage>>(StringComparer.OrdinalIgnoreCase);
            foreach (OemPackage package in packages)
            {
                if (package.OriginalInf == null) continue;
                List<OemPackage> list;
                if (!byName.TryGetValue(package.OriginalInf, out list))
                {
                    list = new List<OemPackage>();
                    byName[package.OriginalInf] = list;
                }
                list.Add(package);
            }
            return byName;
        }

        // 앱 → 그 앱이 설치한 패키지들 (앱 폴더 안 INF의 파일명·버전이 같은 것)
        static Dictionary<InstalledApp, List<OemPackage>> FindOwnedPackages(
            List<InstalledApp> apps, Dictionary<string, List<OemPackage>> byOriginalInf, ScanReporter reporter, bool searchFolders)
        {
            Dictionary<InstalledApp, List<OemPackage>> owned = new Dictionary<InstalledApp, List<OemPackage>>();
            List<string> infFiles = lastInfFiles;
            if (searchFolders || infFiles == null) lastInfFiles = infFiles = IndexInfFiles(reporter);
            foreach (string inf in infFiles)
            {
                List<OemPackage> sameName;
                if (!byOriginalInf.TryGetValue(Path.GetFileName(inf), out sameName)) continue;

                InstalledApp app = apps.FirstOrDefault(a => a.Folders.Any(f => IsUnder(inf, f)));
                if (app == null) continue;

                string date, version;
                DeviceScanner.ParseDriverVer(DeviceScanner.ReadDriverVerLine(inf), out date, out version);

                foreach (OemPackage package in sameName)
                {
                    if (package.Version == null || version == null) continue;
                    if (!package.Version.Equals(version, StringComparison.OrdinalIgnoreCase)) continue;

                    List<OemPackage> list;
                    if (!owned.TryGetValue(app, out list))
                    {
                        list = new List<OemPackage>();
                        owned[app] = list;
                    }
                    if (!list.Contains(package)) list.Add(package);
                }
            }
            return owned;
        }

        // ── 설치된 앱 목록 읽기 ──────────────────────────

        static List<InstalledApp> ReadApps()
        {
            List<InstalledApp> list = new List<InstalledApp>();
            foreach (RegistryHive hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    // 사용자 영역은 32/64비트 구분이 없어 한 번만 읽음
                    if (hive == RegistryHive.CurrentUser && view == RegistryView.Registry32) continue;
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                    using (RegistryKey root = baseKey.OpenSubKey(UninstallKey))
                    {
                        if (root == null) continue;
                        foreach (string sub in root.GetSubKeyNames())
                            using (RegistryKey key = root.OpenSubKey(sub))
                            {
                                if (key == null) continue;
                                string name = ReadString(key, "DisplayName");
                                if (name == null || IsAlreadyListed(list, hive, sub, name)) continue;
                                list.Add(ReadApp(key, sub, name, hive, view));
                            }
                    }
                }
            return list;
        }

        // 64비트·32비트 보기에 같은 항목이 겹쳐 보이는 경우
        static bool IsAlreadyListed(List<InstalledApp> list, RegistryHive hive, string sub, string name)
        {
            return list.Any(a => a.Name == name && a.Hive == hive && a.KeyPath.EndsWith("\\" + sub, StringComparison.Ordinal));
        }

        static InstalledApp ReadApp(RegistryKey key, string sub, string name, RegistryHive hive, RegistryView view)
        {
            InstalledApp app = new InstalledApp();
            app.Name = name;
            app.Hive = hive;
            app.View = view;
            app.Publisher = ReadString(key, "Publisher");
            app.Version = ReadString(key, "DisplayVersion");
            app.KeyPath = UninstallKey + "\\" + sub;
            app.UninstallString = ReadString(key, "UninstallString");
            app.QuietUninstallString = ReadString(key, "QuietUninstallString");

            object windowsInstaller = key.GetValue("WindowsInstaller");
            if (IsMsiProduct(sub, windowsInstaller, app.UninstallString)) app.MsiProductCode = sub;

            AddFolder(app, ReadString(key, "InstallLocation"));
            AddFolder(app, FolderOf(ExePath(ReadString(key, "DisplayIcon"))));
            AddFolder(app, FolderOf(ExePath(app.UninstallString)));
            return app;
        }

        // 키 이름이 {GUID} 이고 Windows Installer 로 설치된 앱
        static bool IsMsiProduct(string sub, object windowsInstaller, string uninstallString)
        {
            if (!Regex.IsMatch(sub, @"^\{[0-9A-Fa-f\-]{36}\}$")) return false;
            return Convert.ToString(windowsInstaller) == "1"
                || (uninstallString ?? "").IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static void AddFolder(InstalledApp app, string folder)
        {
            if (string.IsNullOrWhiteSpace(folder)) return;
            try
            {
                folder = Path.GetFullPath(Environment.ExpandEnvironmentVariables(folder.Trim().Trim('"'))).TrimEnd('\\');
            }
            catch
            {
                return;
            }
            if (!IsAppFolderCandidate(folder) || app.Folders.Contains(folder, StringComparer.OrdinalIgnoreCase)) return;
            app.Folders.Add(folder);
        }

        // ── 폴더 찾기 ────────────────────────────────────

        // Program Files / ProgramData 아래의 *.inf 목록 (권한 없는 폴더·연결 지점은 건너뜀)
        // 맨 위 폴더(대개 회사·제품 폴더)들을 여러 개 동시에 뒤지고, 진행 막대도 그 단위로 셈
        static List<string> IndexInfFiles(ScanReporter reporter)
        {
            List<string> result = new List<string>();
            List<string> topFolders = new List<string>();
            foreach (string root in ProgramRoots())
                ReadFolder(root, result, topFolders);

            List<string>[] found = new List<string>[topFolders.Count];
            object gate = new object();
            int done = 0;
            ParallelOptions options = new ParallelOptions();
            options.MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount);
            // 폴더 크기가 제각각이라 하나씩 나눠 줌
            Parallel.ForEach(Partitioner.Create(Enumerable.Range(0, topFolders.Count), EnumerablePartitionerOptions.NoBuffering), options, i =>
            {
                List<string> files = found[i] = new List<string>();
                List<string> pending = new List<string> { topFolders[i] };
                while (pending.Count > 0)
                {
                    string folder = pending[pending.Count - 1];
                    pending.RemoveAt(pending.Count - 1);
                    lock (gate) reporter.Report(ScanProgress.Apps, done, topFolders.Count, 0, () => folder);
                    ReadFolder(folder, files, pending);
                }
                lock (gate) done++;
            });
            foreach (List<string> files in found) result.AddRange(files);
            return result;
        }

        // 폴더 안의 INF 파일과 하위 폴더를 목록에 더함. 연결 지점(다른 곳을 가리키는 폴더)은 뺌.
        static void ReadFolder(string folder, List<string> infFiles, List<string> children)
        {
            try
            {
                // 이름과 속성을 한 번에 읽음 (파일·폴더·속성을 따로 읽으면 몇 배 느림)
                foreach (FileSystemInfo item in new DirectoryInfo(folder).EnumerateFileSystemInfos())
                {
                    if ((item.Attributes & FileAttributes.Directory) == 0)
                    {
                        if (item.Name.EndsWith(".inf", StringComparison.OrdinalIgnoreCase)) infFiles.Add(Path.Combine(folder, item.Name));
                    }
                    else if ((item.Attributes & FileAttributes.ReparsePoint) == 0) children.Add(Path.Combine(folder, item.Name));
                }
            }
            catch { }
        }

        static HashSet<string> programRoots;

        static IEnumerable<string> ProgramRoots()
        {
            if (programRoots != null) return programRoots;
            HashSet<string> roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string variable in new[] { "ProgramW6432", "ProgramFiles", "ProgramFiles(x86)", "ProgramData" })
            {
                string path = Environment.GetEnvironmentVariable(variable);
                if (!string.IsNullOrEmpty(path) && Directory.Exists(path)) roots.Add(path.TrimEnd('\\'));
            }
            return programRoots = roots;
        }

        // 앱 폴더로 인정하는 위치: Program Files / ProgramData 아래 2단계 이상 (예: C:\Program Files\회사\제품)
        static bool IsAppFolderCandidate(string folder)
        {
            foreach (string root in ProgramRoots())
                if (IsUnder(folder, root))
                {
                    string rest = folder.Substring(root.Length).Trim('\\');
                    return rest.Split('\\').Length >= 2;
                }
            return false;
        }

        static bool IsUnder(string path, string folder)
        {
            return path.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        }

        // ── 문자열 도우미 ────────────────────────────────

        // 비어 있으면 null
        static string ReadString(RegistryKey key, string name)
        {
            object value = key.GetValue(name);
            string text = value == null ? null : value.ToString().Trim();
            return string.IsNullOrEmpty(text) ? null : text;
        }

        static string FolderOf(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            try
            {
                return Path.GetDirectoryName(Environment.ExpandEnvironmentVariables(path.Trim().Trim('"')));
            }
            catch
            {
                return null;
            }
        }

        // "C:\a b\x.exe" -args  /  C:\a\x.exe,0  → 실행 파일 경로
        static string ExePath(string command)
        {
            if (string.IsNullOrWhiteSpace(command)) return null;
            command = command.Trim();
            if (command.StartsWith("\""))
            {
                int closingQuote = command.IndexOf('"', 1);
                return closingQuote > 1 ? command.Substring(1, closingQuote - 1) : null;
            }
            int exeEnd = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeEnd > 0) return command.Substring(0, exeEnd + 4);
            int comma = command.IndexOf(',');
            return comma > 0 ? command.Substring(0, comma) : command;
        }

        // ── 앱 제거 ──────────────────────────────────────

        public static bool StillInstalled(InstalledApp a)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(a.Hive, a.View))
                using (RegistryKey key = baseKey.OpenSubKey(a.KeyPath))
                    return key != null;
            }
            catch
            {
                return true;
            }
        }

        /// <summary>앱의 제거 프로그램을 실행하고 끝날 때까지 기다림. 앱이 목록에서 사라지면 true.</summary>
        public static bool Uninstall(InstalledApp a, out string detail)
        {
            detail = null;
            try
            {
                string exe, args;
                if (!TryGetUninstallCommand(a, out exe, out args, out detail)) return false;

                ProcessStartInfo startInfo = new ProcessStartInfo(exe, args.Trim());
                startInfo.UseShellExecute = false;
                startInfo.WorkingDirectory = Path.GetDirectoryName(exe);
                using (Process process = Process.Start(startInfo))
                {
                    WaitWithChildren(process);
                    if (a.MsiProductCode != null && !IsMsiSuccess(process.ExitCode))
                        detail = Loc.T("MsiExitCode", process.ExitCode);
                }

                // 제거 프로그램이 끝난 뒤 목록 정리가 늦게 되는 경우가 있어 잠시 확인
                for (int i = 0; i < 10 && StillInstalled(a); i++)
                    Thread.Sleep(500);

                bool removed = !StillInstalled(a);
                if (!removed && detail == null) detail = Loc.T("UninstallNotFinished");
                return removed;
            }
            catch (Exception ex)
            {
                detail = ex.Message;
                return false;
            }
        }

        // MSI 앱은 msiexec 로 조용히, 나머지는 앱이 등록한 제거 명령으로
        static bool TryGetUninstallCommand(InstalledApp a, out string exe, out string args, out string detail)
        {
            detail = null;
            if (a.MsiProductCode != null)
            {
                exe = Path.Combine(Environment.SystemDirectory, "msiexec.exe");
                args = "/x " + a.MsiProductCode + " /qn /norestart";
                return true;
            }

            exe = null;
            args = null;
            string command = a.QuietUninstallString ?? a.UninstallString;
            if (command == null)
            {
                detail = Loc.T("NoUninstallCommand");
                return false;
            }

            string trimmed = command.Trim();
            exe = ExePath(command);
            // 따옴표로 감싼 경로면 따옴표 두 글자만큼 더 건너뜀
            args = trimmed.StartsWith("\"") ? trimmed.Substring(exe.Length + 2) : trimmed.Substring(exe.Length);
            exe = Environment.ExpandEnvironmentVariables(exe);
            if (!File.Exists(exe))
            {
                detail = Loc.T("UninstallerMissing");
                return false;
            }
            return true;
        }

        // 3010·1641: 성공(재부팅 필요), 1605: 이미 제거됨
        static bool IsMsiSuccess(int exitCode)
        {
            return exitCode == 0 || exitCode == 3010 || exitCode == 1641 || exitCode == 1605;
        }

        // 많은 제거 프로그램이 임시 폴더에 자신을 복사해 다시 실행하고 바로 끝남 → 자식 프로세스까지 기다림
        static void WaitWithChildren(Process root)
        {
            HashSet<int> tracked = new HashSet<int> { root.Id };
            while (true)
            {
                foreach (int child in ChildrenOf(tracked))
                    tracked.Add(child);
                if (!AnyAlive(tracked)) return;
                Thread.Sleep(500);
            }
        }

        static bool AnyAlive(HashSet<int> processIds)
        {
            bool anyAlive = false;
            foreach (int id in processIds.ToList())
            {
                try
                {
                    using (Process process = Process.GetProcessById(id))
                        if (!process.HasExited) anyAlive = true;
                }
                catch { }
            }
            return anyAlive;
        }

        static List<int> ChildrenOf(HashSet<int> parents)
        {
            List<int> children = new List<int>();
            try
            {
                string query = "SELECT ProcessId, ParentProcessId FROM Win32_Process";
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(query))
                    foreach (ManagementObject process in searcher.Get())
                    {
                        int id = Convert.ToInt32(process["ProcessId"]);
                        int parentId = Convert.ToInt32(process["ParentProcessId"]);
                        if (parents.Contains(parentId) && !parents.Contains(id)) children.Add(id);
                    }
            }
            catch { }
            return children;
        }

        // ── 강제 정리 ────────────────────────────────────
        // 제거 프로그램이 실패했을 때: 앱 폴더·제거 프로그램 삭제 + 설치된 앱 목록에서 삭제

        public static List<string> ForceClean(InstalledApp a)
        {
            List<string> log = new List<string>();
            List<InstalledApp> others;
            try
            {
                others = ReadApps().Where(x => x.Id != a.Id).ToList();
            }
            catch
            {
                others = new List<InstalledApp>();
            }

            foreach (string folder in a.Folders)
            {
                // 다른 앱이 같은 폴더(또는 그 안)를 쓰면 지우지 않음 (예: 여러 앱이 함께 쓰는 공용 설치 도구 폴더)
                if (IsSharedFolder(others, folder))
                {
                    log.Add(Loc.T("LogFolderKept", folder));
                    continue;
                }
                if (!Directory.Exists(folder)) continue;
                try
                {
                    Directory.Delete(folder, true);
                    log.Add(Loc.T("LogFolderDeleted", folder));
                }
                catch (Exception ex)
                {
                    log.Add(Loc.T("LogFolderPartial", folder, ex.Message));
                }
            }

            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(a.Hive, a.View))
                    baseKey.DeleteSubKeyTree(a.KeyPath, false);
                log.Add(Loc.T("LogAppEntryDeleted", a.Name));
            }
            catch (Exception ex)
            {
                log.Add(Loc.T("LogAppEntryFailed", ex.Message));
            }
            return log;
        }

        static bool IsSharedFolder(List<InstalledApp> others, string folder)
        {
            return others.Any(o => o.Folders.Any(other =>
                other.Equals(folder, StringComparison.OrdinalIgnoreCase)
                || IsUnder(other, folder)
                || IsUnder(folder, other)));
        }
    }
}
