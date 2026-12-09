// 창 없이 명령줄로 실행하기 (여러 PC 를 관리할 때).
//   GhostDrivers.exe /report [파일]                 검사 결과를 파일로 저장 (지우지 않음)
//   GhostDrivers.exe /remove devices|drivers|all    유령 장치·드라이버 제거
//       /olderthan 365    마지막 연결이 365일 넘은 장치만
//       /restorepoint     먼저 복원 지점 만들기 (실패하면 지우지 않고 끝냄)
//       /backup           드라이버를 지우기 전에 백업
// 종료 코드: 0 성공, 1 일부 실패, 2 잘못된 명령, 3 복원 지점 실패, 4 검사 실패
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace GhostDrivers
{
    class CommandLine
    {
        public const string Usage =
            "GhostDrivers.exe /report [file]\n" +
            "GhostDrivers.exe /remove devices|drivers|all [/olderthan days] [/restorepoint] [/backup]\n\n" +
            "/report\tSave what was found to a text file. Nothing is removed.\n" +
            "/remove\tRemove without asking. Items excluded in GhostDrivers.ini are kept.\n" +
            "/olderthan\tOnly devices last connected more than this many days ago.\n" +
            "/restorepoint\tCreate a restore point first. If that fails, nothing is removed.\n" +
            "/backup\tBack up each driver before deleting it.\n\n" +
            "Exit codes: 0 done, 1 some items failed, 2 wrong command, 3 no restore point, 4 scan failed";

        public string ReportPath;
        public bool WantsReport, RemoveDevices, RemoveDrivers, RestorePoint, Backup, Help, IsValid = true;
        public int OlderThanDays;

        public static CommandLine Parse(string[] args)
        {
            CommandLine command = new CommandLine();
            for (int i = 0; i < args.Length; i++)
            {
                string name = args[i].TrimStart('/', '-').ToLowerInvariant();
                bool isOption = args[i].StartsWith("/") || args[i].StartsWith("-");
                string next = i + 1 < args.Length && !args[i + 1].StartsWith("/") && !args[i + 1].StartsWith("-") ? args[i + 1] : null;
                if (!isOption) { command.IsValid = false; continue; }
                switch (name)
                {
                    case "report":
                        command.WantsReport = true;
                        if (next != null) { command.ReportPath = next; i++; }
                        break;
                    case "remove":
                        string what = (next ?? "").ToLowerInvariant();
                        command.RemoveDevices = what == "devices" || what == "all";
                        command.RemoveDrivers = what == "drivers" || what == "all";
                        if (!command.RemoveDevices && !command.RemoveDrivers) command.IsValid = false;
                        if (next != null) i++;
                        break;
                    case "olderthan":
                        if (!int.TryParse(next, out command.OlderThanDays) || command.OlderThanDays < 1) command.IsValid = false;
                        if (next != null) i++;
                        break;
                    case "restorepoint": command.RestorePoint = true; break;
                    case "backup": command.Backup = true; break;
                    case "?":
                    case "h":
                    case "help": command.Help = true; break;
                    default: command.IsValid = false; break;
                }
            }
            bool removes = command.RemoveDevices || command.RemoveDrivers;
            if (!removes && !command.WantsReport && !command.Help) command.IsValid = false;
            // 날짜는 장치에만 있으므로, 드라이버만 지울 때 쓰면 뜻과 다르게 모두 지워짐
            if (command.OlderThanDays > 0 && !command.RemoveDevices) command.IsValid = false;
            return command;
        }

        // 지울 유령 장치: ini 의 제외 목록과, 날짜 조건에 안 맞거나 날짜를 모르는 것은 뺌
        public List<DeviceItem> ChooseDevices(MainModel model)
        {
            if (!RemoveDevices) return new List<DeviceItem>();
            DateTime limit = DateTime.Now.AddDays(-OlderThanDays);
            return model.AllDevices.Where(d => !d.IsExcluded
                                            && (OlderThanDays == 0 || (d.Source.LastSeen != null && d.Source.LastSeen < limit))).ToList();
        }

        public int Run(MainModel model, IList<string> excludeClass, IList<string> excludeName)
        {
            if (!IsValid) return 2;
            try
            {
                model.Load(DeviceScanner.Scan(), excludeClass, excludeName);
                if (WantsReport)
                    Report.Save(model, Path.GetFullPath(ReportPath ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GhostDrivers_report.txt")));
                if (!RemoveDevices && !RemoveDrivers) return 0;

                if ((RestorePoint || model.RestorePoint) && DeviceScanner.CreateRestorePoint() != null) return 3;

                bool failed = false;
                using (StreamWriter log = model.WriteLog ? App.OpenLog() : null)
                {
                    foreach (DeviceItem device in ChooseDevices(model))
                    {
                        int result = DeviceScanner.Remove(device.InstanceId);
                        bool ok = result == 0 || result == DeviceScanner.ERROR_NOT_FOUND;
                        failed |= !ok;
                        App.Log(log, ok ? "REMOVED" : "FAILED", device.Source.ClassName, device.Name, device.InstanceId, ok ? "" : App.ErrorCode(result));
                    }
                    if (RemoveDrivers)
                    {
                        // 남은 장치가 쓰지 않는 드라이버만 (방금 지운 장치까지 반영해 다시 검사)
                        foreach (OemPackage package in DeviceScanner.Scan(null, false).Candidates.Where(p => p.GhostUsers.Count == 0))
                        {
                            bool saved = !(Backup || model.Backup) || DriverBackup.Save(package.InfName, package.OriginalInf, package.Version);
                            int result = saved ? DeviceScanner.DeleteDriverPackage(package.InfName) : -1;
                            failed |= result != 0;
                            App.Log(log, result == 0 ? "DRIVER_DELETED" : saved ? "DRIVER_FAILED" : "BACKUP_FAILED", "", package.Provider ?? "",
                                    package.InfName, result == 0 ? "" : App.ErrorCode(result));
                        }
                    }
                }
                return failed ? 1 : 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.Message);
                return 4;
            }
        }
    }
}
