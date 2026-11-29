@echo off
title Try the letter
node "%~dp0try.mjs" %*
if errorlevel 1 pause
