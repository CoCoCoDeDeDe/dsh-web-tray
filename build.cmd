@echo off
setlocal
set "ROOT=%~dp0"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo csc.exe not found; .NET Framework 4.x is required.
    exit /b 1
)

if not exist "%ROOT%release" mkdir "%ROOT%release"

"%CSC%" /nologo /codepage:65001 /target:winexe /out:"%ROOT%release\DSHWebTray.exe" ^
    /win32icon:"%ROOT%windows\icons\dsh-web-running.ico" ^
    /resource:"%ROOT%bin\dsh-web",dsh-web ^
    /resource:"%ROOT%windows\icons\dsh-web-running.ico",running.ico ^
    /resource:"%ROOT%windows\icons\dsh-web-stopped.ico",stopped.ico ^
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
    "%ROOT%src\DshWebTray.cs"

if errorlevel 1 exit /b 1
echo built %ROOT%release\DSHWebTray.exe
