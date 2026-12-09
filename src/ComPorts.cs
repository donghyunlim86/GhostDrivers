// 번호 정리 탭의 'COM 포트': 장치는 없는데 "사용 중"으로 예약만 남은 COM 번호를 찾아 풀어 줍니다.
// 예약을 풀면 다음에 꽂는 장치가 낮은 번호부터 다시 받습니다. Windows 의 공식 함수(msports.dll)를 씁니다.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace GhostDrivers
{
    static class ComPorts
    {
        // 예약은 있는데 그 번호를 쓰는 장치가 (유령 장치까지 통틀어) 하나도 없는 번호.
        // COM1, COM2 는 메인보드 몫으로 남겨 두는 번호라 제외.
        public static List<int> FindUnused()
        {
            try
            {
                HashSet<int> used = new HashSet<int>(UsedByDevices().Concat(OpenNow()));
                return Reserved().Where(n => n > 2 && !used.Contains(n)).ToList();
            }
            catch
            {
                // 확실하지 않으면 아무것도 권하지 않음
                return new List<int>();
            }
        }

        // 성공하면 null, 실패하면 이유. 검사한 뒤 쓰기 시작한 번호는 건너뜀.
        public static string Release(IEnumerable<int> numbers)
        {
            HashSet<int> stillUnused = new HashSet<int>(FindUnused());
            IntPtr database;
            int error = ComDBOpen(out database);
            if (error != 0) return Loc.T("ErrCode", error.ToString("X"));
            try
            {
                foreach (int number in numbers.Where(stillUnused.Contains))
                {
                    error = ComDBReleasePort(database, (uint)number);
                    if (error != 0) return Loc.T("ErrCode", error.ToString("X"));
                }
                return null;
            }
            finally
            {
                ComDBClose(database);
            }
        }

        // 예약 목록: 포트 하나가 1비트
        static List<int> Reserved()
        {
            List<int> list = new List<int>();
            using (RegistryKey key = Open(@"SYSTEM\CurrentControlSet\Control\COM Name Arbiter"))
            {
                byte[] bits = key == null ? null : key.GetValue("ComDB") as byte[];
                if (bits == null) return list;
                for (int i = 0; i < bits.Length * 8; i++)
                    if ((bits[i / 8] & (1 << (i % 8))) != 0) list.Add(i + 1);
            }
            return list;
        }

        // 등록된 모든 장치(연결 + 유령)의 COM 번호
        static IEnumerable<int> UsedByDevices()
        {
            List<int> list = new List<int>();
            using (RegistryKey root = Open(@"SYSTEM\CurrentControlSet\Enum"))
                foreach (string bus in root.GetSubKeyNames())
                    using (RegistryKey busKey = root.OpenSubKey(bus))
                        foreach (string id in busKey.GetSubKeyNames())
                            using (RegistryKey idKey = busKey.OpenSubKey(id))
                                foreach (string instance in idKey.GetSubKeyNames())
                                    using (RegistryKey parameters = idKey.OpenSubKey(instance + @"\Device Parameters"))
                                        AddNumber(list, parameters == null ? null : parameters.GetValue("PortName"));
            return list;
        }

        // 지금 열려 있는 포트 (장치 목록에 없는 가상 포트 포함)
        static IEnumerable<int> OpenNow()
        {
            List<int> list = new List<int>();
            using (RegistryKey key = Open(@"HARDWARE\DEVICEMAP\SERIALCOMM"))
                if (key != null)
                    foreach (string name in key.GetValueNames()) AddNumber(list, key.GetValue(name));
            return list;
        }

        static void AddNumber(List<int> list, object portName)
        {
            string text = portName as string;
            int number;
            if (text != null && text.StartsWith("COM", StringComparison.OrdinalIgnoreCase) && int.TryParse(text.Substring(3), out number))
                list.Add(number);
        }

        static RegistryKey Open(string path)
        {
            using (RegistryKey machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                return machine.OpenSubKey(path);
        }

        [DllImport("msports.dll")]
        static extern int ComDBOpen(out IntPtr database);

        [DllImport("msports.dll")]
        static extern int ComDBReleasePort(IntPtr database, uint number);

        [DllImport("msports.dll")]
        static extern int ComDBClose(IntPtr database);
    }
}
