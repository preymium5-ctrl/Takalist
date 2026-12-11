@echo off
rem Starts the Crazy Takas web game on this PC and opens it in your browser.
cd /d "%~dp0Web"
if not exist node_modules (
  echo Installing the game engine files, one moment...
  call npm install
)
echo Starting Crazy Takas... keep this window open while you play. Close it to stop the game.
call npm run dev -- --open
