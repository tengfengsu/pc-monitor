@echo off
REM PcMonitor-Managed-Shim
setlocal EnableDelayedExpansion
chcp 65001 >nul 2>&1

set "ROOT="
set "AGENT="

if exist "%~dp0PcMonAgent.exe" (
    set "AGENT=%~dp0PcMonAgent.exe"
    for %%I in ("%~dp0..") do set "ROOT=%%~fI"
) else (
    if defined PCMON_HOME (
        set "ROOT=%PCMON_HOME%"
    ) else (
        for /f "tokens=2,*" %%A in ('reg query "HKCU\Software\PcMonitor" /v RuntimeRoot 2^>nul ^| find /i "RuntimeRoot"') do set "ROOT=%%B"
    )
    if not defined ROOT set "ROOT=%LOCALAPPDATA%\PcMonitor"
    set "AGENT=!ROOT!\bin\PcMonAgent.exe"
)

if not exist "!AGENT!" (
    echo [PcMonitor] Agent not found: !AGENT!
    echo Please run Install.ps1 first.
    exit /b 1
)

set "PORT="
if exist "!ROOT!\state\port.txt" (
    for /f "usebackq delims=" %%P in ("!ROOT!\state\port.txt") do if not "%%P"=="" set "PORT=%%P"
)
if not defined PORT if exist "!ROOT!\config.json" (
    for /f "tokens=2 delims=:, " %%P in ('findstr /r /c:"\"Port\"" "!ROOT!\config.json" 2^>nul') do if not defined PORT set "PORT=%%P"
)
if not defined PORT set "PORT=18962"
set "URL=http://127.0.0.1:!PORT!/"
set "STATUS=!ROOT!\state\status.json"
set "CLIOUT=!ROOT!\state\last-cli.txt"

if "%~1"=="" (
    start "" "!AGENT!"
    exit /b 0
)
if /i "%~1"=="open" (
    start "" "!AGENT!"
    exit /b 0
)
if /i "%~1"=="status" (
    if exist "!STATUS!" (
        type "!STATUS!"
        echo.
    ) else (
        start "" /wait "!AGENT!" --now
        if exist "!STATUS!" type "!STATUS!" & echo.
    )
    exit /b 0
)
if /i "%~1"=="now" (
    del /q "!CLIOUT!" >nul 2>&1
    start "" /wait "!AGENT!" --now
    if exist "!CLIOUT!" type "!CLIOUT!"
    exit /b 0
)
if /i "%~1"=="disk-scan" (
    del /q "!CLIOUT!" >nul 2>&1
    start "" /wait "!AGENT!" --disk-scan
    if exist "!CLIOUT!" type "!CLIOUT!"
    exit /b 0
)
if /i "%~1"=="mute" (
    del /q "!CLIOUT!" >nul 2>&1
    if "%~2"=="" (
        start "" /wait "!AGENT!" --mute "1h"
    ) else (
        start "" /wait "!AGENT!" --mute "%~2"
    )
    if exist "!CLIOUT!" type "!CLIOUT!"
    exit /b 0
)
if /i "%~1"=="act" (
    del /q "!CLIOUT!" >nul 2>&1
    start "" /wait "!AGENT!" --act "%~2" "%~3"
    if exist "!CLIOUT!" type "!CLIOUT!"
    exit /b 0
)
if /i "%~1"=="restore-baseline" (
    del /q "!CLIOUT!" >nul 2>&1
    start "" /wait "!AGENT!" --restore-baseline
    set "EC=!ERRORLEVEL!"
    if exist "!CLIOUT!" type "!CLIOUT!"
    exit /b !EC!
)

echo Usage:
echo   pcmon                   Open interactive dashboard (!URL!)
echo   pcmon now               Trigger immediate sample and show live status
echo   pcmon disk-scan         Refresh system-drive safe cleanup suggestions
echo   pcmon status            Show latest JSON status snapshot
echo   pcmon mute [1h]         Enable focus mute (e.g. 30m, 1h, 2h, off)
echo   pcmon act #1            Execute pending alert option
echo   pcmon restore-baseline  Restore saved system performance baseline
exit /b 0
