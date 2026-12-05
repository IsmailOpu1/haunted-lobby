@echo off
title Try the furnace
node "%~dp0try.mjs" --furnace %*
if errorlevel 1 pause
