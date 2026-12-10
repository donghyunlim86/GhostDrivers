// 화면 글자를 언어별로 꺼내 주는 곳.
// 글자는 Strings.<언어>.xaml 에 있고, 화면(XAML)은 {DynamicResource 키} 로,
// 코드는 Loc.T("키") / Loc.N("키", 개수) 로 읽습니다. 없는 키는 영어로 대신합니다.
// 처음 실행할 때는 Windows 표시 언어를 따르고, 설정에서 고르면 그 언어를 씁니다.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;

namespace GhostDrivers
{
    static class Loc
    {
        public const string English = "en";

        // 설정 화면의 언어 목록: 코드(파일 이름), 그 언어로 쓴 이름
        public static readonly string[][] Languages =
        {
            new[] { "en",      "English" },
            new[] { "de",      "Deutsch" },
            new[] { "es",      "Español" },
            new[] { "fr",      "Français" },
            new[] { "pt-BR",   "Português (Brasil)" },
            new[] { "ru",      "Русский" },
            new[] { "ja",      "日本語" },
            new[] { "ko",      "한국어" },
            new[] { "zh-Hans", "简体中文" },
            new[] { "zh-Hant", "繁體中文" },
        };

        static ResourceDictionary current;
        // 작업 스레드에서도 읽으므로 문자열은 일반 사전에 복사해 둠
        static Dictionary<string, string> strings = new Dictionary<string, string>();
        static Dictionary<string, string> fallback;

        public static string Language { get; private set; }

        // ── 언어 고르기 ──────────────────────────────────────

        // Windows 표시 언어에 맞는 언어 (없으면 영어)
        public static string FromWindows()
        {
            CultureInfo culture = CultureInfo.CurrentUICulture;
            string name = culture.Name;               // 예: ko-KR, zh-TW, pt-PT
            string family = culture.TwoLetterISOLanguageName;

            if (family == "zh")
            {
                bool traditional = name.Contains("Hant") || name.EndsWith("-TW") || name.EndsWith("-HK") || name.EndsWith("-MO");
                return traditional ? "zh-Hant" : "zh-Hans";
            }
            if (family == "pt") return "pt-BR";
            return IsKnown(family) ? family : English;
        }

        public static bool IsKnown(string language)
        {
            return Languages.Any(entry => entry[0] == language);
        }

        // ── 언어 바꾸기 ──────────────────────────────────────

        // 언어를 정하고, 창이 있으면 화면 글자도 바로 바꿈
        public static void Use(string language, Window window)
        {
            if (!IsKnown(language)) language = English;
            Language = language;

            ResourceDictionary dictionary = Fluent.LoadDictionary("Strings." + language + ".xaml");
            if (language == "ko") KeepKoreanWords(dictionary);
            if (fallback == null)
                fallback = language == English ? ToDictionary(dictionary)
                                               : ToDictionary(Fluent.LoadDictionary("Strings.en.xaml"));
            strings = ToDictionary(dictionary);

            if (window == null) return;
            if (current != null)
                window.Resources.MergedDictionaries.Remove(current);
            window.Resources.MergedDictionaries.Add(dictionary);
            current = dictionary;

            // 한자 글꼴이 언어에 맞게 골라지도록 (간체·번체·일본어는 같은 글자도 모양이 다름)
            window.Language = XmlLanguage.GetLanguage(language);
            UseAsianFont(window, language);
        }

        // 한글은 글자 사이 아무 데서나 줄이 바뀌므로, 보이지 않는 이음 문자(U+2060)를 넣어 띄어쓰기에서만 바뀌게 함.
        // 탭 설명에만 적용 (모든 글자에 넣으면 검색·복사에 섞임)
        static void KeepKoreanWords(ResourceDictionary dictionary)
        {
            foreach (string key in new[] { "DevicesInfo", "AppsInfo", "DriversInfo", "RenumberInfo", "TracesInfo" })
                dictionary[key] = Regex.Replace((string)dictionary[key], @"(?<=[가-힣])(?=\S)", "⁠");
        }

        // Segoe UI 에 없는 글자(한글·가나·한자)를 그릴 글꼴. MainWindow.xaml 의 글꼴 목록 맨 끝(Malgun Gothic)을 바꿔 끼움.
        // (일본어를 맑은 고딕으로 그리면 가나 사이가 벌어지고, 중국어는 글자 모양이 달라짐)
        static readonly string[] FontKeys = { "BodyFont", "DisplayFont", "SmallFont", "MonoFont" };

        static void UseAsianFont(Window window, string language)
        {
            string asian = language == "ja" ? "Yu Gothic UI"
                         : language == "zh-Hans" ? "Microsoft YaHei UI"
                         : language == "zh-Hant" ? "Microsoft JhengHei UI"
                         : "Malgun Gothic";
            foreach (string key in FontKeys)
            {
                FontFamily font = window.TryFindResource(key) as FontFamily;
                if (font == null) continue;
                string[] names = font.Source.Split(',');
                names[names.Length - 1] = " " + asian;
                window.Resources[key] = new FontFamily(string.Join(",", names));
            }
        }

        // ── 글자 꺼내기 ──────────────────────────────────────

        public static bool Has(string key)
        {
            return strings.ContainsKey(key) || fallback.ContainsKey(key);
        }

        public static string T(string key, params object[] args)
        {
            string text;
            if (!strings.TryGetValue(key, out text) && !fallback.TryGetValue(key, out text))
                text = key;
            return args.Length == 0 ? text : string.Format(CultureInfo.CurrentCulture, text, args);
        }

        // 개수에 맞는 형태를 고름. 형태는 "|" 로 나눔:
        //  - 하나뿐: 모든 개수에 그대로
        //  - 둘 (one|many): 영어 등은 1 만 one, 프랑스어·포르투갈어(브라질)는 0 과 1 이 one
        //  - 셋 (one|few|many): 러시아어 규칙 (1, 21… / 2–4, 22–24… / 나머지)
        public static string N(string key, int count, params object[] extra)
        {
            string[] forms = T(key).Split('|');
            string text = forms[PluralIndex(count, forms.Length)];

            object[] args = new object[extra.Length + 1];
            args[0] = count;
            Array.Copy(extra, 0, args, 1, extra.Length);
            return string.Format(CultureInfo.CurrentCulture, text, args);
        }

        static int PluralIndex(int count, int formCount)
        {
            if (formCount <= 1) return 0;
            if (formCount == 2)
            {
                bool zeroIsOne = Language == "fr" || Language == "pt-BR";
                return count == 1 || (zeroIsOne && count == 0) ? 0 : 1;
            }
            int lastDigit = count % 10, lastTwo = count % 100;
            if (lastDigit == 1 && lastTwo != 11) return 0;
            if (lastDigit >= 2 && lastDigit <= 4 && (lastTwo < 12 || lastTwo > 14)) return 1;
            return 2;
        }

        static Dictionary<string, string> ToDictionary(ResourceDictionary dictionary)
        {
            Dictionary<string, string> result = new Dictionary<string, string>();
            foreach (object key in dictionary.Keys)
            {
                string value = dictionary[key] as string;
                if (value != null) result[(string)key] = value;
            }
            return result;
        }
    }
}
