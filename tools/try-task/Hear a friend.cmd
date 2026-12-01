@echo off
title Hear a friend
node "%~dp0try.mjs" --steps %*
if errorlevel 1 pause
