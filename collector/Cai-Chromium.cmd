@echo off
setlocal
echo Installing Playwright Chromium for the current Windows user.
start "" /wait "%~dp0MTL.Invoice.Collector.exe" --install-browser
if errorlevel 1 (echo Browser install failed. Check Internet access or use Microsoft Edge.) else (echo Chromium installed.)
pause
