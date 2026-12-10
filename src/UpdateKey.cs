// 업데이트 서명을 확인하는 공개 열쇠. tools\make-key.ps1 이 채움. 공개돼도 안전함.
// 비어 있으면 앱이 업데이트를 확인하지 않음.
namespace GhostDrivers
{
    static partial class Updater
    {
        internal static string PublicKey = "<RSAKeyValue><Modulus>3qgThC935+K839gShvS57xhHuMsAYTOPELki13VRWoDrzeq2V1u/8AWY30RKjRE+IoeObSNP9YyqFHm1J7isOPB3a5qu0qwT7Cb2YBkZZ2+sQNtc2iwiTf8dcCnhyuiq6PG1+HsD0JkJcn/yR8XU4djKfmu8HJ1/af1bkixZvBW8VzgSsTsetqEPM04qSJ1jce2aU9sdJNybewwfaHdcM79e4F/VGN6X1uoJJ+zruoKlD+XRoakkY5ltLL1A7UlxsdKaY9BNoykAGCIDc/SyrbJGJ4XFGgPm0Cl9CxFWB2t1cGoe0u+md9WwA9VT5EiMXqYnQ/uWt2z8w3qud1xh/xhQOsvfvUeUYb6BkJ4yePUrXZfMCHorUfI5/2Z1GHAj1xvgCuiMnpZItkRGwg9lI7s4ylr6VWmFZOrwSLtYzDe12trv1yypW0gkFgJQVzcAbyo+Zf1AEroS4DMZsv7HgdbYNI2+VVqHKnR+L4hWRMweyG+MrPtzle9TgY41lZ55</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
    }
}
