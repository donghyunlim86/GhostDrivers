// 업데이트 버튼: 새 버전이 있으면 왼쪽 메뉴의 설정 위에 나타남. 누르면 받아서 바꾸고 앱을 다시 켬.
using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace GhostDrivers
{
    static partial class App
    {
        const string UpdatedFlag = "--updated";   // 업데이트 뒤 다시 켜질 때 붙는 표시
        static Version newVersion;

        // 테스트에서 바꿔 끼움
        internal static Action restart = () =>
        {
            Process.Start(Updater.AppPath, UpdatedFlag);
            window.Close();
        };

        static void WireUpdate(bool justUpdated)
        {
            Find<Button>("UpdateButton").Click += async (s, e) =>
            {
                if (model.Update == UpdateState.Done) model.Update = UpdateState.None;
                else await RunUpdate();
            };
            Find<Button>("CheckUpdateButton").Click += async (s, e) => await CheckUpdateNow();
            ShowUpdateManager();
            if (justUpdated)
            {
                model.UpdateDetail = typeof(App).Assembly.GetName().Version.ToString(3);
                model.Update = UpdateState.Done;
            }
            window.ContentRendered += async (s, e) =>
            {
                await Task.Run(() => Updater.CleanUp());
                await CheckUpdate();
            };
        }

        // winget·Scoop 으로 설치했으면 확인 버튼과 자동 확인을 숨기고, 버전 옆에 어디서 업데이트하는지 적음
        internal static void ShowUpdateManager()
        {
            string manager = Updater.Manager;
            Visibility shown = manager == null ? Visibility.Visible : Visibility.Collapsed;
            foreach (string name in new[] { "CheckUpdateButton", "CheckAutoLabel", "CheckAutoSwitch" })
                Find<FrameworkElement>(name).Visibility = shown;
            model.UpdatesFrom = manager;
        }

        static async Task CheckUpdate()
        {
            if (!model.CheckUpdates || model.Update == UpdateState.Downloading || Updater.Manager != null) return;
            Version found = await Task.Run(() => Updater.Find());
            if (found == null || !model.CheckUpdates || model.Update == UpdateState.Downloading) return;
            ShowUpdate(found);
        }

        // 설정의 '새 버전 확인' 버튼: 결과를 버전 옆에 알려줌
        static async Task CheckUpdateNow()
        {
            if (model.Update == UpdateState.Downloading || Updater.Manager != null) return;
            Button button = Find<Button>("CheckUpdateButton");
            button.IsEnabled = false;
            model.CheckNote = null;
            Version found = null;
            string note = null;
            try { found = await Task.Run(() => Updater.FindOrThrow()); }
            catch (Exception) { note = "CheckFailed"; }
            button.IsEnabled = true;

            if (found != null && model.Update != UpdateState.Downloading) ShowUpdate(found);
            else if (found == null) model.CheckNote = note ?? "UpToDate";
        }

        static void ShowUpdate(Version found)
        {
            newVersion = found;
            model.UpdateDetail = found.ToString();
            model.Update = UpdateState.Ready;
        }

        static async Task RunUpdate()
        {
            if (newVersion == null || model.Update == UpdateState.Downloading) return;
            model.UpdateError = null;
            model.UpdatePercent = 0;
            model.Update = UpdateState.Downloading;
            try
            {
                IProgress<int> progress = new Progress<int>(percent => model.UpdatePercent = percent);
                byte[] program = await Task.Run(() => Updater.Download(newVersion, progress.Report));
                while (model.IsBusy) await Task.Delay(500);   // 검사나 제거 중이면 끝날 때까지 기다림
                Updater.Install(program, newVersion);
                try { restart(); }
                catch { Updater.Undo(); throw; }
            }
            catch (Exception ex)
            {
                model.UpdateError = ex.Message;
                model.Update = UpdateState.Failed;
            }
        }
    }
}
