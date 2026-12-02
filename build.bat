@echo off
set "GAMEDIR=%~1"
if "%GAMEDIR%"=="" set /p GAMEDIR=Project Carl folder (the one containing BepInEx): 
dotnet build "%~dp0Plugin\Sanguine.csproj" -c Release -p:GameDir="%GAMEDIR%"
pause
