// 설정 화면과 설정 파일(GhostDrivers.ini).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace GhostDrivers
{
    static partial class App
    {
        // ── 설정 화면 ────────────────────────────────────

        static readonly int[] OldChoices = { 6, 12, 24 };
        static bool fillingSettings;   // 목록을 채우는 동안은 고른 것으로 치지 않음

        static void WireSettings()
        {
            FillSettings();

            OnChosen("LanguageBox", code =>
            {
                language = code == "" ? null : code;
                SaveConfigValue("Language", code);
                string target = language ?? Loc.FromWindows();
                if (target == Loc.Language) return;
                Loc.Use(target, window);
                RefreshConfig();
                model.RefreshTexts();
                ClearExamples();
                FillSettings();
            });
            OnChosen("ThemeBox", choice =>
            {
                Fluent.Choice = choice;
                SaveConfigValue("Theme", choice);
                Fluent.ApplyTheme();
            });
            OnChosen("OldBox", months => model.OldMonths = int.Parse(months));

            Find<Button>("OpenFolderButton").Click += (s, e) =>
                Process.Start("explorer.exe", "\"" + AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\') + "\"");
            Find<Button>("ExcludeButton").Click += (s, e) => EditExcludes();
            Find<Button>("ExcludeCancel").Click += (s, e) => Find<FrameworkElement>("ExcludeOverlay").Visibility = Visibility.Collapsed;
            Find<Button>("ExcludeSave").Click += (s, e) => SaveExcludes();
        }

        // 고르는 목록과 제외 목록 요약을 채움 (언어가 바뀌면 다시)
        static void FillSettings()
        {
            fillingSettings = true;
            string automatic = Loc.T("Automatic");
            FillBox("LanguageBox", new[] { new[] { "", automatic } }.Concat(Loc.Languages), language ?? "");
            FillBox("ThemeBox", new[] { new[] { "", automatic }, new[] { "light", Loc.T("ThemeLight") }, new[] { "dark", Loc.T("ThemeDark") } }, Fluent.Choice);
            FillBox("OldBox", OldChoices.Select(m => new[] { m.ToString(), MainModel.PeriodText(m) }), model.OldMonths.ToString());
            fillingSettings = false;
            ShowExcludes();
        }

        static void FillBox(string name, IEnumerable<string[]> entries, string chosen)
        {
            ComboBox box = Find<ComboBox>(name);
            int index = 0, selected = 0;
            foreach (string[] entry in entries)
            {
                if (index == box.Items.Count) box.Items.Add(new ComboBoxItem());
                ComboBoxItem item = (ComboBoxItem)box.Items[index];
                item.Tag = entry[0];
                item.Content = entry[1];
                if (entry[0] == chosen) selected = index;
                index++;
            }
            box.SelectedIndex = -1;   // 바뀐 글자가 닫힌 상자에도 보이게 다시 고름
            box.SelectedIndex = selected;
        }

        static void OnChosen(string name, Action<string> apply)
        {
            ComboBox box = Find<ComboBox>(name);
            box.SelectionChanged += (s, e) =>
            {
                ComboBoxItem item = box.SelectedItem as ComboBoxItem;
                if (!fillingSettings && item != null) apply((string)item.Tag);
            };
        }

        // 설정을 바꾸면 바로 ini 에 저장
        static void SaveSettingsOnChange()
        {
            model.PropertyChanged += (s, e) =>
            {
                switch (e.PropertyName)
                {
                    case "RestorePoint": SaveConfigValue("RestorePoint", Flag(model.RestorePoint)); break;
                    case "Backup": SaveConfigValue("Backup", Flag(model.Backup)); break;
                    case "WriteLog": SaveConfigValue("Log", Flag(model.WriteLog)); break;
                    case "ScanOnStart": SaveConfigValue("ScanOnStart", Flag(model.ScanOnStart)); break;
                    case "OldMonths": SaveConfigValue("OldMonths", model.OldMonths.ToString()); break;
                    case "InStartMenu": ChangeStartMenu(); break;
                    case "CheckUpdates": ChangeCheckUpdates(); break;
                }
            };
        }

        // 시작 메뉴는 ini 가 아니라 바로 가기가 있는지로 앎. 실패하면 스위치를 되돌림.
        static void ChangeStartMenu()
        {
            if (model.InStartMenu == StartMenu.IsAdded) return;
            try
            {
                if (model.InStartMenu) StartMenu.Add();
                else StartMenu.Remove();
            }
            catch (Exception ex)
            {
                Tell(ex.Message);
            }
            model.InStartMenu = StartMenu.IsAdded;
        }

        static async void ChangeCheckUpdates()
        {
            SaveConfigValue("CheckUpdates", Flag(model.CheckUpdates));
            if (model.CheckUpdates) await CheckUpdate();
            else if (model.Update == UpdateState.Ready) model.Update = UpdateState.None;
        }

        static string Flag(bool value)
        {
            return value ? "true" : "false";
        }

        // ── 모두 선택에서 뺄 장치 ────────────────────────

        static void ShowExcludes()
        {
            IEnumerable<string> names = excludeClass.Select(ClassCatalog.DisplayName).Concat(excludeName);
            Find<TextBlock>("ExcludedText").Text = names.Any() ? string.Join(", ", names) : Loc.T("ExcludedNone");
        }

        // Preview 가 리플렉션으로 이 이름을 찾으므로 이름·static·private 을 유지할 것
        static void EditExcludes()
        {
            Panel list = Find<Panel>("ExcludeList");
            list.Children.Clear();
            IEnumerable<string> classes = ClassCatalog.Classes.Concat(model.Groups.Select(g => g.ClassName)).Concat(excludeClass)
                .Where(c => !string.IsNullOrEmpty(c)).Distinct(StringComparer.OrdinalIgnoreCase);
            foreach (string name in classes.OrderBy(ClassCatalog.DisplayName, StringComparer.CurrentCultureIgnoreCase))
            {
                CheckBox check = new CheckBox();
                check.Style = (Style)window.FindResource("FluentCheckBox");
                check.Content = ClassCatalog.DisplayName(name);
                check.Tag = name;
                check.Margin = new Thickness(0, 0, 0, 10);
                check.Padding = new Thickness(10, 0, 0, 0);
                check.IsChecked = excludeClass.Contains(name, StringComparer.OrdinalIgnoreCase);
                list.Children.Add(check);
            }
            Find<TextBox>("ExcludeNames").Text = string.Join(", ", excludeName);
            Find<ScrollViewer>("ExcludeScroll").ScrollToTop();
            Find<FrameworkElement>("ExcludeOverlay").Visibility = Visibility.Visible;
        }

        static void SaveExcludes()
        {
            excludeClass.Clear();
            excludeClass.AddRange(Find<Panel>("ExcludeList").Children.OfType<CheckBox>().Where(c => c.IsChecked == true).Select(c => (string)c.Tag));
            excludeName.Clear();
            excludeName.AddRange(Find<TextBox>("ExcludeNames").Text.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0));
            SaveConfigValue("ExcludeClass", string.Join(",", excludeClass));
            SaveConfigValue("ExcludeName", string.Join(",", excludeName));
            model.ApplyExcludes(excludeClass, excludeName);
            ShowExcludes();
            Find<FrameworkElement>("ExcludeOverlay").Visibility = Visibility.Collapsed;
        }

        // ── 설정 파일 (GhostDrivers.ini) ─────────────────

        static void LoadConfig()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GhostDrivers.ini");
            if (!File.Exists(path)) return;

            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = raw.Trim();
                // 빈 줄, 주석(# ;), [섹션] 줄은 건너뜀
                if (line.Length == 0 || line[0] == '#' || line[0] == ';' || line[0] == '[') continue;

                int equalsAt = line.IndexOf('=');
                if (equalsAt <= 0) continue;

                string key = line.Substring(0, equalsAt).Trim().ToLowerInvariant();
                string value = line.Substring(equalsAt + 1).Trim();
                bool flag = value.Equals("true", StringComparison.OrdinalIgnoreCase)
                         || value == "1"
                         || value.Equals("yes", StringComparison.OrdinalIgnoreCase);
                List<string> list = value.Split(',')
                                         .Select(x => x.Trim().Trim('"'))
                                         .Where(x => x.Length > 0)
                                         .ToList();
                switch (key)
                {
                    case "excludeclass": excludeClass.Clear(); excludeClass.AddRange(list); break;
                    case "excludename": excludeName.Clear(); excludeName.AddRange(list); break;
                    case "restorepoint": model.RestorePoint = flag; break;
                    case "log": model.WriteLog = flag; break;
                    case "backup": model.Backup = flag; break;
                    case "language": if (value.Length > 0) language = value; break;
                    case "theme":
                        value = value.ToLowerInvariant();
                        if (value == "light" || value == "dark") Fluent.Choice = value;
                        break;
                    case "scanonstart": model.ScanOnStart = flag; break;
                    case "checkupdates": model.CheckUpdates = flag; break;
                    case "coffeeshown":
                        DateTime.TryParseExact(value, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out coffeeShown);
                        break;
                    case "oldmonths":
                        int months;
                        if (int.TryParse(value, out months) && OldChoices.Contains(months)) model.OldMonths = months;
                        break;
                }
            }
        }

        // ini 의 한 값을 바꿔 저장
        static void SaveConfigValue(string key, string value)
        {
            try
            {
                Dictionary<string, string> values = ReadConfig();
                values[key] = value;
                WriteConfig(values);
            }
            catch
            {
                // 저장할 수 없는 폴더(예: 읽기 전용)여도 이번 실행 동안은 바뀐 상태로 둠
            }
        }

        // 설명을 지금 앱 언어로 다시 적음 (값은 그대로). 파일이 없으면 만들지 않음.
        static void RefreshConfig()
        {
            try
            {
                if (File.Exists(ConfigPath)) WriteConfig(ReadConfig());
            }
            catch
            {
            }
        }

        static string ConfigPath { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GhostDrivers.ini"); } }

        static Dictionary<string, string> ReadConfig()
        {
            Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(ConfigPath)) return values;
            foreach (string raw in File.ReadAllLines(ConfigPath, Encoding.UTF8))
            {
                string line = raw.Trim();
                int equalsAt = line.IndexOf('=');
                if (equalsAt > 0 && line[0] != '#' && line[0] != ';' && line[0] != '[')
                    values[line.Substring(0, equalsAt).Trim()] = line.Substring(equalsAt + 1).Trim();
            }
            return values;
        }

        static void WriteConfig(Dictionary<string, string> values)
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine("# Ghost Drivers · " + Loc.T("NavSettings"));
            text.AppendLine("# " + Loc.T("IniNote"));

            string automatic = "\n" + Loc.T("IniEmpty", Loc.T("Automatic"));
            List<string> written = new List<string>();
            Action<string, string, string> add = (key, current, note) =>
            {
                string value;
                if (!values.TryGetValue(key, out value)) value = current;
                text.AppendLine();
                foreach (string line in note.Split('\n')) text.AppendLine("# " + line);
                text.AppendLine(key + "=" + value);
                written.Add(key);
            };
            add("Language", language ?? "", Loc.T("Language") + ": " + string.Join(", ", Loc.Languages.Select(l => l[0])) + automatic);
            add("Theme", Fluent.Choice ?? "", Loc.T("Theme") + ": light, dark" + automatic);
            add("ScanOnStart", Flag(model.ScanOnStart), Loc.T("ScanOnStart") + ": true, false");
            add("CheckUpdates", Flag(model.CheckUpdates), Loc.T("CheckUpdates") + " · " + Loc.T("CheckAuto") + ": true, false");
            add("RestorePoint", Flag(model.RestorePoint), Loc.T("RestorePoint") + ": true, false");
            add("Backup", Flag(model.Backup), Loc.T("Backup") + ": true, false");
            add("Log", Flag(model.WriteLog), Loc.T("WriteLog") + ": true, false");
            add("OldMonths", model.OldMonths.ToString(), Loc.T("OldLimit") + ": " + string.Join(", ", OldChoices.Select(m => m + " (" + MainModel.PeriodText(m) + ")")));
            add("ExcludeClass", string.Join(",", excludeClass), Loc.T("Excluded") + ": Bluetooth, DiskDrive, USB…");
            add("ExcludeName", string.Join(",", excludeName), Loc.T("ExcludedNames"));

            string[] rest = values.Keys.Where(k => !written.Contains(k, StringComparer.OrdinalIgnoreCase)).ToArray();
            if (rest.Length > 0) text.AppendLine();
            foreach (string key in rest) text.AppendLine(key + "=" + values[key]);

            string result = text.ToString();
            if (!File.Exists(ConfigPath) || File.ReadAllText(ConfigPath, Encoding.UTF8) != result)
                File.WriteAllText(ConfigPath, result, new UTF8Encoding(true));
        }
    }
}
