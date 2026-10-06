@echo off
rem Test build only (does not touch YYDeck.exe).
rem   YYDeck_test.exe : current Dex.cs
rem   harness26.exe   : todo list drawing regression harness (usage: top of harness26.cs)
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
"%CSC%" /nologo /target:winexe /codepage:65001 /out:YYDeck_test.exe /win32icon:..\..\YYDeck.ico /r:System.Web.Extensions.dll ..\..\Dex.cs || exit /b 1
"%CSC%" /nologo /target:winexe /codepage:65001 /out:harness26.exe harness26.cs || exit /b 1
echo build ok
