// 장치 종류(클래스)마다 화면에 보여줄 아이콘을 정해 두는 표입니다. 이름은 언어 파일(Strings.*.xaml)의 "Class.<클래스>" 항목.
// 자유롭게 추가/수정하세요. 표에 없는 클래스는 영문 이름 그대로, 기본 아이콘으로 표시됩니다.
// 아이콘은 Segoe Fluent Icons 글리프 코드입니다. (https://learn.microsoft.com/windows/apps/design/style/segoe-fluent-icons-font)
using System;
using System.Collections.Generic;

namespace GhostDrivers
{
    static class ClassCatalog
    {
        const string DefaultGlyph = ""; // Devices

        // ── 클래스 표 ────────────────────────────────────

        static readonly Dictionary<string, string> glyphs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "AudioEndpoint",          "" },
            { "AudioProcessingObject",  "" },
            { "MEDIA",                  "" },
            { "MidiEndpoint",           "" },
            { "Bluetooth",              "" },
            { "CDROM",                  "" },
            { "Camera",                 "" },
            { "Image",                  "" },
            { "Computer",               "" },
            { "DigitalMediaDevices",    "" },
            { "DiskDrive",              "" },
            { "Display",                "" },
            { "Firmware",               "" },
            { "HDC",                    "" },
            { "SCSIAdapter",            "" },
            { "HIDClass",               "" },
            { "Keyboard",               "" },
            { "Mouse",                  "" },
            { "Monitor",                "" },
            { "Net",                    "" },
            { "Ports",                  "" },
            { "Printer",                "" },
            { "PrintQueue",             "" },
            { "Processor",              "" },
            { "SoftwareComponent",      "" },
            { "SoftwareDevice",         "" },
            { "System",                 "" },
            { "USB",                    "" },
            { "USBDevice",              "" },
            { "Volume",                 "" },
            { "VolumeSnapshot",         "" },
            { "WPD",                    "" },
            { "Biometric",              "" },
            { "SmartCardReader",        "" },
        };

        public static IEnumerable<string> Classes { get { return glyphs.Keys; } }

        // ── 조회 ─────────────────────────────────────────

        // 이름은 언어 파일의 "Class.<클래스>" 항목. 없으면 Windows 클래스 이름 그대로.
        public static string DisplayName(string cls)
        {
            if (string.IsNullOrEmpty(cls)) return Loc.T("ClassOther");
            string key = "Class." + cls;
            return Loc.Has(key) ? Loc.T(key) : cls;
        }

        public static string Glyph(string cls)
        {
            string glyph;
            if (string.IsNullOrEmpty(cls) || !glyphs.TryGetValue(cls, out glyph)) return DefaultGlyph;
            return glyph;
        }
    }
}
