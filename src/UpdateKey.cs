// 업데이트 서명을 확인하는 공개 열쇠. tools\make-key.ps1 이 채움. 공개돼도 안전함.
// 비어 있으면 앱이 업데이트를 확인하지 않음.
namespace GhostDrivers
{
    static partial class Updater
    {
        internal static string PublicKey = "";
    }
}
