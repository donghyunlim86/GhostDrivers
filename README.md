<p align="center"><img src="design/icon-history/05-size-tiers/icon-tiers.png" width="600" alt="Ghost Drivers 아이콘"></p>

# Ghost Drivers

Windows 에 남아 있는 **유령 장치·앱·드라이버 패키지**를 찾아 지우는 프로그램.
장치 관리자에서 흐리게 보이는 연결 끊긴 장치, 지운 뒤에도 목록에 남은 앱, 쓰이지 않는 드라이버 패키지를 한 화면에서 정리할 수 있습니다.

## 기능

- **장치**: 지금 연결돼 있지 않은 장치를 종류별로 묶어 보여 주고, 골라서 제거
- **앱**: 제거가 실패했거나 흔적만 남은 앱을 정리
- **드라이버 패키지**: 어떤 장치도 쓰지 않는 드라이버 패키지(oem*.inf) 삭제
- 제거 전 **시스템 복원 지점** 자동 생성 (설정에서 끌 수 있음)
- 제거 내역을 `GhostDrivers_날짜_시간.log` 로 저장
- `GhostDrivers.ini` 로 '모두 선택' 에서 빼 둘 장치 종류·이름 지정 (예: 블루투스)
- Windows 11 Fluent 디자인, 라이트·다크 모드

## 사용

1. [Releases](../../releases) 에서 `GhostDrivers.exe` 와 `GhostDrivers.ini` 를 받아 같은 폴더에 둡니다.
2. 실행하면 관리자 권한을 요청합니다 (장치·드라이버 제거에 필요).
3. 탭마다 지울 항목을 골라 **제거** 를 누릅니다. 처음엔 아무것도 선택돼 있지 않습니다.
   **장치 → 앱 → 드라이버 패키지** 순서를 권장합니다. 유령 장치가 쓰는 드라이버는 그 장치를 먼저 지워야 삭제할 수 있습니다.

> 장치 제거는 되돌릴 수 없습니다. 복원 지점을 켜 둔 상태로 쓰는 것을 권장합니다.

## 빌드

별도 설치 없이 Windows 에 기본 포함된 .NET Framework 4.x 컴파일러로 빌드합니다.

```
build.cmd
```

| 경로 | 내용 |
|---|---|
| `src/` | C# 소스, 화면(`MainWindow.xaml`), 테마 |
| `assets/` | 앱 아이콘 원본 (글래스 / 단색 / 16px 픽셀아트) |
| `tools/build-icon.ps1` | 아이콘 원본 → `src/app.ico` |
| `design/icon-history/` | 아이콘 디자인 과정 |
| `versions/` | 예전 버전 보관 |

아이콘을 고친 뒤에는 `tools\build-icon.ps1` → `build.cmd` 순서로 실행합니다.

## 참고

유령 장치를 찾는 방식은 Trentent Tye 의 글 [remove ghost devices natively with powershell](https://trentent.github.io/2017/06/28/remove-ghost-devices-natively-with-powershell) 을 참고했습니다.

## 버전 기록

[CHANGELOG.md](CHANGELOG.md) 참고.

## 라이선스

[MIT](LICENSE)
