@echo off
title MTG Playtest Generator
if not exist "%~dp0app\Playtest.Preview.exe" (
    echo The app isn't next to this file.
    echo Right-click the downloaded zip, choose "Extract All", then open this file from the new folder.
    pause
    exit /b 1
)
"%~dp0app\Playtest.Preview.exe" %*
if errorlevel 1 (
    echo.
    echo The app stopped because of a problem. Please send a picture of this window.
    pause
)
