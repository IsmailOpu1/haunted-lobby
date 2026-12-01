@echo off
title Watch a friend at the piano
node "%~dp0try.mjs" --piano --friend %*
if errorlevel 1 pause
