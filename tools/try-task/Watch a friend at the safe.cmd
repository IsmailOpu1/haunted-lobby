@echo off
title Watch a friend at the safe
node "%~dp0try.mjs" --safe --friend %*
if errorlevel 1 pause
