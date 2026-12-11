// 검사 결과를 텍스트 파일로 저장합니다 (포럼 등에 올리는 용도).
// PC 이름, 인스턴스 ID(일련번호가 들어 있을 수 있음), 네트워크 이름은 넣지 않습니다.
using System;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace GhostDrivers
{
    static class Report
    {
        public static void Save(MainModel model, string path)
        {
            File.WriteAllText(path, Build(model), new UTF8Encoding(true));
        }

        public static string Build(MainModel model)
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine("Ghost Drivers " + typeof(Report).Assembly.GetName().Version.ToString(3));
            text.AppendLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            text.AppendLine(WindowsVersion());
            text.AppendLine();
            text.AppendLine(Loc.T("LogResult", model.HomeNote));
            if (model.HomeFreeText != null) text.AppendLine(model.HomeFreeText);

            Section(text, "NavDevices", model.DeviceCount);
            foreach (GroupItem group in model.Groups)
            {
                Group(text, group.DisplayName);
                foreach (DeviceItem device in group.Devices)
                    Line(text, device.Name, device.DriverLabel, device.LastSeenText);
            }

            Section(text, "NavApps", model.AppCount);
            if (model.Apps.Count > 0) text.AppendLine();
            foreach (AppItem app in model.Apps)
                Line(text, app.Name, app.Detail, app.DriversText);

            Section(text, "NavDrivers", model.DriverCount);
            if (model.Drivers.Count > 0) text.AppendLine();
            foreach (DriverItem driver in model.Drivers)
                Line(text, driver.InfName, driver.OriginalLabel, driver.Detail, driver.SizeText);

            Section(text, "NavRenumber", model.RenumberCount);
            if (model.Renumbers.Count > 0) Group(text, Loc.T("SectionDeviceNames"));
            foreach (RenumberItem item in model.Renumbers)
                Line(text, item.Source.Blocked ? item.OldName : item.OldName + " → " + item.NewName);
            if (model.Networks.Count > 0) Group(text, Loc.T("SectionNetworks"));
            // 네트워크 이름은 개인 정보라 적지 않음
            foreach (NumberItem item in model.Networks)
                Line(text, Loc.T("SectionNetworks"), item.Note);

            Section(text, "NavTraces", model.TraceCount);
            bool filters = false, ports = false;
            foreach (NumberItem item in model.TraceItems)
            {
                if (item.Filter != null && !filters) { Group(text, Loc.T("SectionFilters")); filters = true; }
                if (item.Filter == null && !ports) { Group(text, Loc.T("SectionComPorts")); ports = true; }
                Line(text, item.OldName, item.Detail, item.Note);
            }
            return text.ToString();
        }

        // 아무것도 없는 탭은 적지 않음
        static void Section(StringBuilder text, string key, int count)
        {
            if (count > 0) RemovalLog.Title(text, Loc.T(key) + " " + count);
        }

        static void Group(StringBuilder text, string name)
        {
            text.AppendLine();
            text.AppendLine("[" + name + "]");
        }

        // 이름 한 줄, 나머지는 그 아래 한 줄
        static void Line(StringBuilder text, string name, params string[] parts)
        {
            text.AppendLine("  · " + name);
            string rest = string.Join("  ·  ", parts.Where(p => !string.IsNullOrEmpty(p)));
            if (rest.Length > 0) text.AppendLine("    " + rest);
        }

        static string WindowsVersion()
        {
            try
            {
                using (RegistryKey machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey key = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    int build;
                    int.TryParse(key.GetValue("CurrentBuild") as string, out build);
                    // Windows 11 도 레지스트리에는 "Windows 10"으로 적혀 있음
                    string product = (key.GetValue("ProductName") as string) ?? "Windows";
                    if (build >= 22000) product = product.Replace("Windows 10", "Windows 11");
                    return product + " " + key.GetValue("DisplayVersion") + " (" + build + "." + key.GetValue("UBR") + ")";
                }
            }
            catch
            {
                return "Windows";
            }
        }
    }
}
