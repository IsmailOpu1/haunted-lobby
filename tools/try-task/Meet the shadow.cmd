@echo off
title Meet the shadow
node "%~dp0try.mjs" --shadow %*
if errorlevel 1 pause
