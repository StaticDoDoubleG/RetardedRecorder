@echo off
rem Builds RetardedRecorder.exe with the C# compiler that ships with .NET Framework 4.x (no SDK needed).
set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /out:RetardedRecorder.exe /win32manifest:app.manifest /win32icon:assets\app.ico /r:System.Windows.Forms.dll /r:System.Drawing.dll RetardedRecorder.cs Engine.cs
