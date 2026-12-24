@echo off
setlocal EnableExtensions DisableDelayedExpansion
pushd "%~dp0\.." || exit /b 1
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "MODE=app"
set "EXTRA="
if /i "%~1"=="--test" (
    set "MODE=test"
    set "EXTRA=/define:SELFTEST win\SelfTest.cs"
    shift
)
if not "%~1"=="" goto fail
if not exist "%CSC%" (
    echo Missing .NET Framework x64 compiler.
    goto fail
)
set "OUT=win\build\%MODE%"
if exist "%OUT%" (
    echo Move the previous build before retrying: %OUT%
    goto fail
)
python -B tools\win_stage.py "%OUT%" || goto fail
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /win32manifest:win\app.manifest /out:"%OUT%\HachiPet.exe" ^
    /r:System.dll,System.Core.dll,System.Web.Extensions.dll,System.Windows.Forms.dll,System.Drawing.dll,System.Runtime.Serialization.dll,System.Xml.dll ^
    /r:"%OUT%\Microsoft.Web.WebView2.Core.dll" win\Agents.cs win\Desktop.cs win\Pet.cs %EXTRA% || goto fail
echo Built "%OUT%\HachiPet.exe"
popd
exit /b 0
:fail
popd
exit /b 1
