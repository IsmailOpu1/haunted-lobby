@echo off
title Watch a friend at the power panel
node "%~dp0try.mjs" --fuses --friend %*
if errorlevel 1 pause
