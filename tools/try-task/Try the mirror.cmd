@echo off
title Try the mirror
node "%~dp0try.mjs" --mirror %*
if errorlevel 1 pause
