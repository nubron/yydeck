@echo off
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /codepage:65001 /out:YYDeck.exe /win32icon:YYDeck.ico /r:System.Web.Extensions.dll /resource:config.json,config.json Dex.cs
