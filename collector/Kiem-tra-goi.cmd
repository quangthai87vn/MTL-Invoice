@echo off
setlocal
set "dir=%~1"
if not defined dir set /p "dir=Folder containing manifest.json and ZIPs: "
set "dir=%dir:"=%"
if not exist "%dir%\manifest.json" (
  echo Missing manifest.json
  exit /b 2
)
start "" /wait "%~dp0MTL.Invoice.Collector.exe" --verify "%dir%\."
if errorlevel 1 (echo FAIL - check the manifest and all ZIP files.) else (echo PASS - XML hashes and invoice keys match. Signatures not checked.)
pause
