@echo off
title Try the power panel
node "%~dp0try.mjs" --fuses %*
if errorlevel 1 pause
