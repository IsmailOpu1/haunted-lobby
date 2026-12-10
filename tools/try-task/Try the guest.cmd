@echo off
title Try the guest who isn't there
node "%~dp0try.mjs" --guest %*
if errorlevel 1 pause
