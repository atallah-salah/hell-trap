@echo off
setlocal
cd /d "%~dp0"
set "EDITOR=%~1"
if not defined EDITOR set "EDITOR=%UNITY_EDITOR%"
if not defined EDITOR for /f "delims=" %%D in ('dir /b /ad /o-n "%ProgramFiles%\Unity\Hub\Editor\2022.3.*" 2^>nul') do if not defined EDITOR set "EDITOR=%ProgramFiles%\Unity\Hub\Editor\%%D\Editor\Unity.exe"
if not defined EDITOR for /f "delims=" %%D in ('dir /b /ad /o-n "%ProgramFiles%\Unity\Hub\Editor\6000.*" 2^>nul') do if not defined EDITOR set "EDITOR=%ProgramFiles%\Unity\Hub\Editor\%%D\Editor\Unity.exe"
if not exist "%EDITOR%" (
 echo Install and activate Unity 2022.3 LTS in Unity Hub or drag Unity.exe onto this file.
 pause
 exit /b 1
)
echo Building Tiptoe Tricks. Please wait for the first import.
echo Using "%EDITOR%"
"%EDITOR%" -batchmode -quit -projectPath "%CD%" -buildTarget Win64 -executeMethod LaptopBuild.Windows -logFile "%CD%\WindowsBuild.log"
if errorlevel 1 goto fail
if not exist "Build\Windows\TiptoeTricks.exe" goto fail
start "" "Build\Windows\TiptoeTricks.exe"
exit /b 0
:fail
echo Build failed. Close any Unity window using this project and check WindowsBuild.log.
if exist WindowsBuild.log start "" notepad.exe WindowsBuild.log
pause
exit /b 1
