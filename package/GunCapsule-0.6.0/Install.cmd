@echo off
title Gun Capsule installer
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0files\install.ps1"
echo.
pause
