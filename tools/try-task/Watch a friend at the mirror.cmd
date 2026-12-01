@echo off
title Watch a friend at the mirror
node "%~dp0try.mjs" --mirror --friend %*
if errorlevel 1 pause
