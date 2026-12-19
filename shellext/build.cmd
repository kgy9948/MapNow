@echo off
rem Build MapNowShell.dll (x64) - needs Visual Studio 2022 Build Tools
setlocal
set VS=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars64.bat
if not exist "%VS%" set VS=C:\Program Files\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvars64.bat
call "%VS%" >nul || exit /b 1
cd /d "%~dp0"
cl /nologo /utf-8 /LD /MT /O2 /EHsc /W3 /DUNICODE /D_UNICODE MapNowShell.cpp /link /DEF:MapNowShell.def /OUT:MapNowShell.dll shell32.lib ole32.lib shlwapi.lib advapi32.lib user32.lib >build.log 2>&1
set R=%ERRORLEVEL%
type build.log
del /q *.obj *.exp *.lib 2>nul
exit /b %R%
