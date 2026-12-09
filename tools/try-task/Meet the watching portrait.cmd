@echo off
title Meet the watching portrait
node "%~dp0try.mjs" --picture %*
if errorlevel 1 pause
