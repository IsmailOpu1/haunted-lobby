@echo off
title Meet the breathing bed
node "%~dp0try.mjs" --bed %*
if errorlevel 1 pause
