@echo off
setlocal
echo BAT_OK > "%~dp0bat-output.txt"
echo arg1=%~1 >> "%~dp0bat-output.txt"
echo cwd=%CD% >> "%~dp0bat-output.txt"
endlocal
