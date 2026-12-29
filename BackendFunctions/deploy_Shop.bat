@echo off
chcp 65001 >nul
cd /d "%~dp0"
set "BE=%LOCALAPPDATA%\AFI\Function\bin\backend.exe"
if not exist "%BE%" goto :nologin

if not exist work mkdir work
cd work
if not exist Shop\Function.cs "%BE%" new Shop
if not exist Shop\Function.cs goto :fail
copy /y "%~dp0Shop\Function.cs" Shop\Function.cs >nul
cd Shop

echo 상점(Shop) 펑션을 서버에 올립니다. y 를 입력한 뒤, 인증 앱의 6자리 숫자를 입력하세요.
"%BE%" deploy
if errorlevel 1 goto :fail
echo.
echo 성공했습니다.
goto :end

:nologin
echo 먼저 deploy_LoginSync.bat 을 실행해 주세요.
goto :end

:fail
echo.
echo 실패했습니다. 이 창의 글자를 캡처해서 보내 주세요.
echo 로그인이 만료됐다는 글자(CONSOLE_LOGIN_REQUIRED)가 보이면 deploy_LoginSync.bat 을 다시 실행해 주세요.

:end
pause
