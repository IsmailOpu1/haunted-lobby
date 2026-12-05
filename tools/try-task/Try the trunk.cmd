@echo off
title Try the trunk
node "%~dp0try.mjs" --trunk %*
if errorlevel 1 pause
