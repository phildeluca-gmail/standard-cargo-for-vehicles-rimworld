@echo off
:: ============================================================
:: git-commit-push.bat
:: Commit and push this repository. Double-click to run.
::
:: Repo: https://github.com/phildeluca-gmail/standard-cargo-for-vehicles-rimworld
::
:: The work is done by push-all.bat in the folder above, so the
:: commit notes, the .dll and .pdb stop, pull with rebase and no
:: force-push are the same everywhere.
:: ============================================================

for %%I in ("%~dp0.") do set "REPONAME=%%~nxI"
if not exist "%~dp0..\push-all.bat" goto noscript
call "%~dp0..\push-all.bat" "%REPONAME%"
exit /b %errorlevel%

:noscript
echo ERROR: push-all.bat was not found in the folder above this repo.
echo Nothing was committed or pushed. This repo must sit inside the
echo "Rimworld Mods" folder, next to push-all.bat.
pause
exit /b 1
