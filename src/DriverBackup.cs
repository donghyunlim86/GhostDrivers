// 드라이버를 지우기 전에 exe 옆 Backup 폴더에 저장하고, 나중에 다시 설치합니다. (Windows 의 pnputil 사용)
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace GhostDrivers
{
    static class DriverBackup
    {
        public static string Root
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Backup"); }
        }

        public static string DriverFolder { get { return Path.Combine(Root, "Drivers"); } }

        // 예: Backup\Drivers\nvlt 31.0.15.3623\  (성공하면 true)
        public static bool Save(string infName, string originalInf, string version)
        {
            string folder = null;
            try
            {
                string name = Path.GetFileNameWithoutExtension(originalInf ?? infName) + (version == null ? "" : " " + version);
                foreach (char bad in Path.GetInvalidFileNameChars()) name = name.Replace(bad, '_');
                folder = Path.Combine(DriverFolder, name);
                for (int i = 2; Directory.Exists(folder); i++) folder = Path.Combine(DriverFolder, name + " (" + i + ")");

                Directory.CreateDirectory(folder);
                int code = Run("pnputil.exe", "/export-driver " + infName + " \"" + folder + "\"");
                if (code == 0 && Directory.EnumerateFiles(folder, "*.inf", SearchOption.AllDirectories).Any()) return true;
                Directory.Delete(folder, true);
            }
            catch { }
            return false;
        }

        // 백업한 INF 하나를 드라이버 저장소에 다시 넣고, 맞는 장치가 있으면 설치. (성공하면 true)
        public static bool Restore(string infPath)
        {
            const int ERROR_SUCCESS_REBOOT_REQUIRED = 3010;
            const int ERROR_NO_MORE_ITEMS = 259;   // 넣었지만 지금 맞는 장치가 없거나 더 나은 드라이버를 쓰는 중
            int code = Run("pnputil.exe", "/add-driver \"" + infPath + "\" /install");
            return code == 0 || code == ERROR_SUCCESS_REBOOT_REQUIRED || code == ERROR_NO_MORE_ITEMS;
        }

        // Windows 도구를 창 없이 실행하고 종료 코드를 돌려줌
        public static int Run(string tool, string arguments)
        {
            ProcessStartInfo info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, tool), arguments);
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            using (Process process = Process.Start(info))
            {
                process.WaitForExit();
                return process.ExitCode;
            }
        }
    }
}
