@echo off
title Watch a friend at the guest
node "%~dp0try.mjs" --guest --friend %*
if errorlevel 1 pause
