@echo off
title Watch a friend at the roses
node "%~dp0try.mjs" --roses --friend %*
if errorlevel 1 pause
