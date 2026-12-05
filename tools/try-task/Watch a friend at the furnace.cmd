@echo off
title Watch a friend at the furnace
node "%~dp0try.mjs" --furnace --friend %*
if errorlevel 1 pause
