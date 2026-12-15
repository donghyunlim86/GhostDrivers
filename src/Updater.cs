// 새 버전을 찾고, 받아서, 서명을 확인한 뒤 exe 를 바꿔 끼웁니다.
// 앱이 관리자 권한이라, 깃허브 계정이 털려도 가짜가 설치되지 않게 서명이 맞을 때만 바꿈. (서명 만들기: tools\sign.ps1)
using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

namespace GhostDrivers
{
    class ForgedUpdateException : Exception
    {
        public ForgedUpdateException() : base(Loc.T("UpdateForged")) { }
    }

    static partial class Updater
    {
        const int MaxSize = 50 << 20;

        // 테스트에서 바꿔 끼움
        internal static string Site = "https://github.com/donghyunlim86/GhostDrivers";
        internal static string AppPath = Assembly.GetExecutingAssembly().Location;

        static string OldPath { get { return AppPath + ".old"; } }

        // winget·Scoop 으로 설치했으면 그 이름. 앱이 exe 를 직접 바꾸면 패키지 관리자가 아는 버전과 어긋나므로 업데이트는 그쪽에 맡김
        public static string Manager
        {
            get
            {
                string path = (AppPath ?? "").Replace('/', '\\');
                if (path.IndexOf("\\WinGet\\Packages\\", StringComparison.OrdinalIgnoreCase) >= 0
                    || path.IndexOf("\\WinGet\\Links\\", StringComparison.OrdinalIgnoreCase) >= 0) return "winget";
                if (path.IndexOf("\\scoop\\apps\\", StringComparison.OrdinalIgnoreCase) >= 0) return "Scoop";
                return null;
            }
        }
        static string NewPath { get { return AppPath + ".new"; } }

        static Version Current { get { return Short(Assembly.GetExecutingAssembly().GetName().Version); } }

        static Version Short(Version version)
        {
            return new Version(version.Major, version.Minor, version.Build);
        }

        // 지금보다 새 버전. 없거나 인터넷이 안 되면 null
        public static Version Find()
        {
            try { return FindOrThrow(); }
            catch (Exception) { return null; }
        }

        // 지금보다 새 버전. 없으면 null, 확인하지 못하면 예외
        public static Version FindOrThrow()
        {
            if (PublicKey.Length == 0) throw new InvalidOperationException();
            // 최신 릴리스 주소는 그 버전의 주소로 넘겨줌
            HttpWebRequest request = Request(Site + "/releases/latest");
            request.AllowAutoRedirect = false;
            using (WebResponse response = request.GetResponse())
            {
                Match match = Regex.Match(response.Headers["Location"] ?? "", @"/releases/tag/v(\d{1,5}\.\d{1,5}\.\d{1,5})$");
                if (!match.Success) throw new InvalidOperationException();
                Version found = new Version(match.Groups[1].Value);
                return found > Current ? found : null;
            }
        }

        // 새 exe 를 받아 서명까지 확인해서 돌려줌
        public static byte[] Download(Version version, Action<int> showPercent)
        {
            string address = Site + "/releases/download/v" + version + "/GhostDrivers.exe";
            byte[] signature = Read(address + ".sig", percent => { });
            byte[] program = Read(address, showPercent);
            using (RSACryptoServiceProvider rsa = new RSACryptoServiceProvider())
            {
                rsa.PersistKeyInCsp = false;
                rsa.FromXmlString(PublicKey);
                if (!rsa.VerifyData(program, "SHA256", signature)) throw new ForgedUpdateException();
            }
            return program;
        }

        // 실행 중인 exe 는 덮어쓸 수 없지만 이름은 바꿀 수 있음: 옛 것을 비켜 두고 새 것을 그 자리에
        public static void Install(byte[] program, Version version)
        {
            File.WriteAllBytes(NewPath, program);
            try
            {
                // 서명이 맞는 옛 버전을 새 버전이라고 속이는 것도 막음
                if (Short(AssemblyName.GetAssemblyName(NewPath).Version) != version) throw new ForgedUpdateException();
                File.Delete(OldPath);
                File.Move(AppPath, OldPath);
                try { File.Move(NewPath, AppPath); }
                catch { File.Move(OldPath, AppPath); throw; }
            }
            finally
            {
                File.Delete(NewPath);
            }
        }

        // 새 버전을 켜지 못했을 때
        public static void Undo()
        {
            File.Delete(AppPath);
            File.Move(OldPath, AppPath);
        }

        // 옛 exe 지우기. 막 업데이트했으면 옛 앱이 꺼질 때까지 잠시 기다림
        public static void CleanUp()
        {
            for (int i = 0; i < 20 && File.Exists(OldPath); i++)
            {
                try { File.Delete(OldPath); }
                catch (Exception) { Thread.Sleep(500); }
            }
        }

        static HttpWebRequest Request(string address)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(address);
            request.UserAgent = "GhostDrivers";
            request.Timeout = 15000;
            request.ReadWriteTimeout = 30000;
            return request;
        }

        static byte[] Read(string address, Action<int> showPercent)
        {
            using (WebResponse response = Request(address).GetResponse())
            using (Stream stream = response.GetResponseStream())
            using (MemoryStream data = new MemoryStream())
            {
                byte[] buffer = new byte[16384];
                int count, shown = -1;
                while ((count = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    data.Write(buffer, 0, count);
                    if (data.Length > MaxSize) throw new InvalidDataException();
                    int percent = response.ContentLength > 0 ? (int)(data.Length * 100 / response.ContentLength) : 0;
                    if (percent != shown) showPercent(shown = percent);
                }
                return data.ToArray();
            }
        }
    }
}
