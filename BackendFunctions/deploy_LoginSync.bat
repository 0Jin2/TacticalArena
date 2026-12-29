@echo off
chcp 65001 >nul
cd /d "%~dp0"
set "BE=%LOCALAPPDATA%\AFI\Function\bin\backend.exe"
if exist "%BE%" goto :make

echo [1단계] 뒤끝 펑션 도구를 설치합니다.
powershell -NoProfile -ExecutionPolicy Bypass -Command "irm https://developer.thebackend.io/sdk/BackendFunction/live/install.ps1 | iex"
if not exist "%BE%" goto :fail

:make
if not exist work mkdir work
cd work
if not exist LoginSync\Function.cs "%BE%" new LoginSync
if not exist LoginSync\Function.cs goto :fail
copy /y "%~dp0LoginSync\Function.cs" LoginSync\Function.cs >nul
cd LoginSync

echo.
echo [2단계] 인증 정보 등록
echo   Function auth key 질문에만 인증키를 붙여 넣고, 나머지는 Enter 를 누르세요.
"%BE%" config
if errorlevel 1 goto :fail
echo.
echo [3단계] 브라우저가 열리면 뒤끝 콘솔 계정으로 로그인하세요.
"%BE%" login
if errorlevel 1 goto :fail
echo.
echo [4단계] 서버에 올립니다. y 를 입력한 뒤, 인증 앱의 6자리 숫자를 입력하세요.
"%BE%" deploy
if errorlevel 1 goto :fail
echo.
echo 성공했습니다. 이제 게임을 실행해 확인해 주세요.
goto :end

:fail
echo.
echo 실패했습니다. 이 창의 글자를 캡처해서 보내 주세요.

:end
pause
