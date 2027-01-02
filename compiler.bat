@echo off
rem Usage : compiler.bat [compte/depot]   -> dist\L2Hub.exe
cd /d "%~dp0"
if not exist dist mkdir dist
set /p VER=<version.txt
> BuildInfo.cs echo [assembly: System.Reflection.AssemblyVersion("%VER%.0")]
>> BuildInfo.cs echo [assembly: System.Reflection.AssemblyFileVersion("%VER%.0")]
>> BuildInfo.cs echo static class BuildInfo { public const string Version = "%VER%", Repo = "%~1", Api = "https://api.github.com", Dl = "https://github.com"; }
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /win32manifest:L2Hub.manifest /win32icon:assets\icon.ico /resource:assets\emblem.png,emblem.png /resource:assets\icon.ico,icon.ico /resource:assets\Titre.ttf,titre.ttf /resource:assets\alerte.wav,alerte.wav /resource:assets\farm.png,farm.png /resource:assets\login.png,login.png /resource:assets\agree.png,agree.png /resource:assets\confirm.png,confirm.png /resource:assets\start.png,start.png /r:System.Security.dll /out:dist\L2Hub.exe L2Hub.cs Ui.cs Alertes.cs Farm.cs Comptes.cs Persos.cs BuildInfo.cs || exit /b 1
