@echo off
rem Builds PixelGianni.exe with the C# compiler bundled in Windows (.NET Framework 4.x).
rem To re-extract frames from the sprite sheet first: python tools\extract_frames.py
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
"%CSC%" /nologo /target:winexe /optimize+ /out:PixelGianni.exe /win32icon:assets\gianni.ico /resource:assets\atlas.png,atlas.png /r:System.Windows.Forms.dll /r:System.Drawing.dll src\*.cs
if errorlevel 1 (echo Build failed & exit /b 1)
echo Built PixelGianni.exe
