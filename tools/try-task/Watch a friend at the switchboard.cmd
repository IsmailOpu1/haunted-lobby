@echo off
title Watch a friend at the switchboard
node "%~dp0try.mjs" --switchboard --friend %*
if errorlevel 1 pause
