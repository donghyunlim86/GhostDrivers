// 제거: 무엇을 지울지 정하고(RemovalPlan), 확인을 받고, 순서대로 지웁니다.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace GhostDrivers
{
    static partial class App
    {
        // ── 제거 확인 ────────────────────────────────────

        // 지금 탭에서 지울 것과, 그 때문에 함께 지워지는 것
        //  - 장치 탭: 고른 장치 + 그 장치들만 쓰던 드라이버
        //  - 드라이버 탭: 고른 드라이버 + 그 드라이버를 쓰는 유령 장치
        //  - 앱 탭: 고른 앱 (앱이 설치한 드라이버는 앱과 함께 사라짐)
        class RemovalPlan
        {
            public List<DeviceItem> Devices = new List<DeviceItem>();
            public List<AppItem> Apps = new List<AppItem>();
            public List<DriverItem> Drivers = new List<DriverItem>();
            public List<RenumberItem> Renumbers = new List<RenumberItem>();
            public List<NumberItem> Numbers = new List<NumberItem>();

            // 지울 예전 네트워크 기록: 고른 것 + 바꿀 이름을 차지하고 있는 것
            public List<Guid> NetworksToDelete
            {
                get
                {
                    List<NetworkName> networks = Numbers.Where(n => n.Network != null).Select(n => n.Network).ToList();
                    return networks.Where(n => n.NewName == null).Select(n => n.Id)
                                   .Concat(networks.SelectMany(n => n.Blockers)).Distinct().ToList();
                }
            }
            public int LinkedCount;   // 함께 지워지는 수 (장치 탭이면 드라이버, 드라이버 탭이면 장치)
        }

        static RemovalPlan PlanRemoval()
        {
            RemovalPlan plan = new RemovalPlan();
            string tab = model.ActiveTab;
            if (tab == MainModel.DevicesTab)
            {
                plan.Devices = model.AllDevices.Where(d => d.IsPendingRemoval).ToList();
                plan.Drivers = model.DriversFreedBy(plan.Devices);
                plan.LinkedCount = plan.Drivers.Count;
            }
            if (tab == MainModel.DriversTab)
            {
                plan.Drivers = model.Drivers.Where(d => d.IsChecked && d.CanEdit).ToList();
                plan.Devices = model.DevicesUsing(plan.Drivers);
                plan.LinkedCount = plan.Devices.Count;
            }
            if (tab == MainModel.AppsTab)
                plan.Apps = model.Apps.Where(a => a.IsChecked && a.CanEdit).ToList();
            if (tab == MainModel.RenumberTab)
            {
                // 고른 장치 + 같은 이름의 유령 장치 (먼저 지워야 번호가 비음)
                plan.Renumbers = model.Renumbers.Where(r => r.IsChecked && r.CanEdit).ToList();
                plan.Devices = plan.Renumbers.SelectMany(r => r.RemainingGhosts).Where(g => g.CanEdit).Distinct().ToList();
                plan.LinkedCount = plan.Devices.Count;
                plan.Numbers = model.Networks.Where(n => n.IsChecked && n.CanEdit).ToList();
            }
            if (tab == MainModel.TracesTab)
                plan.Numbers = model.TraceItems.Where(n => n.IsChecked && n.CanEdit).ToList();
            return plan;
        }

        // Preview 가 리플렉션으로 이 이름을 찾으므로 이름·static·private 을 유지할 것
        static void AskConfirm()
        {
            RemovalPlan plan = PlanRemoval();
            string tab = model.ActiveTab;
            string message = null, linked = null;
            if (tab == MainModel.DevicesTab && plan.Devices.Count > 0)
            {
                message = Loc.N("ConfirmDevices", plan.Devices.Count);
                if (plan.LinkedCount > 0) linked = Loc.N("ConfirmLinkedDrivers", plan.LinkedCount);
            }
            else if (tab == MainModel.DriversTab && plan.Drivers.Count > 0)
            {
                message = Loc.N("ConfirmDrivers", plan.Drivers.Count);
                if (plan.LinkedCount > 0) linked = Loc.N("ConfirmLinkedDevices", plan.LinkedCount);
            }
            else if (tab == MainModel.AppsTab && plan.Apps.Count > 0)
            {
                message = Loc.N("ConfirmApps", plan.Apps.Count, string.Join(", ", plan.Apps.Select(a => a.Name)));
            }
            else if ((tab == MainModel.RenumberTab || tab == MainModel.TracesTab) && plan.Renumbers.Count + plan.Numbers.Count > 0)
            {
                message = ConfirmNumbers(plan);
                if (plan.LinkedCount > 0) linked = Loc.N("RenumberGhosts", plan.LinkedCount);
            }
            if (message == null) return;

            // 새 버전이 없는 드라이버를 지우면, 그 하드웨어를 다시 꽂을 때 드라이버를 새로 받아야 함
            int noNewer = plan.Drivers.Count(d => !d.IsOldVersion);
            string note = noNewer > 0 ? Loc.T("ConfirmNoNewer", noNewer) : null;
            if (tab == MainModel.RenumberTab && plan.Renumbers.Count > 0) note = Loc.T("RenumberWarn");
            if (plan.Numbers.Any(n => n.Filter != null) || plan.Renumbers.Any(r => r.Source.NeedsRestart)) note = Loc.T("FilterRestart");

            Find<TextBlock>("ConfirmTitle").Text = Loc.T("ConfirmTitle", model.ActionText);
            Find<TextBlock>("ConfirmMessage").Text = message;
            ShowConfirmLine("ConfirmLinked", linked);
            ShowConfirmLine("ConfirmNote", note);
            Find<TextBlock>("ConfirmFooter").Text = Loc.T("ConfirmIrreversible") + (model.RestorePoint ? Loc.T("ConfirmRestorePoint") : "");
            Find<Button>("ConfirmOk").Content = Loc.T(tab == MainModel.DriversTab ? "Delete" : tab == MainModel.RenumberTab || tab == MainModel.TracesTab ? "RenumberOk" : "Remove");
            Find<FrameworkElement>("ConfirmOverlay").Visibility = Visibility.Visible;
        }

        // 번호 정리 · 흔적 탭의 확인 문구: 하는 일마다 한 줄
        static string ConfirmNumbers(RemovalPlan plan)
        {
            List<string> lines = new List<string>();
            int renames = plan.Numbers.Count(n => n.NewName != null), deletes = plan.NetworksToDelete.Count;
            int filters = plan.Numbers.Count(n => n.Filter != null), ports = plan.Numbers.Count(n => n.Port > 0);
            if (plan.Renumbers.Count > 0) lines.Add(Loc.N("ConfirmRenumber", plan.Renumbers.Count));
            if (renames > 0) lines.Add(Loc.N("ConfirmNetworkRename", renames));
            if (deletes > 0) lines.Add(Loc.N("ConfirmNetworkDelete", deletes));
            if (filters > 0) lines.Add(Loc.N("ConfirmFilters", filters));
            if (ports > 0) lines.Add(Loc.N("ConfirmComPorts", ports));
            return string.Join("\n", lines);
        }

        static void ShowConfirmLine(string name, string text)
        {
            Find<TextBlock>(name + "Text").Text = text;
            Find<FrameworkElement>(name).Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
        }

        static void HideConfirm()
        {
            Find<FrameworkElement>("ConfirmOverlay").Visibility = Visibility.Collapsed;
            if (refreshAgain) RefreshSoon();   // 창이 떠 있는 동안 미뤄 둔 업데이트
        }

        // ── 제거 실행 ────────────────────────────────────

        // 한 번의 제거 작업 동안 쓰는 진행 상황과 결과 집계
        class Removal
        {
            public List<DriverItem> Drivers;   // 앱 강제 정리 중에 늘거나 줄 수 있음
            public int Total;
            public int Done;
            public int DevicesRemoved, DevicesFailed;
            public int AppsRemoved, AppsFailed;
            public int DriversDeleted, DriversFailed;
            public int Renumbered, RenumberFailed;
            public int TracesCleaned, TracesFailed, FiltersRemoved;
            public bool RestartNeeded;      // 재부팅해야 끝나는 번호 정리가 있음
            public bool NeedsRestart { get { return FiltersRemoved > 0 || RestartNeeded; } }
            public string InfFolder;
            public RemovalLog Log;
        }

        static async Task RemoveSelected()
        {
            // 지금 탭의 선택과, 그 때문에 함께 지워지는 것
            RemovalPlan plan = PlanRemoval();
            List<DeviceItem> devices = plan.Devices;
            List<AppItem> apps = plan.Apps;

            Removal run = new Removal();
            run.Drivers = plan.Drivers;
            run.Total = devices.Count + apps.Count + run.Drivers.Count + plan.Renumbers.Count + plan.Numbers.Count;
            run.InfFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF");
            run.Log = model.WriteLog ? OpenLog() : null;

            bool finished = false;
            changeCount++;
            model.IsBusy = true;
            try
            {
                if (model.RestorePoint && !await MakeRestorePoint()) return;

                await RemoveDevices(run, devices);
                await RemoveApps(run, apps);
                await RemoveDrivers(run);
                await RenumberDevices(run, plan.Renumbers);
                await CleanNumbers(run, plan);

                if (run.Log != null)
                {
                    run.Log.Result = string.Join(" · ", SummaryParts(run, devices.Count, apps.Count));
                    run.Log.Save();
                }
                model.StatusText = BuildSummary(run, devices.Count, apps.Count);
                finished = true;
            }
            finally
            {
                model.Progress = 0;
                model.IsBusy = false;
                model.DropRemoved();
                RefreshSoon();   // 덩달아 사라진 항목까지 반영
            }
            if (finished)
                ShowResult(ResultItems(run, plan), Loc.T("ResultTitle", string.Join(" · ", SummaryParts(run, devices.Count, apps.Count))),
                           run.NeedsRestart ? Loc.T("FilterRestart") : null);
        }

        // 복원 지점을 만들고, 실패하면 그래도 계속할지 묻는다. 그만두면 false.
        static async Task<bool> MakeRestorePoint()
        {
            model.StatusText = Loc.T("CreatingRestorePoint");
            string error = await Task.Run(() => DeviceScanner.CreateRestorePoint());
            if (error != null && !Confirm(Loc.T("ContinueWithoutRestorePoint", error)))
            {
                model.StatusText = Loc.T("Cancelled");
                return false;
            }
            return true;
        }

        static async Task RemoveDevices(Removal run, List<DeviceItem> devices)
        {
            foreach (DeviceItem device in devices)
            {
                model.StatusText = Loc.T("RemovingDevice", device.Name);
                string id = device.InstanceId;
                int result = await Task.Run(() => DeviceScanner.Remove(id));
                // 앱 제거 프로그램 등이 먼저 지운 장치도 목적은 이룬 것이므로 성공으로 침
                bool alreadyGone = result == DeviceScanner.ERROR_NOT_FOUND;
                if (result == 0 || alreadyGone)
                {
                    run.DevicesRemoved++;
                    device.SetStatus("Removed", Loc.T("StatusRemoved"));
                    Log(run.Log, ClassCatalog.DisplayName(device.Source.ClassName), device.Name, id, null);
                }
                else
                {
                    run.DevicesFailed++;
                    device.SetStatus("Failed", DeviceScanner.DescribeError(result));
                    Log(run.Log, ClassCatalog.DisplayName(device.Source.ClassName), device.Name, id, Reason(result));
                }
                StepProgress(run);
            }
        }

        // 앱의 제거 프로그램을 실행하고, 끝나지 않으면 (확인 후) 강제로 정리
        static async Task RemoveApps(Removal run, List<AppItem> apps)
        {
            foreach (AppItem item in apps)
            {
                InstalledApp app = item.App;
                model.StatusText = Loc.T("RemovingApp", app.Name);
                string detail = null;
                bool uninstalled = await Task.Run(() => AppLinker.Uninstall(app, out detail));

                if (uninstalled)
                {
                    run.AppsRemoved++;
                    item.SetStatus("Removed", Loc.T("StatusRemoved"));
                    Log(run.Log, Loc.T("NavApps"), app.Name, null, null);
                }
                else if (Confirm(ForceCleanQuestion(app, detail)))
                {
                    await ForceClean(run, item);
                }
                else
                {
                    run.AppsFailed++;
                    item.SetStatus("Failed", Loc.T("StatusNotRemoved"));
                    Log(run.Log, Loc.T("NavApps"), app.Name, null, detail ?? Loc.T("StatusNotRemoved"));
                }

                MarkDriversGoneWithApp(run, item);
                StepProgress(run);
            }
        }

        static string ForceCleanQuestion(InstalledApp app, string detail)
        {
            return Loc.T("ForceCleanQuestion", app.Name, detail != null ? " (" + detail + ")" : "");
        }

        static async Task ForceClean(Removal run, AppItem item)
        {
            InstalledApp app = item.App;
            model.StatusText = Loc.T("ForceCleaning", app.Name);
            List<string> cleaned = await Task.Run(() => AppLinker.ForceClean(app));
            Log(run.Log, Loc.T("NavApps"), app.Name, string.Join("\n", new[] { Loc.T("StatusForceCleaned") }.Concat(cleaned)), null);
            run.AppsRemoved++;
            item.SetStatus("Removed", Loc.T("StatusForceCleaned"));

            // 강제 정리했다면 그 앱의 드라이버도 함께 지운다
            foreach (DriverItem driver in item.Drivers)
            {
                if (driver.CanEdit && !run.Drivers.Contains(driver))
                {
                    run.Drivers.Add(driver);
                    run.Total++;
                }
            }
        }

        // 앱을 지우면서 드라이버도 이미 사라졌으면, 따로 지울 필요 없이 '삭제됨'으로 표시
        static void MarkDriversGoneWithApp(Removal run, AppItem item)
        {
            foreach (DriverItem driver in item.Drivers)
            {
                if (!driver.CanEdit || InfExists(run, driver.InfName)) continue;

                driver.SetStatus("Removed", Loc.T("StatusDeletedWithApp"));
                LogDriver(run, driver, null);
                if (run.Drivers.Remove(driver)) run.Total--;
                run.DriversDeleted++;
            }
        }

        static async Task RemoveDrivers(Removal run)
        {
            foreach (DriverItem driver in run.Drivers)
            {
                // 함께 지우려던 장치 제거에 실패해 아직 쓰는 장치가 남았으면 드라이버는 남김
                if (driver.RemainingUsers.Count > 0)
                {
                    run.DriversFailed++;
                    driver.SetStatus("Failed", Loc.T("StatusSkippedInUse"));
                    LogDriver(run, driver, driver.StatusText);
                    StepProgress(run);
                    continue;
                }

                string inf = driver.InfName;
                if (!InfExists(run, inf))
                {
                    run.DriversDeleted++;
                    driver.SetStatus("Removed", Loc.T("StatusAlreadyDeleted"));
                    LogDriver(run, driver, null);
                    StepProgress(run);
                    continue;
                }

                if (model.Backup)
                {
                    model.StatusText = Loc.T("BackingUp", inf);
                    string original = driver.OriginalInf, version = driver.Version;
                    if (!await Task.Run(() => DriverBackup.Save(inf, original, version)))
                    {
                        // 백업하지 못한 드라이버는 지우지 않음
                        run.DriversFailed++;
                        driver.SetStatus("Failed", Loc.T("StatusBackupFailed"));
                        LogDriver(run, driver, driver.StatusText);
                        StepProgress(run);
                        continue;
                    }
                }

                model.StatusText = Loc.T("DeletingDriver", driver.InfName);
                int result = await Task.Run(() => DeviceScanner.DeleteDriverPackage(inf));
                if (result == 0)
                {
                    run.DriversDeleted++;
                    driver.SetStatus("Removed", Loc.T("StatusDeleted"));
                    LogDriver(run, driver, null);
                }
                else
                {
                    run.DriversFailed++;
                    driver.SetStatus("Failed", DeviceScanner.DescribeError(result));
                    LogDriver(run, driver, Reason(result));
                }
                StepProgress(run);
            }
        }

        static void LogDriver(Removal run, DriverItem driver, string error)
        {
            string name = (driver.Provider + " " + (driver.OriginalInf ?? driver.InfName)).Trim();
            Log(run.Log, Loc.T("NavDrivers"), name, driver.OriginalInf != null ? driver.InfName : null, error);
        }

        // 연결된 장치를 다시 설치해 이름 번호를 당김 (같은 이름의 유령 장치는 RemoveDevices 에서 먼저 지움)
        static async Task RenumberDevices(Removal run, List<RenumberItem> items)
        {
            foreach (RenumberItem item in items)
            {
                NumberedDevice device = item.Source;
                model.StatusText = Loc.T("RenumberingDevice", device.Name);
                string newName = null;
                string id = device.InstanceId;
                if (device.NeedsRestart)
                {
                    // 지우기만 하고 기다리지 않음. 재부팅하면 Windows 가 낮은 번호로 다시 만듦
                    int removed = await Task.Run(() => Renumber.RemoveForRestart(id));
                    if (removed != 0)
                    {
                        run.RenumberFailed++;
                        item.SetStatus("Failed", DeviceScanner.DescribeError(removed));
                        Log(run.Log, Loc.T("SectionDeviceNames"), device.Name, id, Reason(removed));
                    }
                    else
                    {
                        run.Renumbered++;
                        run.RestartNeeded = true;
                        item.SetStatus("Removed", Loc.T("FilterRestart"));
                        Log(run.Log, Loc.T("SectionDeviceNames"), device.Name + " → " + device.NewName, id, null);
                    }
                    StepProgress(run);
                    continue;
                }
                int result = await Task.Run(() => Renumber.Reinstall(id, out newName));

                if (result != 0)
                {
                    run.RenumberFailed++;
                    item.SetStatus("Failed", result == Renumber.ERROR_NOT_BACK ? Loc.T("ErrNotBack") : DeviceScanner.DescribeError(result));
                    Log(run.Log, Loc.T("SectionDeviceNames"), device.Name, id, result == Renumber.ERROR_NOT_BACK ? item.StatusText : Reason(result));
                }
                else if (string.Equals(newName, device.Name, StringComparison.OrdinalIgnoreCase))
                {
                    run.RenumberFailed++;
                    item.SetStatus("Failed", Loc.T("RenumberUnchanged"));
                    Log(run.Log, Loc.T("SectionDeviceNames"), device.Name, id, item.StatusText);
                }
                else
                {
                    run.Renumbered++;
                    item.SetStatus("Removed", newName);
                    Log(run.Log, Loc.T("SectionDeviceNames"), device.Name + " → " + newName, id, null);
                }

                if (result == 0 && item.HasConnectionChange && item.RenameConnection)
                {
                    string target = device.NewConnectionName;
                    string error = await Task.Run(() => Renumber.RenameConnection(id, target));
                    Log(run.Log, Loc.T("SectionDeviceNames"), device.ConnectionName + " → " + target, id, error);
                }
                StepProgress(run);
            }
        }

        // 네트워크 이름, 필터, COM 포트 번호를 정리
        static async Task CleanNumbers(Removal run, RemovalPlan plan)
        {
            if (plan.Numbers.Count == 0) return;
            model.StatusText = Loc.T(plan.Numbers.Any(n => n.Network != null) ? "CleaningNumbers" : "CleaningTraces");

            // 1) 예전 네트워크 기록을 지움 (백업하지 못하면 지우지 않음)
            Dictionary<Guid, string> errors = new Dictionary<Guid, string>();
            List<Guid> deletes = plan.NetworksToDelete;
            bool backedUp = deletes.Count == 0 || await Task.Run(() => Networks.Backup());
            foreach (Guid id in deletes)
            {
                Guid target = id;
                string error = backedUp ? await Task.Run(() => Networks.Delete(target)) : Loc.T("StatusBackupFailed");
                if (error != null) errors[id] = error;
                else
                    foreach (NumberItem gone in model.Networks.Where(n => n.Network.Id == target))
                        gone.SetStatus("Removed", Loc.T("StatusRemoved"));
                NumberItem known = model.Networks.Concat(plan.Numbers).FirstOrDefault(n => n.Network != null && n.Network.Id == target);
                Log(run.Log, Loc.T("SectionNetworks"), known == null ? id.ToString("B") : known.OldName, known == null ? null : id.ToString("B"), error);
            }

            foreach (NumberItem item in plan.Numbers)
            {
                string error = null;
                NetworkName network = item.Network;
                if (item.Filter != null)
                {
                    FilterEntry filter = item.Filter;
                    error = await Task.Run(() => Filters.Remove(filter));
                    if (error == null) run.FiltersRemoved++;
                    Log(run.Log, Loc.T("SectionFilters"), filter.Service, ClassCatalog.DisplayName(filter.ClassName) + " · " + filter.ValueName + "\n" + filter.ClassKey, error);
                }
                else if (network == null)
                {
                    int[] ports = { item.Port };
                    error = await Task.Run(() => ComPorts.Release(ports));
                    Log(run.Log, Loc.T("SectionComPorts"), item.OldName, null, error);
                }
                else if (network.NewName == null) errors.TryGetValue(network.Id, out error);
                else
                {
                    // 2) 비워진 이름으로 바꿈
                    Guid blocked = network.Blockers.FirstOrDefault(errors.ContainsKey);
                    if (!errors.TryGetValue(blocked, out error))
                        error = await Task.Run(() => Networks.Rename(network.Id, network.NewName));
                    Log(run.Log, Loc.T("SectionNetworks"), network.Name + " → " + network.NewName, network.Id.ToString("B"), error);
                }

                if (network == null)
                {
                    if (error == null) run.TracesCleaned++;
                    else run.TracesFailed++;
                }
                else if (error == null) run.Renumbered++;
                else run.RenumberFailed++;
                item.SetStatus(error == null ? "Removed" : "Failed", error ?? Loc.T("StatusRemoved"));
                StepProgress(run);
            }
        }

        // 예: "완료 — 장치 4개 제거, 2개 실패 · 드라이버 1개 삭제   로그: GhostDrivers_….log"
        static string BuildSummary(Removal run, int deviceCount, int appCount)
        {
            List<string> parts = SummaryParts(run, deviceCount, appCount);
            if (run.NeedsRestart) parts.Add(Loc.T("FilterRestart"));

            string summary = Loc.T("Done", string.Join(" · ", parts));
            if (run.Log != null && run.Log.Saved)
                summary += Loc.T("DoneLog", run.Log.FileName);
            return summary;
        }

        static List<string> SummaryParts(Removal run, int deviceCount, int appCount)
        {
            List<string> parts = new List<string>();
            if (deviceCount > 0)
                parts.Add(Loc.N("DoneDevices", run.DevicesRemoved) + FailedSuffix(run.DevicesFailed));
            if (appCount > 0)
                parts.Add(Loc.N("DoneApps", run.AppsRemoved) + FailedSuffix(run.AppsFailed));
            if (run.DriversDeleted + run.DriversFailed > 0)
                parts.Add(Loc.N("DoneDrivers", run.DriversDeleted) + FailedSuffix(run.DriversFailed));
            if (run.Renumbered + run.RenumberFailed > 0)
                parts.Add(Loc.N("DoneRenumbered", run.Renumbered) + FailedSuffix(run.RenumberFailed));
            if (run.TracesCleaned + run.TracesFailed > 0)
                parts.Add(Loc.N("DoneTraces", run.TracesCleaned) + FailedSuffix(run.TracesFailed));
            return parts;
        }

        static string FailedSuffix(int failed)
        {
            return failed > 0 ? Loc.T("DoneFailed", failed) : "";
        }

        static void StepProgress(Removal run)
        {
            run.Done++;
            model.Progress = 100.0 * run.Done / run.Total;
        }

        static bool InfExists(Removal run, string infName)
        {
            return File.Exists(Path.Combine(run.InfFolder, infName));
        }
    }
}
