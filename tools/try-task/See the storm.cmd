@echo off
title See the storm
node "%~dp0try.mjs" --storm %*
if errorlevel 1 pause
