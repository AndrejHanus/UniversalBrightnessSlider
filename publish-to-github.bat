@echo off
rem Publishes this folder to your GitHub repository. Run it again after every
rem change to publish the update.
rem Needs Git for Windows: https://git-scm.com/download/win
setlocal
cd /d "%~dp0"

where git >nul 2>&1
if errorlevel 1 goto nogit

if exist ".git\" goto identity
git init
if errorlevel 1 goto failed

:identity
git config user.email >nul 2>&1
if not errorlevel 1 goto remote
echo Git does not know who you are yet. The name and e-mail are stored with
echo every change you publish and are visible to everyone who can see the repository.
echo.
set "GITNAME="
set "GITMAIL="
set /p "GITNAME=Your name: "
set /p "GITMAIL=Your e-mail: "
if "%GITNAME%"=="" goto end
if "%GITMAIL%"=="" goto end
git config user.name "%GITNAME%"
git config user.email "%GITMAIL%"
echo.

:remote
git remote get-url origin >nul 2>&1
if not errorlevel 1 goto send
echo First create an EMPTY repository on github.com: only a name,
echo no README, no .gitignore and no license.
echo.
set "REPO="
set /p "REPO=Paste the repository address, like https://github.com/NAME/REPOSITORY : "
if "%REPO%"=="" goto end
git remote add origin "%REPO%"
if errorlevel 1 goto failed
echo.

:send
set "MSG="
set /p "MSG=Short description of this change, or just press Enter: "
if "%MSG%"=="" set "MSG=Update"
git add -A
git commit -m "%MSG%"
git branch -M main
echo.
echo Sending the files. A browser window may open and ask you to sign in to GitHub.
git push -u origin main
if errorlevel 1 goto failed
echo.
echo Published.
goto end

:nogit
echo Git is not installed.
echo Install "Git for Windows" from https://git-scm.com/download/win and run this again.
goto end

:failed
echo.
echo Something went wrong - see the messages above.
echo If the repository address was wrong, delete the hidden .git folder here and run this again.

:end
echo.
pause
