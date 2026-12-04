@echo off
title Watch a friend at the clock
node "%~dp0try.mjs" --clock --friend %*
if errorlevel 1 pause
