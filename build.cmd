@echo off
setlocal
pushd "%~dp0" || exit /b 1
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%fx%\csc.exe" (
    echo The Windows x64 .NET Framework compiler was not found.
    popd
    exit /b 1
)
if not exist dist mkdir dist
"%fx%\csc.exe" /nologo /target:winexe /out:dist\BootDelta.exe ^
  /optimize+ /platform:x64 /codepage:65001 /warnaserror+ ^
  /reference:"%fx%\WPF\WindowsBase.dll" /reference:"%fx%\WPF\PresentationCore.dll" ^
  /reference:"%fx%\WPF\PresentationFramework.dll" /reference:System.Xaml.dll ^
  /reference:System.Management.dll /reference:System.Runtime.Serialization.dll ^
  /reference:Microsoft.CSharp.dll /resource:src\Window.xaml,Window.xaml ^
  src\Model.cs src\Collect.cs src\Display.cs src\Desktop.cs
set "result=%errorlevel%"
if "%result%"=="0" echo Built dist\BootDelta.exe
popd
exit /b %result%
