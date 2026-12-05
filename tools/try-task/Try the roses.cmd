@echo off
title Try the roses
node "%~dp0try.mjs" --roses %*
if errorlevel 1 pause
