@echo off
title Watch a friend
node "%~dp0try.mjs" --friend %*
if errorlevel 1 pause
