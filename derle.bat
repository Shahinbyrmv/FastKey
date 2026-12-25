@echo off
setlocal
cd /d "%~dp0"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo .NET Framework 4 derleyicisi bulunamadi. Windows 10/11'de normalde hazir gelir.
  pause
  exit /b 1
)

"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 ^
  /out:FastKey.exe /win32manifest:app.manifest /win32icon:FastKey.ico /resource:FastKey.ico,FastKey.ico ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Security.dll /r:System.Runtime.Serialization.dll ^
  FastKey.cs

if errorlevel 1 (
  echo.
  echo DERLEME BASARISIZ - yukaridaki hatayi Claude'a gonderin.
  pause
  exit /b 1
)

echo.
echo Tamam! FastKey.exe olusturuldu. Cift tiklayarak acabilirsiniz.
pause
