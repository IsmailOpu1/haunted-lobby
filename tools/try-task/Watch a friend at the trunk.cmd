@echo off
title Watch a friend at the trunk
node "%~dp0try.mjs" --trunk --friend %*
if errorlevel 1 pause
