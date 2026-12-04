@echo off
title Try the switchboard
node "%~dp0try.mjs" --switchboard %*
if errorlevel 1 pause
