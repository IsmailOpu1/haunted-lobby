@echo off
title Meet the face in the portrait
node "%~dp0try.mjs" --lunge %*
if errorlevel 1 pause
