@echo off
rem Windows에 기본 포함된 .NET Framework C# 컴파일러로 GhostDrivers.exe 를 빌드합니다. (별도 설치 불필요)
rem 소스: src\*.cs (동작)  +  src\MainWindow.xaml (화면 디자인, exe 안에 포함됨)
rem 아이콘: src\app.ico (tools\build-icon.ps1 로 assets\icon-glass.svg · icon-flat.svg · icon-16.txt 에서 생성)
setlocal
chcp 65001 >nul
set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\csc.exe" set "FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%FW%\csc.exe" (
  echo csc.exe 를 찾을 수 없습니다. .NET Framework 4.x 가 필요합니다.
  exit /b 1
)
set "OUT=%~1"
if "%OUT%"=="" set "OUT=%~dp0GhostDrivers.exe"

"%FW%\csc.exe" /nologo /optimize+ /platform:anycpu /target:winexe /codepage:65001 %EXTRA% ^
  /win32manifest:"%~dp0src\app.manifest" ^
  /win32icon:"%~dp0src\app.ico" ^
  /reference:"%FW%\WPF\PresentationFramework.dll" ^
  /reference:"%FW%\WPF\PresentationCore.dll" ^
  /reference:"%FW%\WPF\WindowsBase.dll" ^
  /reference:"%FW%\System.Xaml.dll" ^
  /reference:System.Management.dll ^
  /resource:"%~dp0src\MainWindow.xaml",MainWindow.xaml ^
  /resource:"%~dp0src\Theme.Light.xaml",Theme.Light.xaml ^
  /resource:"%~dp0src\Theme.Dark.xaml",Theme.Dark.xaml ^
  /resource:"%~dp0src\Strings.en.xaml",Strings.en.xaml ^
  /resource:"%~dp0src\Strings.ko.xaml",Strings.ko.xaml ^
  /resource:"%~dp0src\Strings.ja.xaml",Strings.ja.xaml ^
  /resource:"%~dp0src\Strings.zh-Hans.xaml",Strings.zh-Hans.xaml ^
  /resource:"%~dp0src\Strings.zh-Hant.xaml",Strings.zh-Hant.xaml ^
  /resource:"%~dp0src\Strings.de.xaml",Strings.de.xaml ^
  /resource:"%~dp0src\Strings.fr.xaml",Strings.fr.xaml ^
  /resource:"%~dp0src\Strings.es.xaml",Strings.es.xaml ^
  /resource:"%~dp0src\Strings.pt-BR.xaml",Strings.pt-BR.xaml ^
  /resource:"%~dp0src\Strings.ru.xaml",Strings.ru.xaml ^
  /resource:"%~dp0src\app.ico",app.ico ^
  /resource:"%~dp0src\icon-512.png",icon-512.png ^
  /out:"%OUT%" "%~dp0src\*.cs"
if errorlevel 1 (
  echo.
  echo 빌드 실패
  if "%~1"=="" pause
  exit /b 1
)
echo 빌드 완료: %OUT%
