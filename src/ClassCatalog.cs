// 장치 종류(클래스)마다 화면에 보여줄 이름(영어·한국어)과 아이콘을 정해 두는 표입니다.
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
            //  클래스                 English                          한국어                  아이콘
            { "AudioEndpoint",        new[] { "Audio inputs and outputs",     "오디오 입출력",              "" } },
            { "AudioProcessingObject",new[] { "Audio effects",                "오디오 효과",               "" } },
            { "MEDIA",                new[] { "Sound and video controllers",  "사운드·비디오 컨트롤러",         "" } },
            { "MidiEndpoint",         new[] { "MIDI",                         "MIDI",                 "" } },
            { "Bluetooth",            new[] { "Bluetooth",                    "블루투스",                 "" } },
            { "CDROM",                new[] { "CD/DVD drives",                "CD/DVD 드라이브",          "" } },
            { "Camera",               new[] { "Cameras",                      "카메라",                  "" } },
            { "Image",                new[] { "Imaging devices",              "이미징 장치",               "" } },
            { "Computer",             new[] { "Computer",                     "컴퓨터",                  "" } },
            { "DigitalMediaDevices",  new[] { "Digital media devices",        "디지털 미디어 장치",           "" } },
            { "DiskDrive",            new[] { "Disk drives",                  "디스크 드라이브",             "" } },
            { "Display",              new[] { "Display adapters",             "디스플레이 어댑터",            "" } },
            { "Firmware",             new[] { "Firmware",                     "펌웨어",                  "" } },
            { "HDC",                  new[] { "Storage controllers",          "저장소 컨트롤러",             "" } },
            { "SCSIAdapter",          new[] { "Storage controllers",          "저장소 컨트롤러",             "" } },
            { "HIDClass",             new[] { "Human interface devices",      "휴먼 인터페이스 장치",          "" } },
            { "Keyboard",             new[] { "Keyboards",                    "키보드",                  "" } },
            { "Mouse",                new[] { "Mice",                         "마우스",                  "" } },
            { "Monitor",              new[] { "Monitors",                     "모니터",                  "" } },
            { "Net",                  new[] { "Network adapters",             "네트워크 어댑터",             "" } },
            { "Ports",                new[] { "Ports (COM/LPT)",              "포트 (COM/LPT)",         "" } },
            { "Printer",              new[] { "Printers",                     "프린터",                  "" } },
            { "PrintQueue",           new[] { "Print queues",                 "인쇄 대기열",               "" } },
            { "Processor",            new[] { "Processors",                   "프로세서",                 "" } },
            { "SoftwareComponent",    new[] { "Software components",          "소프트웨어 구성 요소",          "" } },
            { "SoftwareDevice",       new[] { "Software devices",             "소프트웨어 장치",             "" } },
            { "System",               new[] { "System devices",               "시스템 장치",               "" } },
            { "USB",                  new[] { "USB controllers",              "USB 컨트롤러",             "" } },
            { "USBDevice",            new[] { "USB devices",                  "USB 장치",               "" } },
            { "Volume",               new[] { "Volumes",                      "볼륨",                   "" } },
            { "VolumeSnapshot",       new[] { "Volume shadow copies",         "볼륨 섀도 복사본",            "" } },
            { "WPD",                  new[] { "Portable devices",             "휴대용 장치",               "" } },
            { "Biometric",            new[] { "Biometric devices",            "생체 인식",                "" } },
            { "SmartCardReader",      new[] { "Smart card readers",           "스마트 카드 판독기",           "" } },
        };

        // ── 조회 ─────────────────────────────────────────

        public static string DisplayName(string cls)
        {
            if (string.IsNullOrEmpty(cls))
            {
                return Loc.T("ClassOther");
            }
            string[] entry;
            if (!map.TryGetValue(cls, out entry)) return cls;
            return Loc.Language == Loc.Korean ? entry[1] : entry[0];
        }

        public static string Glyph(string cls)
        {
            if (string.IsNullOrEmpty(cls))
            {
                return DefaultGlyph;
            }
            string[] entry;
            return map.TryGetValue(cls, out entry) ? entry[2] : DefaultGlyph;
        }
    }
}
