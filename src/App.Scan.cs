// 검사와 다시 검사. 장치를 꽂거나 빼면 뒤에서 조용히 다시 검사합니다.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace GhostDrivers
{
    static partial class App
    {
        // ── 검사 ─────────────────────────────────────────

        static async Task Rescan()
        {
            changeCount++;
            model.IsBusy = true;
            model.IsScanning = true;
            model.ScanError = null;
            model.ContentState = "Loading";
            model.StatusText = "";
            try
            {
                model.ResetScan();
                ScanReporter reporter = new ScanReporter(true);
                Task<ScanResult> scan = Task.Run(() => DeviceScanner.Scan(reporter));
                await ShowScan(reporter, scan);
                ScanResult result = await scan;
                model.Load(result, excludeClass, excludeName);
                model.ApplyFilter(Find<TextBox>("SearchBox").Text);
            }
            catch (Exception ex)
            {
                model.ScanError = Loc.T("ScanFailed", ex.Message);
            }
            finally
            {
                model.HasScanned = true;
                model.IsScanning = false;
                model.IsBusy = false;
                if (refreshAgain) RefreshSoon();
            }
        }

        // 뒤에서 도는 검사의 기록을 단계마다 같은 시간에 걸쳐 보여 줌. 검사가 더 느리면 거기에 맞춰 기다림.
        static async Task ShowScan(ScanReporter reporter, Task scan)
        {
            const double StepSeconds = 1.1;
            for (int step = 0; step < ScanProgress.StepCount; step++)
            {
                Stopwatch clock = Stopwatch.StartNew();
                while (true)
                {
                    // 도중에 검사가 실패하면 이 단계는 끝나지 않음
                    bool done = reporter.IsFinished(step);
                    if (!done && scan.IsCompleted && !reporter.IsFinished(step)) return;

                    double position = Math.Min(1, clock.Elapsed.TotalSeconds / StepSeconds);
                    ScanProgress progress = reporter.At(step, position);
                    if (progress != null) model.ApplyScanProgress(progress);
                    if (done && position >= 1) break;
                    await Task.Delay(30);
                }
            }
        }

        // ── 다시 검사 · 자동 업데이트 ─────────────────────
        // 하던 일을 막지 않고 뒤에서 검사한 뒤 달라진 것만 반영함.

        static bool isRefreshing, refreshAgain;
        static int changeCount;   // 제거·전체 검사를 시작할 때마다 커짐. 그 전에 시작한 검사 결과는 버림.

        // 탭의 '다시 검사' 버튼. 앱 폴더까지 뒤지는 느린 검사는 앱 탭에서만.
        static async Task RescanTab(bool searchFolders)
        {
            if (!model.CanRescan) return;
            model.IsRefreshing = true;
            int started = changeCount;
            string tab = model.ActiveTab;
            model.SetRescanNote(Loc.T("RescanBusy"), null);
            string note = null, mark = null;
            try
            {
                // 금방 끝나도 검사한 줄 알 수 있게 잠깐은 보여 줌
                Task moment = Task.Delay(1000);
                ScanResult result = await Task.Run(() => DeviceScanner.Scan(null, searchFolders));
                await moment;
                if (started == changeCount && CanApplyResult())
                {
                    HashSet<string> before = model.TabKeys();
                    ApplyResult(result, false);
                    note = RescanText(before, model.TabKeys());
                    mark = "Done";
                }
                else RefreshSoon();
            }
            catch (Exception ex)
            {
                note = Loc.T("ScanFailed", ex.Message);
                mark = "Failed";
            }
            finally
            {
                model.IsRefreshing = false;
            }
            if (model.ActiveTab != tab) return;
            model.SetRescanNote(note, mark);
            if (note == null) return;
            await Task.Delay(3500);
            if (model.RescanNote == note && !model.IsRefreshing) model.SetRescanNote(null, null);
        }

        static string RescanText(HashSet<string> before, HashSet<string> after)
        {
            int added = after.Count(k => !before.Contains(k)), gone = before.Count(k => !after.Contains(k));
            if (added == 0 && gone == 0) return Loc.T("RescanSame");
            if (gone == 0) return Loc.N("RescanMore", added);
            if (added == 0) return Loc.N("RescanFewer", gone);
            return Loc.T("RescanChanged");
        }

        // 조용히 다시 검사 (장치를 꽂거나 뺐을 때, 제거를 마쳤을 때)
        static async Task Refresh()
        {
            refreshAgain = true;
            if (isRefreshing) return;
            isRefreshing = true;
            try
            {
                while (refreshAgain && model.HasScanned && CanApplyResult())
                {
                    refreshAgain = false;
                    int started = changeCount;
                    ScanResult result = await Task.Run(() => DeviceScanner.Scan(null, false));
                    if (started == changeCount && CanApplyResult()) ApplyResult(result, true);
                    else refreshAgain = true;   // 하던 일이 끝나면 다시 (RefreshSoon)
                }
            }
            catch
            {
                // 자동 업데이트 실패는 조용히 넘어감. 다음 변화 때 다시 시도.
            }
            finally
            {
                isRefreshing = false;
            }
        }

        // 제거 중이거나 제거 확인 창이 떠 있을 땐 목록을 바꾸지 않음 (확인한 것과 지우는 것이 달라지지 않도록)
        static bool CanApplyResult()
        {
            return !model.IsBusy && Find<FrameworkElement>("ConfirmOverlay").Visibility != Visibility.Visible;
        }

        static void ApplyResult(ScanResult result, bool keepFailed)
        {
            model.Reload(result, excludeClass, excludeName, keepFailed);
            model.ApplyFilter(Find<TextBox>("SearchBox").Text);
        }

        // 장치를 꽂거나 빼면 Windows 가 신호를 여러 번 보내므로, 잠잠해진 뒤 한 번만 검사
        static DispatcherTimer refreshTimer;

        static void RefreshSoon()
        {
            refreshTimer.Stop();
            refreshTimer.Start();
        }

        static void WatchDevices()
        {
            refreshTimer = new DispatcherTimer();
            refreshTimer.Interval = TimeSpan.FromSeconds(1.5);
            refreshTimer.Tick += async (s, e) =>
            {
                refreshTimer.Stop();
                await Refresh();
            };
            window.SourceInitialized += (s, e) =>
                HwndSource.FromHwnd(new WindowInteropHelper(window).Handle).AddHook(OnWindowMessage);
        }

        static IntPtr OnWindowMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int WM_DEVICECHANGE = 0x0219;
            const int DBT_DEVNODES_CHANGED = 0x0007;
            if (msg == WM_DEVICECHANGE && wParam.ToInt64() == DBT_DEVNODES_CHANGED && model.HasScanned) RefreshSoon();
            return IntPtr.Zero;
        }
    }
}
