// 제거 내역 로그: 실패한 것 먼저, 그다음 지운 것을 종류별로 묶어 앱 언어로 적음.
// 하나 지울 때마다 다시 저장하므로 도중에 멈춰도 그때까지의 기록이 남음. PC 이름은 넣지 않음.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace GhostDrivers
{
    class RemovalLog
    {
        class Entry
        {
            public string Section, Name, Detail, Error;
        }

        readonly DateTime started = DateTime.Now;
        readonly List<Entry> entries = new List<Entry>();
        readonly string path;

        public string Result;              // 다 끝난 뒤의 한 줄 요약
        public bool Saved { get; private set; }
        public string FileName { get { return Path.GetFileName(path); } }

        public RemovalLog(string folder)
        {
            path = Path.Combine(folder, "GhostDrivers_" + started.ToString("yyyyMMdd_HHmmss") + ".log");
        }

        // error: 실패한 까닭. 성공이면 null.
        public void Add(string section, string name, string detail, string error)
        {
            entries.Add(new Entry { Section = section, Name = name, Detail = detail, Error = error });
            Save();
        }

        public void Save()
        {
            if (entries.Count == 0) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, Build(), new UTF8Encoding(true));
                Saved = true;
            }
            catch
            {
                // 로그를 못 남겨도 제거 작업은 계속
            }
        }

        public string Build()
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine("Ghost Drivers " + typeof(RemovalLog).Assembly.GetName().Version.ToString(3));
            text.AppendLine(started.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture));
            if (Result != null)
            {
                text.AppendLine();
                text.AppendLine(Loc.T("LogResult", Result));
            }

            List<Entry> failed = entries.Where(e => e.Error != null).ToList(), done = entries.Where(e => e.Error == null).ToList();
            if (failed.Count > 0)
            {
                Title(text, Loc.T("LogFailed", failed.Count));
                text.AppendLine();
                foreach (Entry entry in failed) Write(text, "\u2715", entry);
            }
            if (done.Count > 0)
            {
                Title(text, Loc.T("LogDone", done.Count));
                foreach (var section in done.GroupBy(e => e.Section))
                {
                    text.AppendLine();
                    text.AppendLine("[" + section.Key + "]");
                    foreach (Entry entry in section) Write(text, "\u2713", entry);
                }
            }
            return text.ToString();
        }

        internal static void Title(StringBuilder text, string title)
        {
            text.AppendLine();
            text.AppendLine("━━ " + title + " " + new string('━', Math.Max(3, 36 - title.Length)));
        }

        static void Write(StringBuilder text, string mark, Entry entry)
        {
            text.AppendLine("  " + mark + " " + entry.Name);
            if (entry.Error != null) text.AppendLine("    " + Loc.T("LogReason", entry.Error));
            if (!string.IsNullOrEmpty(entry.Detail))
                foreach (string line in entry.Detail.Split('\n')) text.AppendLine("    " + line);
        }
    }
}
