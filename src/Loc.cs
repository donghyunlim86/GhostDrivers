// 화면 글자를 언어별로 꺼내 주는 곳.
// 글자는 Strings.en.xaml (기본) / Strings.ko.xaml 에 있고, 화면(XAML)은 {DynamicResource 키} 로,
// 코드는 Loc.T("키") / Loc.N("키", 개수) 로 읽습니다. 없는 키는 영어로 대신합니다.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;

namespace GhostDrivers
{
    static class Loc
    {
        public const string English = "en";
        public const string Korean = "ko";

        // 설정 화면의 언어 목록: 코드, 그 언어로 쓴 이름
        public static readonly string[][] Languages =
        {
            new[] { English, "English" },
            new[] { Korean, "한국어" },
        };

        static ResourceDictionary current;
        // 작업 스레드에서도 읽으므로 문자열은 일반 사전에 복사해 둠
        static Dictionary<string, string> strings = new Dictionary<string, string>();
        static Dictionary<string, string> fallback;

        public static string Language { get; private set; }

        // ── 언어 바꾸기 ──────────────────────────────────────

        // 언어를 정하고, 창이 있으면 화면 글자도 바로 바꿈
        public static void Use(string language, Window window)
        {
            if (language != Korean) language = English;
            Language = language;

            ResourceDictionary dictionary = Fluent.LoadDictionary("Strings." + language + ".xaml");
            if (fallback == null)
                fallback = language == English ? ToDictionary(dictionary)
                                               : ToDictionary(Fluent.LoadDictionary("Strings.en.xaml"));
            strings = ToDictionary(dictionary);

            if (window == null) return;
            if (current != null)
                window.Resources.MergedDictionaries.Remove(current);
            window.Resources.MergedDictionaries.Add(dictionary);
            current = dictionary;
        }

        // ── 글자 꺼내기 ──────────────────────────────────────

        public static string T(string key, params object[] args)
        {
            string text;
            if (!strings.TryGetValue(key, out text) && !fallback.TryGetValue(key, out text))
                text = key;
            return args.Length == 0 ? text : string.Format(CultureInfo.CurrentCulture, text, args);
        }

        // 개수에 따라 "한 개|여러 개" 중 하나를 고름 (영어 복수형). 형태가 하나뿐이면 그대로.
        public static string N(string key, int count, params object[] extra)
        {
            string text = T(key);
            int bar = text.IndexOf('|');
            if (bar >= 0) text = count == 1 ? text.Substring(0, bar) : text.Substring(bar + 1);

            object[] args = new object[extra.Length + 1];
            args[0] = count;
            Array.Copy(extra, 0, args, 1, extra.Length);
            return string.Format(CultureInfo.CurrentCulture, text, args);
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
