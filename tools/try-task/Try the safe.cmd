@echo off
title Try the safe
node "%~dp0try.mjs" --safe %*
if errorlevel 1 pause
