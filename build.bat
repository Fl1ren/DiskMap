@echo off
rem Builds DiskMap.exe. Needs only the .NET Framework 4.x that comes with Windows.
rem Uses the newer Roslyn compiler from Visual Studio or its Build Tools when it is installed.
setlocal
cd /d "%~dp0"
set FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
set CSC=%FW%\csc.exe
set VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe
if exist "%VSWHERE%" for /f "usebackq delims=" %%i in (`"%VSWHERE%" -latest -products * -find MSBuild\**\Roslyn\csc.exe`) do set "CSC=%%i"
echo Compiler: %CSC%
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /utf8output /codepage:65001 /nostdlib+ /noconfig /out:DiskMap.exe ^
  /r:"%FW%\mscorlib.dll" /r:"%FW%\System.dll" /r:"%FW%\System.Core.dll" /r:"%FW%\System.Drawing.dll" /r:"%FW%\System.Windows.Forms.dll" ^
  /win32manifest:src\app.manifest src\Main.cs src\Views.cs src\Scan.cs src\Mft.cs src\Walk.cs src\Demo.cs
if errorlevel 1 (echo Build failed. & exit /b 1)
echo Built DiskMap.exe
