@echo off
title Meet the doll
node "%~dp0try.mjs" --doll %*
if errorlevel 1 pause
