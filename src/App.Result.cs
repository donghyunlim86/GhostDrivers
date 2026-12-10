// 제거 결과: 무엇이 지워졌는지 보여 주는 화면. 닫거나 왼쪽 메뉴를 누르면 사라짐.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace GhostDrivers
{
    class ResultItem
    {
        public string Glyph { get; set; }
        public string Name { get; set; }
        public string Note { get; set; }   // 종류, 또는 실패한 까닭
        public bool Failed { get; set; }
        public bool IsFirst { get; set; }
    }

    static partial class App
    {
        const int CoffeeDays = 30;   // 커피 한 줄은 한 달에 한 번만
        static DateTime coffeeShown;

        static void WireResult()
        {
            Find<Button>("ResultClose").Click += (s, e) => HideResult();
            Find<Button>("ResultCoffee").Click += (s, e) => OpenCoffeePage();
            // 지금 열린 탭을 다시 눌러도 닫히게
            foreach (string nav in new[] { "Home", "Devices", "Apps", "Drivers", "Renumber", "Traces", "Settings" })
                Find<RadioButton>("Nav" + nav).Click += (s, e) => HideResult();
        }

        static void HideResult()
        {
            Find<FrameworkElement>("ResultPage").Visibility = Visibility.Collapsed;
        }

        internal static void ShowResult(List<ResultItem> items, string title, string note)
        {
            if (items.Count == 0) return;
            bool failed = items.Any(i => i.Failed);

            Find<Ellipse>("ResultMark").SetResourceReference(Shape.FillProperty, failed ? "SystemFillColorCautionBrush" : "SystemFillColorSuccessBrush");
            Find<Path>("ResultSign").Data = Geometry.Parse(failed ? "M14,8 V15.5 M14,19.4 V19.6" : "M8.5,14.4 L12.1,18 L19.3,10.4");
            Find<TextBlock>("ResultTitle").Text = title;
            Find<TextBlock>("ResultNote").Text = note;
            Find<TextBlock>("ResultNote").Visibility = note == null ? Visibility.Collapsed : Visibility.Visible;
            items = items.OrderByDescending(i => i.Failed).ToList();
            items[0].IsFirst = true;
            Find<ItemsControl>("ResultList").ItemsSource = items;
            Find<ScrollViewer>("ResultScroll").ScrollToTop();

            bool coffee = !failed && Math.Abs((DateTime.Today - coffeeShown).TotalDays) >= CoffeeDays;
            Find<FrameworkElement>("ResultCoffeeLine").Visibility = coffee ? Visibility.Visible : Visibility.Collapsed;
            if (coffee)
            {
                coffeeShown = DateTime.Today;
                SaveConfigValue("CoffeeShown", Day(coffeeShown));
            }
            Find<FrameworkElement>("ResultPage").Visibility = Visibility.Visible;
        }

        static List<ResultItem> ResultItems(Removal run, RemovalPlan plan)
        {
            List<ResultItem> items = new List<ResultItem>();
            foreach (DeviceItem d in plan.Devices)
                AddResult(items, d.Status, d.StatusText, ClassCatalog.Glyph(d.Source.ClassName), d.Name, ClassCatalog.DisplayName(d.Source.ClassName));
            foreach (AppItem a in plan.Apps)
                AddResult(items, a.Status, a.StatusText, "\uE71D", a.Name, Loc.T("NavApps"));
            // 앱과 함께 사라진 드라이버까지
            foreach (DriverItem d in run.Drivers.Concat(plan.Apps.SelectMany(a => a.Drivers)).Distinct())
                AddResult(items, d.Status, d.StatusText, "\uE74C", (d.Provider + " " + (d.OriginalInf ?? d.InfName)).Trim(), Loc.T("NavDrivers"));
            foreach (RenumberItem r in plan.Renumbers)
                AddResult(items, r.Status, r.StatusText, r.Glyph, r.OldName, r.StatusText);
            foreach (NumberItem n in plan.Numbers)
                AddResult(items, n.Status, n.StatusText, n.Glyph, n.NewName == null ? n.OldName : n.OldName + " → " + n.NewName,
                          ClassCatalog.DisplayName(n.Network != null ? "Net" : n.Filter != null ? n.Filter.ClassName : "Ports"));
            return items;
        }

        static void AddResult(List<ResultItem> items, string status, string statusText, string glyph, string name, string kind)
        {
            if (status != "Removed" && status != "Failed") return;
            bool failed = status == "Failed";
            items.Add(new ResultItem { Glyph = glyph, Name = name, Note = failed ? statusText : kind, Failed = failed });
        }

        static string Day(DateTime date)
        {
            return date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
