@echo off
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /out:GPUSwitch.exe /win32icon:icon.ico /win32manifest:app.manifest /r:System.Windows.Forms.dll /r:System.Drawing.dll GPUSwitch.cs
if errorlevel 1 (echo Build failed.) else (echo Done! GPUSwitch.exe is ready.)
pause
