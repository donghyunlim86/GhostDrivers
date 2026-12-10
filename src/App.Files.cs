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

        internal static StreamWriter OpenLog()
        {
            try
            {
                string fileName = "GhostDrivers_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".log";
                string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "log");
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, fileName);
                StreamWriter writer = new StreamWriter(path, false, new UTF8Encoding(true));
                string startedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                writer.WriteLine("# Ghost Drivers " + startedAt + " on " + Environment.MachineName);
                writer.WriteLine("# Result\tClass\tName\tInstanceId/Inf\tError");
                return writer;
            }
            catch
            {
                // 로그를 못 남겨도 제거 작업은 계속
                return null;
            }
        }

        // 탭으로 구분한 한 줄을 쓰고 바로 저장 (도중에 멈춰도 기록이 남도록)
        internal static void Log(StreamWriter writer, params string[] columns)
        {
            if (writer == null) return;
            writer.WriteLine(string.Join("\t", columns));
            writer.Flush();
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
