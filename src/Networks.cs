// 번호 정리 탭의 '네트워크 이름': "네트워크 2"처럼 번호가 붙은 유선 네트워크 이름을 정리합니다.
//  - 지금 연결된 네트워크: 이름만 바꿈 (Windows 의 Network List Manager). 기록은 절대 지우지 않음.
//  - 연결이 끊긴 예전 네트워크: 레지스트리의 기록을 지움 (지우기 전에 .reg 파일로 백업).
// Wi-Fi 이름은 공유기 이름 그대로라 "집 2"가 진짜 이름일 수 있어 건드리지 않음. 회사 도메인 네트워크도 제외.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace GhostDrivers
{
    class NetworkName
    {
        public Guid Id;
        public string Name;
        public string NewName;        // 바꿀 이름. null 이면 지울 예전 기록
        public bool IsConnected;
        public DateTime? LastSeen;
        public List<Guid> Blockers = new List<Guid>();   // 바꿀 이름을 차지하고 있는 예전 기록 (함께 지움)
    }

    static class Networks
    {
        const string ListKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\NetworkList";
        const int WiredNameType = 6;
        static readonly Regex Numbered = new Regex(@"^(.*\S) {1,2}(\d+)$");

        // ── 찾기 ─────────────────────────────────────────

        public static List<NetworkName> Find()
        {
            try
            {
                return Choose(ReadWired());
            }
            catch
            {
                // 읽을 수 없으면 (권한 등) 이 묶음만 비움
                return new List<NetworkName>();
            }
        }

        // 유선 네트워크 기록들 중 정리할 것을 고름
        public static List<NetworkName> Choose(List<NetworkName> wired)
        {
            List<NetworkName> result = new List<NetworkName>();
            // 번호만 다른 것끼리 묶음: 네트워크, 네트워크 2, 네트워크 3 …
            foreach (var family in wired.GroupBy(n => BaseName(n.Name), StringComparer.OrdinalIgnoreCase))
            {
                if (!family.Any(n => Number(n.Name) > 1)) continue;

                HashSet<string> taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (NetworkName connected in family.Where(n => n.IsConnected).OrderBy(n => Number(n.Name)))
                {
                    int number = 1;
                    while (taken.Contains(WithNumber(family.Key, number))) number++;
                    if (number >= Number(connected.Name))
                    {
                        taken.Add(connected.Name);
                        continue;   // 당길 수 없음
                    }
                    connected.NewName = WithNumber(family.Key, number);
                    taken.Add(connected.NewName);
                    connected.Blockers = family.Where(n => !n.IsConnected && Same(n.Name, connected.NewName)).Select(n => n.Id).ToList();
                    result.Add(connected);
                }
                result.AddRange(family.Where(n => !n.IsConnected));
            }
            return result.OrderBy(n => !n.IsConnected).ThenBy(n => n.Name).ToList();
        }

        static List<NetworkName> ReadWired()
        {
            HashSet<Guid> connected = new HashSet<Guid>(ConnectedNetworks().Select(n => n.GetNetworkId()));
            List<NetworkName> list = new List<NetworkName>();
            using (RegistryKey machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (RegistryKey profiles = machine.OpenSubKey(ListKey + @"\Profiles"))
            {
                if (profiles == null) return list;
                foreach (string id in profiles.GetSubKeyNames())
                    using (RegistryKey profile = profiles.OpenSubKey(id))
                    {
                        Guid guid;
                        string name = profile.GetValue("ProfileName") as string;
                        if (!Guid.TryParse(id, out guid) || string.IsNullOrEmpty(name)) continue;
                        if (ToInt(profile.GetValue("NameType")) != WiredNameType || ToInt(profile.GetValue("Managed")) == 1) continue;

                        NetworkName network = new NetworkName();
                        network.Id = guid;
                        network.Name = name;
                        network.IsConnected = connected.Contains(guid);
                        network.LastSeen = ParseDate(profile.GetValue("DateLastConnected") as byte[]);
                        list.Add(network);
                    }
            }
            return list;
        }

        static int ToInt(object value)
        {
            return value is int ? (int)value : 0;
        }

        // Windows 의 SYSTEMTIME (년, 월, 요일, 일, 시, 분, 초, ms: 각 2바이트)
        static DateTime? ParseDate(byte[] data)
        {
            if (data == null || data.Length < 16) return null;
            try
            {
                return new DateTime(BitConverter.ToUInt16(data, 0), BitConverter.ToUInt16(data, 2), BitConverter.ToUInt16(data, 6));
            }
            catch
            {
                return null;
            }
        }

        static string BaseName(string name)
        {
            Match match = Numbered.Match(name);
            return match.Success ? match.Groups[1].Value : name;
        }

        static int Number(string name)
        {
            Match match = Numbered.Match(name);
            int number;
            return match.Success && int.TryParse(match.Groups[2].Value, out number) ? number : 1;
        }

        static string WithNumber(string baseName, int number)
        {
            return number <= 1 ? baseName : baseName + " " + number;
        }

        static bool Same(string a, string b)
        {
            return a.Equals(b, StringComparison.OrdinalIgnoreCase);
        }

        // ── 바꾸기 · 지우기 (성공하면 null, 실패하면 이유) ──

        public static string Rename(Guid id, string newName)
        {
            try
            {
                INetwork network = ConnectedNetworks().FirstOrDefault(n => n.GetNetworkId() == id);
                if (network == null) return Loc.T("ErrNotFound");
                network.SetName(newName);
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        public static string Delete(Guid id)
        {
            try
            {
                // 검사한 뒤에 다시 연결됐으면 건드리지 않음
                if (ConnectedNetworks().Any(n => n.GetNetworkId() == id)) return Loc.T("ErrNowPresent");

                using (RegistryKey machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                {
                    // 어떤 공유기인지 알아보는 정보 → 이름 기록 순으로 지움
                    foreach (string kind in new[] { "Unmanaged", "Managed" })
                        using (RegistryKey signatures = machine.OpenSubKey(ListKey + @"\Signatures\" + kind, true))
                        {
                            if (signatures == null) continue;
                            foreach (string name in signatures.GetSubKeyNames())
                            {
                                bool matches;
                                using (RegistryKey signature = signatures.OpenSubKey(name))
                                {
                                    Guid owner;
                                    matches = Guid.TryParse(signature.GetValue("ProfileGuid") as string, out owner) && owner == id;
                                }
                                if (matches) signatures.DeleteSubKeyTree(name);
                            }
                        }
                    using (RegistryKey profiles = machine.OpenSubKey(ListKey + @"\Profiles", true))
                        profiles.DeleteSubKeyTree(id.ToString("B"), false);
                }
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        // 네트워크 기록 전체를 .reg 파일로 저장. 두 번 누르면 되돌려짐.
        public static bool Backup()
        {
            try
            {
                string path = Path.Combine(DriverBackup.Root, "Networks_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".reg");
                Directory.CreateDirectory(DriverBackup.Root);
                return DriverBackup.Run("reg.exe", "export \"HKLM\\" + ListKey + "\" \"" + path + "\" /y /reg:64") == 0 && File.Exists(path);
            }
            catch
            {
                return false;
            }
        }

        // ── Windows 의 Network List Manager ──────────────

        static List<INetwork> ConnectedNetworks()
        {
            const int NLM_ENUM_NETWORK_CONNECTED = 1;
            INetworkListManager manager = (INetworkListManager)Activator.CreateInstance(
                Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B")));
            IEnumNetworks all = manager.GetNetworks(NLM_ENUM_NETWORK_CONNECTED);
            List<INetwork> list = new List<INetwork>();
            while (true)
            {
                INetwork network;
                uint fetched;
                if (all.Next(1, out network, out fetched) != 0 || fetched == 0) return list;
                list.Add(network);
            }
        }

        // 함수 순서가 Windows 와의 약속이라 안 쓰는 것도 자리를 비워 둘 수 없음

        [ComImport, Guid("DCB00000-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface INetworkListManager
        {
            IEnumNetworks GetNetworks(int flags);
        }

        [ComImport, Guid("DCB00003-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface IEnumNetworks
        {
            [return: MarshalAs(UnmanagedType.IUnknown)] object NewEnum();
            [PreserveSig] int Next(uint count, out INetwork network, out uint fetched);
        }

        [ComImport, Guid("DCB00002-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface INetwork
        {
            [return: MarshalAs(UnmanagedType.BStr)] string GetName();
            void SetName([MarshalAs(UnmanagedType.BStr)] string name);
            [return: MarshalAs(UnmanagedType.BStr)] string GetDescription();
            void SetDescription([MarshalAs(UnmanagedType.BStr)] string description);
            Guid GetNetworkId();
        }
    }
}
