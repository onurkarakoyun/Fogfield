@echo off
rem Fogfield dedicated server. First build it in Unity: Fogfield > Build > Dedicated Server (Win64).
rem Players join with this PC's IPv4 address (ipconfig) and port 7790.
if not exist "%~dp0Builds\Server\FogfieldServer.exe" (
  echo FogfieldServer.exe yok. Unity: Fogfield ^> Build ^> Dedicated Server ^(Win64^)
  pause
  exit /b 1
)
cd /d "%~dp0Builds\Server"
"%~dp0Builds\Server\FogfieldServer.exe" -batchmode -nographics -server -port 7790 -logFile -
pause
