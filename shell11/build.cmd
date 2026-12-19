@echo off
rem MapNowShell11.dll (x64) for the Windows 11 context menu. Needs MSVC Build Tools.
call "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars64.bat" >nul
cd /d "%~dp0"
if not exist out mkdir out
cl /nologo /O2 /EHsc /MT /LD /std:c++17 /DUNICODE /D_UNICODE /utf-8 MapNowShell11.cpp /Fo:out\ /Fe:out\MapNowShell11.dll /link /DEF:MapNowShell11.def shlwapi.lib runtimeobject.lib ole32.lib shell32.lib user32.lib
