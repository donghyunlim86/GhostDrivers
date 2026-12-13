// 장치 번호 정리: 예전 장치가 남아 있으면 Windows 는 같은 이름의 새 장치에 " #2" 같은 번호를 붙입니다.
// 번호가 붙은 연결된 장치를 찾고, 고른 장치를 다시 설치해서 번호를 앞으로 당깁니다.
//  1) 같은 이름의 유령 장치를 지움 (App.cs 가 장치 제거와 같은 방법으로)
//  2) 연결된 장치를 장치 관리자의 '디바이스 제거'처럼 지우고 (드라이버는 남김)
//  3) '하드웨어 변경 사항 검색'을 해서 Windows 가 다시 설치하게 함 → 비어 있는 가장 낮은 번호를 받음
// 번호 규칙: 첫 장치는 번호 없음, 다음부터 #2, #3 … (같은 종류(클래스) 안에서, 유령 장치 포함)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;
using System.Threading;

namespace GhostDrivers
{
    class NumberedDevice
    {
        public string InstanceId;
        public string ClassName;
        public string Name;              // 지금 이름, 예: Realtek PCIe GbE Family Controller #2
        public string BaseName;          // 번호 뺀 이름
        public int Number;               // 지금 번호 (번호 없음 = 1)
        public int NewNumber;            // 다시 설치하면 받을 번호
        public List<string> GhostIds = new List<string>();   // 같은 이름의 유령 장치
        public bool Blocked;             // Windows 실행에 꼭 필요한 장치: 다시 설치하지 않음
        public string ConnectionName;    // 네트워크 어댑터면 연결 이름, 예: 이더넷 2
        public bool NeedsRestart;        // 다시 검색으로는 안 돌아오고 재부팅하면 돌아옴 (Wi-Fi Direct 가상 어댑터 등)

        public string NewName { get { return Renumber.NameWithNumber(BaseName, NewNumber); } }
        public string NewConnectionName { get { return Renumber.ConnectionBase(ConnectionName); } }
    }

    static class Renumber
    {
        // 다시 설치하면 Windows 가 멈추거나 부팅이 안 될 수 있는 종류
        static readonly string[] BlockedClasses =
        {
            "DiskDrive", "HDC", "SCSIAdapter", "Volume", "VolumeSnapshot",
            "Processor", "Computer", "System", "Firmware", "Battery"
        };

        static readonly Regex Suffix = new Regex(@"^(.*\S) #(\d+)$");

        public static string NameWithNumber(string baseName, int number)
        {
            return number <= 1 ? baseName : baseName + " #" + number;
        }

        // "이더넷 2" → "이더넷", "Wi-Fi 3" → "Wi-Fi"
        public static string ConnectionBase(string name)
        {
            if (name == null) return null;
            Match match = Regex.Match(name, @"^(.*\S) \d+$");
            return match.Success ? match.Groups[1].Value : name;
        }

        // 하드웨어 다시 검색으로 되살아나는 장치인지. 소프트웨어가 만드는 장치(ROOT·SWD·SW, {GUID} 버스)는 아님
        public static bool ComesBackOnRescan(string instanceId)
        {
            string enumerator = Enumerator(instanceId);
            return enumerator.Length > 0 && !(enumerator.StartsWith("{")
                || enumerator.Equals("ROOT", StringComparison.OrdinalIgnoreCase)
                || enumerator.Equals("SWD", StringComparison.OrdinalIgnoreCase)
                || enumerator.Equals("SW", StringComparison.OrdinalIgnoreCase));
        }

        // {GUID} 버스의 장치(Wi-Fi Direct 가상 어댑터 등)는 그 장치를 만드는 서비스가 재부팅 때 낮은 번호로 다시 만듦.
        // ROOT·SWD·SW 장치는 재부팅해도 돌아온다는 보장이 없어서 번호 정리에서 뺌
        public static bool ComesBackAfterRestart(string instanceId)
        {
            return Enumerator(instanceId).StartsWith("{");
        }

        static string Enumerator(string instanceId)
        {
            return string.IsNullOrEmpty(instanceId) ? "" : instanceId.Split('\\')[0];
        }

        public static bool IsBlocked(string className)
        {
            return BlockedClasses.Any(c => c.Equals(className, StringComparison.OrdinalIgnoreCase));
        }

        // ── 찾기 ─────────────────────────────────────────

        class Named
        {
            public string InstanceId, ClassName, Name, BaseName;
            public int Number;
            public bool MatchesDescription;   // 번호 뺀 이름이 장치 설명과 같음 (Windows 가 붙인 번호가 확실함)
        }

        public static List<NumberedDevice> Find(List<GhostDevice> ghosts, ScanReporter reporter)
        {
            List<Named> present = ReadPresentNames(reporter);
            List<NumberedDevice> result = new List<NumberedDevice>();

            foreach (Named device in present.Where(d => d.Number > 1 && (ComesBackOnRescan(d.InstanceId) || ComesBackAfterRestart(d.InstanceId))))
            {
                // 장치 설명이 이름과 다르면(Windows 표시 언어를 바꾼 뒤 등) 같은 이름의 다른 장치가 있을 때만 Windows 가 붙인 번호로 봄
                if (!device.MatchesDescription && !HasSameName(device, present, ghosts)) continue;
                AddCandidate(device, present, ghosts, result);
            }
            return result.OrderBy(x => x.Blocked).ThenBy(x => x.Name).ToList();
        }

        static bool HasSameName(Named device, List<Named> present, List<GhostDevice> ghosts)
        {
            return present.Any(d => d != device && SameName(d.ClassName, d.BaseName, device))
                || ghosts.Any(g => SameName(g.ClassName, BaseOf(g.Name), device));
        }

        static string BaseOf(string name)
        {
            Match match = Suffix.Match(name ?? "");
            return match.Success ? match.Groups[1].Value : name;
        }

        static void AddCandidate(Named device, List<Named> present, List<GhostDevice> ghosts, List<NumberedDevice> result)
        {
            // 같은 종류·같은 이름의 다른 연결된 장치가 쓰는 번호
            HashSet<int> taken = new HashSet<int>(present
                .Where(d => d != device && SameName(d.ClassName, d.BaseName, device))
                .Select(d => d.Number));
            int newNumber = 1;
            while (taken.Contains(newNumber)) newNumber++;
            if (newNumber >= device.Number) return;   // 당길 수 없음

            NumberedDevice item = new NumberedDevice();
            item.InstanceId = device.InstanceId;
            item.ClassName = device.ClassName;
            item.Name = device.Name;
            item.BaseName = device.BaseName;
            item.Number = device.Number;
            item.NewNumber = newNumber;
            item.Blocked = IsBlocked(device.ClassName);
            item.NeedsRestart = !ComesBackOnRescan(device.InstanceId);
            foreach (GhostDevice ghost in ghosts)
                if (SameName(ghost.ClassName, BaseOf(ghost.Name), device)) item.GhostIds.Add(ghost.InstanceId);
            if (device.ClassName.Equals("Net", StringComparison.OrdinalIgnoreCase))
                item.ConnectionName = ReadConnectionName(device.InstanceId);
            result.Add(item);
        }

        static bool SameName(string className, string baseName, Named device)
        {
            return string.Equals(className, device.ClassName, StringComparison.OrdinalIgnoreCase)
                && string.Equals(baseName, device.BaseName, StringComparison.OrdinalIgnoreCase);
        }

        // 연결된 장치의 이름과 번호. Windows 가 붙인 번호만 셈:
        // 표시 이름 = 장치 설명 + " #N" 일 때만 (드라이버가 처음부터 "#1" 을 넣은 이름은 번호가 아님)
        static List<Named> ReadPresentNames(ScanReporter reporter)
        {
            List<Named> list = new List<Named>();
            IntPtr deviceSet = Native.SetupDiGetClassDevs(IntPtr.Zero, null, IntPtr.Zero,
                Native.DIGCF_ALLCLASSES | Native.DIGCF_PRESENT);
            if (deviceSet == Native.INVALID_HANDLE_VALUE) return list;
            try
            {
                Native.SP_DEVINFO_DATA device = Native.NewData();
                int total = 0;
                while (Native.SetupDiEnumDeviceInfo(deviceSet, (uint)total, ref device)) total++;
                for (uint index = 0; Native.SetupDiEnumDeviceInfo(deviceSet, index, ref device); index++)
                {
                    string description = DeviceScanner.GetProperty(deviceSet, ref device, Native.SPDRP_DEVICEDESC);
                    if (description == null) continue;
                    string friendly = DeviceScanner.GetProperty(deviceSet, ref device, Native.SPDRP_FRIENDLYNAME) ?? description;

                    Named named = new Named();
                    named.ClassName = DeviceScanner.GetProperty(deviceSet, ref device, Native.SPDRP_CLASS) ?? "";
                    named.Name = friendly;
                    named.BaseName = friendly;
                    named.Number = 1;
                    reporter.Report(ScanProgress.Renumber, (int)index, total, 0, () => friendly);
                    Match match = Suffix.Match(friendly);
                    if (match.Success)
                    {
                        named.BaseName = match.Groups[1].Value;
                        named.Number = int.Parse(match.Groups[2].Value);
                        named.MatchesDescription = named.BaseName.Equals(description, StringComparison.OrdinalIgnoreCase);
                    }
                    // 번호 후보가 아니면 InstanceId 는 필요 없음 (읽기 비용 절약)
                    named.InstanceId = named.Number > 1 ? DeviceScanner.GetInstanceId(deviceSet, ref device) : null;
                    list.Add(named);
                }
            }
            finally
            {
                Native.SetupDiDestroyDeviceInfoList(deviceSet);
            }
            return list;
        }

        // ── 네트워크 연결 이름 ────────────────────────────

        public static string ReadConnectionName(string instanceId)
        {
            try
            {
                using (ManagementObject adapter = FindAdapter(instanceId))
                {
                    return adapter == null ? null : adapter["NetConnectionID"] as string;
                }
            }
            catch
            {
                return null;
            }
        }

        // 연결 이름을 바꿈. 성공하면 null, 실패하면 이유.
        public static string RenameConnection(string instanceId, string newName)
        {
            try
            {
                using (ManagementObject adapter = FindAdapter(instanceId))
                {
                    if (adapter == null) return Loc.T("ErrNotFound");
                    if (newName.Equals(adapter["NetConnectionID"] as string, StringComparison.OrdinalIgnoreCase)) return null;
                    adapter["NetConnectionID"] = newName;
                    adapter.Put();
                    return null;
                }
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        static ManagementObject FindAdapter(string instanceId)
        {
            string id = instanceId.Replace("\\", "\\\\").Replace("'", "\\'");
            using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                "SELECT * FROM Win32_NetworkAdapter WHERE PNPDeviceID = '" + id + "'"))
            {
                foreach (ManagementObject adapter in searcher.Get())
                    return adapter;
            }
            return null;
        }

        // ── 다시 설치 ────────────────────────────────────

        public const int ERROR_NOT_BACK = -3;      // 다시 검색했는데 장치가 돌아오지 않음

        // 연결된 장치를 지우고 하드웨어를 다시 검색해 새로 설치되게 함.
        // 성공하면 0 과 새 이름, 실패하면 오류 코드.
        public static int Reinstall(string instanceId, out string newName)
        {
            newName = null;
            int removed = RemovePresent(instanceId);
            if (removed != 0) return removed;

            uint root;
            if (Native.CM_Locate_DevNode(out root, null, Native.CM_LOCATE_DEVNODE_NORMAL) == 0)
                Native.CM_Reenumerate_DevNode(root, Native.CM_REENUMERATE_SYNCHRONOUS | Native.CM_REENUMERATE_RETRY_INSTALLATION);

            // 드라이버 설치는 조금 늦게 끝나므로, 장치가 시작될 때까지 기다림
            Stopwatch clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < 30000)
            {
                if (TryReadStarted(instanceId, out newName)) return 0;
                Thread.Sleep(500);
            }
            return ERROR_NOT_BACK;
        }

        // 재부팅하면 돌아오는 장치: 지우기만 하고 기다리지 않음
        public static int RemoveForRestart(string instanceId)
        {
            return RemovePresent(instanceId);
        }

        static int RemovePresent(string instanceId)
        {
            IntPtr deviceSet = Native.SetupDiCreateDeviceInfoList(IntPtr.Zero, IntPtr.Zero);
            if (deviceSet == Native.INVALID_HANDLE_VALUE) return System.Runtime.InteropServices.Marshal.GetLastWin32Error();
            try
            {
                Native.SP_DEVINFO_DATA device = Native.NewData();
                if (!Native.SetupDiOpenDeviceInfo(deviceSet, instanceId, IntPtr.Zero, 0, ref device))
                    return DeviceScanner.ERROR_NOT_FOUND;
                if (Native.SetupDiCallClassInstaller(Native.DIF_REMOVE, deviceSet, ref device)) return 0;
                return System.Runtime.InteropServices.Marshal.GetLastWin32Error();
            }
            finally
            {
                Native.SetupDiDestroyDeviceInfoList(deviceSet);
            }
        }

        static bool TryReadStarted(string instanceId, out string name)
        {
            name = null;
            IntPtr deviceSet = Native.SetupDiCreateDeviceInfoList(IntPtr.Zero, IntPtr.Zero);
            if (deviceSet == Native.INVALID_HANDLE_VALUE) return false;
            try
            {
                Native.SP_DEVINFO_DATA device = Native.NewData();
                if (!Native.SetupDiOpenDeviceInfo(deviceSet, instanceId, IntPtr.Zero, 0, ref device)) return false;
                uint status, problem;
                if (Native.CM_Get_DevNode_Status(out status, out problem, device.DevInst, 0) != 0) return false;
                if ((status & Native.DN_STARTED) == 0) return false;
                name = DeviceScanner.GetProperty(deviceSet, ref device, Native.SPDRP_FRIENDLYNAME)
                    ?? DeviceScanner.GetProperty(deviceSet, ref device, Native.SPDRP_DEVICEDESC);
                return name != null;
            }
            finally
            {
                Native.SetupDiDestroyDeviceInfoList(deviceSet);
            }
        }
    }
}
