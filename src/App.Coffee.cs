// 커피 후원: 설정 맨 아래에 늘 있고, 제거 결과 화면에는 가끔 한 줄로 나옴.
using System;
using System.Diagnostics;
using System.Windows.Controls;

namespace GhostDrivers
{
    static partial class App
    {
        // 뒤의 옵션: 프로필과 글은 빼고 후원 창만 보이게
        const string CoffeeLink = "https://ko-fi.com/donghyunlim86/?hidefeed=true&widget=true&embed=true";

        static void WireCoffee()
        {
            Find<Button>("AboutCoffee").Click += (s, e) => OpenCoffeePage();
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
