@echo off
title Try the piano
node "%~dp0try.mjs" --piano %*
if errorlevel 1 pause
