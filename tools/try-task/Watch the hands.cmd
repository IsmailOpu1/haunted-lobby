@echo off
title Watch the hands
node "%~dp0try.mjs" --hands %*
if errorlevel 1 pause
