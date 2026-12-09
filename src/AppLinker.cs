// 드라이버를 설치한 '앱'(설치된 앱 목록의 항목) 찾기, 앱 제거, 강제 정리.
//
// 연결 기준: 앱 폴더(설치 위치·아이콘 위치·제거 프로그램 위치) 안에
//            드라이버 저장소의 원래 INF와 '파일명 + DriverVer'가 같은 INF가 있으면 그 앱이 설치한 드라이버로 봄.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace GhostDrivers
{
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

        // ── 연결 ─────────────────────────────────────

        public static void Link(List<OemPackage> packages)
        {
            List<InstalledApp> apps;
            try { apps = ReadApps(); } catch { return; }
            if (apps.Count == 0) return;

            // 원래 INF 이름 → 패키지들
            Dictionary<string, List<OemPackage>> byName = new Dictionary<string, List<OemPackage>>(StringComparer.OrdinalIgnoreCase);
            foreach (OemPackage p in packages)
            {
                if (p.OriginalInf == null) continue;
                List<OemPackage> l;
                if (!byName.TryGetValue(p.OriginalInf, out l)) byName[p.OriginalInf] = l = new List<OemPackage>();
                l.Add(p);
            }

            // 앱 → 그 앱이 설치한 패키지들
            Dictionary<InstalledApp, List<OemPackage>> owned = new Dictionary<InstalledApp, List<OemPackage>>();
            foreach (string inf in IndexInfFiles())
            {
                List<OemPackage> same;
                if (!byName.TryGetValue(Path.GetFileName(inf), out same)) continue;
                InstalledApp app = apps.FirstOrDefault(a => a.Folders.Any(f => IsUnder(inf, f)));
                if (app == null) continue;
                string date, ver;
                DeviceScanner.ParseDriverVer(DeviceScanner.ReadDriverVerLine(inf), out date, out ver);
                foreach (OemPackage p in same)
                {
                    if (p.Version == null || ver == null || !p.Version.Equals(ver, StringComparison.OrdinalIgnoreCase)) continue;
                    List<OemPackage> l;
                    if (!owned.TryGetValue(app, out l)) owned[app] = l = new List<OemPackage>();
                    if (!l.Contains(p)) l.Add(p);
                }
            }

            foreach (KeyValuePair<InstalledApp, List<OemPackage>> kv in owned)
            {
                bool shared = kv.Value.Any(p => p.InUse);   // 앱이 사용 중인 드라이버도 깔았으면 앱은 건드리지 않음
                foreach (OemPackage p in kv.Value)
                    if (p.App == null) { p.App = kv.Key; p.AppShared = shared; }
            }
        }

        static List<InstalledApp> ReadApps()
        {
            List<InstalledApp> list = new List<InstalledApp>();
            foreach (RegistryHive hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    if (hive == RegistryHive.CurrentUser && view == RegistryView.Registry32) continue;
                    using (RegistryKey b = RegistryKey.OpenBaseKey(hive, view))
                    using (RegistryKey root = b.OpenSubKey(UninstallKey))
                    {
                        if (root == null) continue;
                        foreach (string sub in root.GetSubKeyNames())
                            using (RegistryKey k = root.OpenSubKey(sub))
                            {
                                if (k == null) continue;
                                string name = Str(k, "DisplayName");
                                if (name == null || list.Any(a => a.Hive == hive && a.KeyPath.EndsWith("\\" + sub) && a.Name == name)) continue;
                                InstalledApp a2 = new InstalledApp();
                                a2.Name = name; a2.Hive = hive; a2.View = view;
                                a2.Publisher = Str(k, "Publisher");
                                a2.Version = Str(k, "DisplayVersion");
                                a2.KeyPath = UninstallKey + "\\" + sub;
                                a2.UninstallString = Str(k, "UninstallString");
                                a2.QuietUninstallString = Str(k, "QuietUninstallString");
                                object wi = k.GetValue("WindowsInstaller");
                                if (Regex.IsMatch(sub, @"^\{[0-9A-Fa-f\-]{36}\}$") && (Convert.ToString(wi) == "1"
                                    || (a2.UninstallString ?? "").IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) >= 0))
                                    a2.MsiProductCode = sub;
                                AddFolder(a2, Str(k, "InstallLocation"));
                                AddFolder(a2, DirOf(ExePath(Str(k, "DisplayIcon"))));
                                AddFolder(a2, DirOf(ExePath(a2.UninstallString)));
                                list.Add(a2);
                            }
                    }
                }
            return list;
        }

        static string DirOf(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            try { return Path.GetDirectoryName(Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'))); } catch { return null; }
        }

        static void AddFolder(InstalledApp a, string f)
        {
            if (string.IsNullOrWhiteSpace(f)) return;
            try { f = Path.GetFullPath(Environment.ExpandEnvironmentVariables(f.Trim().Trim('"'))).TrimEnd('\\'); } catch { return; }
            if (!IsAppFolderCandidate(f) || a.Folders.Contains(f, StringComparer.OrdinalIgnoreCase)) return;
            a.Folders.Add(f);
        }

        // Program Files / ProgramData 아래의 *.inf 목록 (권한 없는 폴더·연결 지점은 건너뜀)
        static List<string> IndexInfFiles()
        {
            List<string> result = new List<string>();
            foreach (string root in ProgramRoots())
            {
                Stack<string> st = new Stack<string>();
                st.Push(root);
                while (st.Count > 0)
                {
                    string d = st.Pop();
                    try
                    {
                        result.AddRange(Directory.GetFiles(d, "*.inf"));
                        foreach (string s in Directory.GetDirectories(d))
                            if ((File.GetAttributes(s) & FileAttributes.ReparsePoint) == 0) st.Push(s);
                    }
                    catch { }
                }
            }
            return result;
        }

        static IEnumerable<string> ProgramRoots()
        {
            HashSet<string> s = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string v in new[] { "ProgramW6432", "ProgramFiles", "ProgramFiles(x86)", "ProgramData" })
            {
                string p = Environment.GetEnvironmentVariable(v);
                if (!string.IsNullOrEmpty(p) && Directory.Exists(p)) s.Add(p.TrimEnd('\\'));
            }
            return s;
        }

        // 앱 폴더로 인정하는 위치: Program Files / ProgramData 아래 2단계 이상 (예: C:\Program Files\회사\제품)
        static bool IsAppFolderCandidate(string f)
        {
            foreach (string root in ProgramRoots())
                if (IsUnder(f, root))
                {
                    string rest = f.Substring(root.Length).Trim('\\');
                    return rest.Split('\\').Length >= 2;
                }
            return false;
        }

        static bool IsUnder(string path, string folder)
        {
            return path.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        }

        static string Str(RegistryKey k, string name)
        {
            object v = k.GetValue(name);
            string s = v == null ? null : v.ToString().Trim();
            return string.IsNullOrEmpty(s) ? null : s;
        }

        // "C:\a b\x.exe" -args  /  C:\a\x.exe,0  → 실행 파일 경로
        static string ExePath(string cmd)
        {
            if (string.IsNullOrWhiteSpace(cmd)) return null;
            cmd = cmd.Trim();
            if (cmd.StartsWith("\""))
            {
                int q = cmd.IndexOf('"', 1);
                return q > 1 ? cmd.Substring(1, q - 1) : null;
            }
            int e = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (e > 0) return cmd.Substring(0, e + 4);
            int comma = cmd.IndexOf(',');
            return comma > 0 ? cmd.Substring(0, comma) : cmd;
        }

        // ── 앱 제거 ──────────────────────────────────

        public static bool StillInstalled(InstalledApp a)
        {
            try
            {
                using (RegistryKey b = RegistryKey.OpenBaseKey(a.Hive, a.View))
                using (RegistryKey k = b.OpenSubKey(a.KeyPath))
                    return k != null;
            }
            catch { return true; }
        }

        /// <summary>앱의 제거 프로그램을 실행하고 끝날 때까지 기다림. 앱이 목록에서 사라지면 true.</summary>
        public static bool Uninstall(InstalledApp a, out string detail)
        {
            detail = null;
            try
            {
                string exe, args;
                if (a.MsiProductCode != null)
                {
                    exe = Path.Combine(Environment.SystemDirectory, "msiexec.exe");
                    args = "/x " + a.MsiProductCode + " /qn /norestart";
                }
                else
                {
                    string cmd = a.QuietUninstallString ?? a.UninstallString;
                    if (cmd == null) { detail = "제거 명령 없음"; return false; }
                    exe = ExePath(cmd);
                    args = cmd.Trim().StartsWith("\"") ? cmd.Trim().Substring(exe.Length + 2) : cmd.Trim().Substring(exe.Length);
                    exe = Environment.ExpandEnvironmentVariables(exe);
                    if (!File.Exists(exe)) { detail = "제거 프로그램 파일 없음"; return false; }
                }
                ProcessStartInfo psi = new ProcessStartInfo(exe, args.Trim());
                psi.UseShellExecute = false;
                psi.WorkingDirectory = Path.GetDirectoryName(exe);
                using (Process p = Process.Start(psi))
                {
                    WaitWithChildren(p);
                    if (a.MsiProductCode != null && p.ExitCode != 0 && p.ExitCode != 3010 && p.ExitCode != 1641 && p.ExitCode != 1605)
                        detail = "msiexec 종료 코드 " + p.ExitCode;
                }
                // 제거 프로그램이 끝난 뒤 목록 정리가 늦게 되는 경우가 있어 잠시 확인
                for (int i = 0; i < 10 && StillInstalled(a); i++) System.Threading.Thread.Sleep(500);
                bool ok = !StillInstalled(a);
                if (!ok && detail == null) detail = "제거가 끝나지 않음";
                return ok;
            }
            catch (Exception ex) { detail = ex.Message; return false; }
        }

        // 많은 제거 프로그램이 임시 폴더에 자신을 복사해 다시 실행하고 바로 끝남 → 자식 프로세스까지 기다림
        static void WaitWithChildren(Process root)
        {
            HashSet<int> tracked = new HashSet<int> { root.Id };
            while (true)
            {
                foreach (int child in ChildrenOf(tracked)) tracked.Add(child);
                bool anyAlive = false;
                foreach (int id in tracked.ToList())
                {
                    try { using (Process p = Process.GetProcessById(id)) if (!p.HasExited) anyAlive = true; }
                    catch { }
                }
                if (!anyAlive) return;
                System.Threading.Thread.Sleep(500);
            }
        }

        static List<int> ChildrenOf(HashSet<int> parents)
        {
            List<int> r = new List<int>();
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT ProcessId, ParentProcessId FROM Win32_Process"))
                    foreach (ManagementObject o in s.Get())
                    {
                        int pid = Convert.ToInt32(o["ProcessId"]), ppid = Convert.ToInt32(o["ParentProcessId"]);
                        if (parents.Contains(ppid) && !parents.Contains(pid)) r.Add(pid);
                    }
            }
            catch { }
            return r;
        }

        // ── 강제 정리: 앱 폴더·제거 프로그램 삭제 + 설치된 앱 목록에서 삭제 ──

        public static List<string> ForceClean(InstalledApp a)
        {
            List<string> log = new List<string>();
            List<InstalledApp> others;
            try { others = ReadApps().Where(x => x.Id != a.Id).ToList(); } catch { others = new List<InstalledApp>(); }
            foreach (string f in a.Folders)
            {
                // 다른 앱이 같은 폴더(또는 그 안)를 쓰면 지우지 않음 (예: 여러 앱이 함께 쓰는 공용 설치 도구 폴더)
                if (others.Any(o => o.Folders.Any(of => of.Equals(f, StringComparison.OrdinalIgnoreCase) || IsUnder(of, f) || IsUnder(f, of))))
                { log.Add("폴더 유지(다른 앱과 공유): " + f); continue; }
                if (!Directory.Exists(f)) continue;
                try { Directory.Delete(f, true); log.Add("폴더 삭제: " + f); }
                catch (Exception ex) { log.Add("폴더 일부 삭제 실패: " + f + " (" + ex.Message + ")"); }
            }
            try
            {
                using (RegistryKey b = RegistryKey.OpenBaseKey(a.Hive, a.View))
                    b.DeleteSubKeyTree(a.KeyPath, false);
                log.Add("설치된 앱 목록에서 삭제: " + a.Name);
            }
            catch (Exception ex) { log.Add("앱 목록 삭제 실패: " + ex.Message); }
            return log;
        }
    }
}
