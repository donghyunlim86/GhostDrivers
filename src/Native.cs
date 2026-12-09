// Windows 의 장치 관리 기능(SetupAPI, CfgMgr32)을 C# 에서 부르기 위한 선언 모음입니다.
// 운영체제와 약속된 모양 그대로여야 하므로, 보통은 고칠 일이 없는 파일입니다.
using System;
using System.Runtime.InteropServices;
using System.Text;

namespace GhostDrivers
{
    static class Native
    {
        // ── 상수 ─────────────────────────────────────────

        public static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);

        // 장치 목록을 가져올 때의 범위
        public const int DIGCF_PRESENT = 0x2;
        public const int DIGCF_ALLCLASSES = 0x4;

        // 장치 속성 (SetupDiGetDeviceRegistryProperty)
        public const uint SPDRP_DEVICEDESC = 0x0;
        public const uint SPDRP_CLASS = 0x7;
        public const uint SPDRP_FRIENDLYNAME = 0xC;

        // 장치 제거
        public const uint DIF_REMOVE = 0x5;

        // 장치 상태 조회 결과: 연결되지 않은 장치
        public const int CR_NO_SUCH_DEVINST = 0xD;

        // 드라이버 레지스트리 키 열기
        public const uint DICS_FLAG_GLOBAL = 0x1;
        public const uint DIREG_DRV = 0x2;
        public const int KEY_READ = 0x20019;

        // ── 구조체 ───────────────────────────────────────

        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVINFO_DATA
        {
            public uint cbSize;
            public Guid ClassGuid;
            public uint DevInst;
            public IntPtr Reserved;
        }

        // cbSize 를 채워 둔 빈 SP_DEVINFO_DATA. Windows 가 크기로 버전을 확인하므로 꼭 필요합니다.
        public static SP_DEVINFO_DATA NewData()
        {
            SP_DEVINFO_DATA data = new SP_DEVINFO_DATA();
            data.cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVINFO_DATA));
            return data;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct DEVPROPKEY
        {
            public Guid fmtid;
            public uint pid;
        }

        // 장치에 붙은 확장 드라이버(Extension INF) 목록. 기본 드라이버(InfPath)와 별도로 기록됨.
        public static readonly DEVPROPKEY DEVPKEY_Device_DriverExtensionInfs =
            new DEVPROPKEY { fmtid = new Guid("A8B865DD-2E3D-4094-AD97-E593A70C75D6"), pid = 20 };

        // 장치를 마지막으로 연결한 때 · 뺀 때
        public static readonly DEVPROPKEY DEVPKEY_Device_LastArrivalDate =
            new DEVPROPKEY { fmtid = new Guid("83DA6326-97A6-4088-9453-A1923F573B29"), pid = 102 };
        public static readonly DEVPROPKEY DEVPKEY_Device_LastRemovalDate =
            new DEVPROPKEY { fmtid = new Guid("83DA6326-97A6-4088-9453-A1923F573B29"), pid = 103 };

        // ── 장치 목록 ────────────────────────────────────

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "SetupDiGetClassDevsW")]
        public static extern IntPtr SetupDiGetClassDevs(IntPtr classGuid, string enumerator, IntPtr hwndParent, int flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern IntPtr SetupDiCreateDeviceInfoList(IntPtr classGuid, IntPtr hwndParent);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "SetupDiOpenDeviceInfoW")]
        public static extern bool SetupDiOpenDeviceInfo(IntPtr set, string instanceId, IntPtr hwndParent, uint flags,
            ref SP_DEVINFO_DATA data);

        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint index, ref SP_DEVINFO_DATA data);

        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        // ── 장치 정보 읽기 ───────────────────────────────

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "SetupDiGetDevicePropertyW")]
        public static extern bool SetupDiGetDeviceProperty(IntPtr set, ref SP_DEVINFO_DATA data, ref DEVPROPKEY key,
            out uint propType, byte[] buffer, uint bufferSize, out uint requiredSize, uint flags);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "SetupDiGetDeviceRegistryPropertyW")]
        public static extern bool SetupDiGetDeviceRegistryProperty(IntPtr set, ref SP_DEVINFO_DATA data, uint property,
            out uint regType, byte[] buffer, uint bufferSize, out uint requiredSize);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "SetupDiGetDeviceInstanceIdW")]
        public static extern bool SetupDiGetDeviceInstanceId(IntPtr set, ref SP_DEVINFO_DATA data,
            StringBuilder id, int size, out int required);

        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern IntPtr SetupDiOpenDevRegKey(IntPtr set, ref SP_DEVINFO_DATA data,
            uint scope, uint hwProfile, uint keyType, int samDesired);

        [DllImport("cfgmgr32.dll")]
        public static extern int CM_Get_DevNode_Status(out uint status, out uint problem, uint devInst, uint flags);

        // ── 장치 제거 ────────────────────────────────────

        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiCallClassInstaller(uint installFunction, IntPtr set, ref SP_DEVINFO_DATA data);

        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiRemoveDevice(IntPtr set, ref SP_DEVINFO_DATA data);

        // ── 하드웨어 다시 검색 (장치 관리자의 '하드웨어 변경 사항 검색') ──

        public const uint CM_LOCATE_DEVNODE_NORMAL = 0x0;
        public const uint CM_REENUMERATE_SYNCHRONOUS = 0x1;
        public const uint CM_REENUMERATE_RETRY_INSTALLATION = 0x2;
        public const uint DN_STARTED = 0x8;

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, EntryPoint = "CM_Locate_DevNodeW")]
        public static extern int CM_Locate_DevNode(out uint devInst, string deviceId, uint flags);

        [DllImport("cfgmgr32.dll")]
        public static extern int CM_Reenumerate_DevNode(uint devInst, uint flags);

        // ── 드라이버 저장소 ──────────────────────────────

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "SetupUninstallOEMInfW")]
        public static extern bool SetupUninstallOEMInf(string infFileName, uint flags, IntPtr reserved);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "SetupGetInfDriverStoreLocationW")]
        public static extern bool SetupGetInfDriverStoreLocation(string fileName, IntPtr altPlatformInfo, string localeName,
            StringBuilder returnBuffer, int returnBufferSize, out int requiredSize);
    }
}
