@echo off
title Try the clock
node "%~dp0try.mjs" --clock %*
if errorlevel 1 pause
