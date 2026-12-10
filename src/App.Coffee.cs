// 커피 후원: 정리가 끝나면 유령이 홈에서 컵을 내밈. 설정 맨 아래에는 늘 있음.
using System;
using System.Diagnostics;
using System.Windows.Controls;

namespace GhostDrivers
{
    static partial class App
    {
        // 뒤의 옵션: 프로필과 글은 빼고 후원 창만 보이게
        const string CoffeeLink = "https://ko-fi.com/donghyunlim86/?hidefeed=true&widget=true&embed=true";
        static bool begged;   // 귀찮지 않게 앱을 켤 때마다 한 번만

        static void WireCoffee()
        {
            Find<Button>("CoffeeButton").Click += (s, e) =>
            {
                if (!OpenCoffeePage()) return;
                model.HomeMood = GhostMood.Thankful;
            };
            Find<Button>("CoffeeLater").Click += (s, e) => model.HomeMood = GhostMood.Driving;
            Find<Button>("AboutCoffee").Click += (s, e) => OpenCoffeePage();
        }

        static void BegForCoffee()
        {
            if (begged) return;
            begged = true;
            Find<RadioButton>("NavHome").IsChecked = true;
            model.HomeMood = GhostMood.Begging;
        }

        // 앱은 관리자 권한이라, 브라우저까지 관리자로 켜지지 않게 탐색기에 맡김
        static bool OpenCoffeePage()
        {
            try { Process.Start("explorer.exe", "\"" + CoffeeLink + "\""); }
            catch (Exception) { return false; }
            model.AboutMood = GhostMood.Thankful;
            return true;
        }
    }
}
