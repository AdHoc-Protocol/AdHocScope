@echo off
rem Takes the files of the original project that this folder does not keep. Nothing else: the protocol code
rem ( get-sdk.cmd ) is a separate step that you run yourself.
rem   setup.cmd                  downloads the original named in base\archive.txt
rem   setup.cmd archive.tar.gz   uses an archive that you downloaded
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0setup.ps1" %*
if errorlevel 1 exit /b 1
