// 장치 종류(클래스)마다 화면에 보여줄 한글 이름과 아이콘을 정해 두는 표입니다.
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

        static readonly Dictionary<string, string[]> map = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            //  클래스               한글 이름                 아이콘
            { "AudioEndpoint",      new[] { "오디오 입출력",          "" } },
            { "AudioProcessingObject", new[] { "오디오 효과",         "" } },
            { "MEDIA",              new[] { "사운드·비디오 컨트롤러", "" } },
            { "MidiEndpoint",       new[] { "MIDI",                   "" } },
            { "Bluetooth",          new[] { "블루투스",               "" } },
            { "CDROM",              new[] { "CD/DVD 드라이브",        "" } },
            { "Camera",             new[] { "카메라",                 "" } },
            { "Image",              new[] { "이미징 장치",            "" } },
            { "Computer",           new[] { "컴퓨터",                 "" } },
            { "DigitalMediaDevices",new[] { "디지털 미디어 장치",     "" } },
            { "DiskDrive",          new[] { "디스크 드라이브",        "" } },
            { "Display",            new[] { "디스플레이 어댑터",      "" } },
            { "Firmware",           new[] { "펌웨어",                 "" } },
            { "HDC",                new[] { "저장소 컨트롤러",        "" } },
            { "SCSIAdapter",        new[] { "저장소 컨트롤러",        "" } },
            { "HIDClass",           new[] { "휴먼 인터페이스 장치",   "" } },
            { "Keyboard",           new[] { "키보드",                 "" } },
            { "Mouse",              new[] { "마우스",                 "" } },
            { "Monitor",            new[] { "모니터",                 "" } },
            { "Net",                new[] { "네트워크 어댑터",        "" } },
            { "Ports",              new[] { "포트 (COM/LPT)",         "" } },
            { "Printer",            new[] { "프린터",                 "" } },
            { "PrintQueue",         new[] { "인쇄 대기열",            "" } },
            { "Processor",          new[] { "프로세서",               "" } },
            { "SoftwareComponent",  new[] { "소프트웨어 구성 요소",   "" } },
            { "SoftwareDevice",     new[] { "소프트웨어 장치",        "" } },
            { "System",             new[] { "시스템 장치",            "" } },
            { "USB",                new[] { "USB 컨트롤러",           "" } },
            { "USBDevice",          new[] { "USB 장치",               "" } },
            { "Volume",             new[] { "볼륨",                   "" } },
            { "VolumeSnapshot",     new[] { "볼륨 섀도 복사본",       "" } },
            { "WPD",                new[] { "휴대용 장치",            "" } },
            { "Biometric",          new[] { "생체 인식",              "" } },
            { "SmartCardReader",    new[] { "스마트 카드 판독기",     "" } },
        };

        // ── 조회 ─────────────────────────────────────────

        public static string DisplayName(string cls)
        {
            if (string.IsNullOrEmpty(cls))
            {
                return "기타";
            }
            string[] entry;
            return map.TryGetValue(cls, out entry) ? entry[0] : cls;
        }

        public static string Glyph(string cls)
        {
            if (string.IsNullOrEmpty(cls))
            {
                return DefaultGlyph;
            }
            string[] entry;
            return map.TryGetValue(cls, out entry) ? entry[1] : DefaultGlyph;
        }
    }
}
