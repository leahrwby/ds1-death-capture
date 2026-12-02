@echo off
setlocal
set "compiler=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%compiler%" set "compiler=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%compiler%" (
  echo .NET Framework C# compiler not found.
  exit /b 1
)
pushd "%~dp0"
"%compiler%" /nologo /target:winexe /platform:anycpu /unsafe /optimize+ /codepage:65001 /warnaserror+ /out:..\DeathCapture.exe /r:System.Drawing.dll /r:System.Windows.Forms.dll App.cs Capture.cs DeathDetector.cs Monitor.cs Replay.cs Settings.cs
set "result=%errorlevel%"
popd
exit /b %result%
