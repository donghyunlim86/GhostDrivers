// 설정의 '시작 메뉴에 추가': 시작 메뉴에 이 앱의 바로 가기를 넣고 뺍니다.
using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace GhostDrivers
{
    static class StartMenu
    {
        // 모든 사용자의 시작 메뉴. 관리자 계정을 따로 쓰는 PC 에서도 지금 사용자에게 보임. (테스트는 다른 폴더로 바꿈)
        internal static string Folder = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);

        static string ShortcutPath { get { return Path.Combine(Folder, "Ghost Drivers.lnk"); } }
        static string AppPath { get { return Assembly.GetExecutingAssembly().Location; } }

        // 앱을 다른 폴더로 옮겼으면 예전 바로 가기는 없는 것으로 침
        public static bool IsAdded
        {
            get
            {
                try
                {
                    return File.Exists(ShortcutPath) && AppPath.Equals(ReadTarget(), StringComparison.OrdinalIgnoreCase);
                }
                catch
                {
                    return false;
                }
            }
        }

        public static void Add()
        {
            IShellLink link = (IShellLink)new ShellLink();
            link.SetPath(AppPath);
            link.SetWorkingDirectory(Path.GetDirectoryName(AppPath));
            ((IPersistFile)link).Save(ShortcutPath, true);
        }

        public static void Remove()
        {
            File.Delete(ShortcutPath);
        }

        static string ReadTarget()
        {
            IShellLink link = (IShellLink)new ShellLink();
            ((IPersistFile)link).Load(ShortcutPath, 0);
            StringBuilder target = new StringBuilder(1024);
            link.GetPath(target, target.Capacity, IntPtr.Zero, 0);
            return target.ToString();
        }

        // ── Windows 의 바로 가기 만들기 ──────────────────
        // 함수 순서가 Windows 와의 약속이라 안 쓰는 것도 자리를 비워 둘 수 없음

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        class ShellLink { }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLink
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int size, IntPtr findData, uint flags);
            void GetIDList(out IntPtr list);
            void SetIDList(IntPtr list);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int size);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int size);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string path);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int size);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetHotkey(out short key);
            void SetHotkey(short key);
            void GetShowCmd(out int command);
            void SetShowCmd(int command);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int size, out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
            void Resolve(IntPtr window, uint flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
        }
    }
}
