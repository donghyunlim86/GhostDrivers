// 파일로 남기는 것: 로그, 보고서, 드라이버 백업 복원.
using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;

namespace GhostDrivers
{
    static partial class App
    {
        // ── 로그 파일 ────────────────────────────────────

        internal static RemovalLog OpenLog()
        {
            return new RemovalLog(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "log"));
        }

        // error: 실패한 까닭. 성공이면 null.
        internal static void Log(RemovalLog log, string section, string name, string detail, string error)
        {
            if (log != null) log.Add(section, name, detail, error);
        }

        // 실패한 까닭 + Windows 오류 번호
        internal static string Reason(int result)
        {
            string reason = DeviceScanner.DescribeError(result);
            return result < 0 && result > -100 || reason.Contains(result.ToString("X")) ? reason : reason + " (0x" + result.ToString("X") + ")";
        }

        // ── 보고서 · 드라이버 복원 ───────────────────────

        static void SaveReport()
        {
            Microsoft.Win32.SaveFileDialog dialog = new Microsoft.Win32.SaveFileDialog();
            dialog.FileName = "GhostDrivers_report_" + DateTime.Now.ToString("yyyyMMdd") + ".txt";
            dialog.Filter = "TXT|*.txt";
            if (dialog.ShowDialog(window) == true) Report.Save(model, dialog.FileName);
        }

        // 백업 폴더에서 INF 를 골라 다시 설치
        static async Task RestoreDrivers()
        {
            if (model.IsBusy) return;
            if (!Directory.Exists(DriverBackup.DriverFolder))
            {
                Tell(Loc.T("BackupNone"));
                return;
            }
            Microsoft.Win32.OpenFileDialog dialog = new Microsoft.Win32.OpenFileDialog();
            dialog.InitialDirectory = DriverBackup.DriverFolder;
            dialog.Filter = "INF|*.inf";
            dialog.Multiselect = true;
            if (dialog.ShowDialog(window) != true) return;

            changeCount++;
            model.IsBusy = true;
            int failed = 0;
            try
            {
                foreach (string path in dialog.FileNames)
                {
                    string inf = path;
                    if (!await Task.Run(() => DriverBackup.Restore(inf))) failed++;
                }
            }
            finally
            {
                model.IsBusy = false;
                RefreshSoon();
            }
            Tell(Loc.N("RestoreDone", dialog.FileNames.Length - failed) + FailedSuffix(failed));
        }

        static void Tell(string message)
        {
            MessageBox.Show(window, message, "Ghost Drivers", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
