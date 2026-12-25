@rem Only ever cleans the editor folder, wherever this is run from. Run from the repo root it used to wipe assets/ and every untracked file
cd /d "%~dp0" || exit /b 1
git clean -fdx -- .
