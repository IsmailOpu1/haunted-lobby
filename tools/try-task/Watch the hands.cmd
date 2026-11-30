@echo off
title Watch a friend
node "%~dp0try.mjs" --hands %*
if errorlevel 1 pause
