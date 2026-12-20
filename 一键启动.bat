@echo off
chcp 65001 >nul
title 漂流幻境一键端 - 启动中
setlocal enabledelayedexpansion

set "ROOT=%~dp0"
set "MYSQL=%ROOT%mysql"
set "SERVER=%ROOT%server"
set "CLIENT=%ROOT%client"
set "MAGPIE=%ROOT%tools\Magpie\Magpie.exe"

echo ==============================================
echo    漂流幻境 (Wonderland Online) 单机一键端
echo ==============================================
echo.

REM ---- 0. 检查是否已在运行 ----
netstat -an | findstr ":6414" | findstr "LISTENING" >nul 2>&1
if not errorlevel 1 (
    echo [提示] 服务端已在运行（6414 端口被占用），跳过启动。
    goto client
)
netstat -an | findstr ":3306" | findstr "LISTENING" >nul 2>&1
if not errorlevel 1 (
    echo [提示] 数据库已在运行（3306 端口被占用），跳过数据库启动。
    goto server
)

REM ---- 1. 生成服务端数据库配置（如缺失）----
set "APPCFG=%APPDATA%\PServer\Config.settings.wlo"
if not exist "%APPCFG%" (
    echo [1/3] 生成服务端数据库配置...
    if not exist "%APPDATA%\PServer" mkdir "%APPDATA%\PServer"
    >"%APPCFG%" echo ^<?xml version="1.0" encoding="utf-8"?^>
    >>"%APPCFG%" echo ^<Settings xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema"^>
    >>"%APPCFG%" echo   ^<DB^>
    >>"%APPCFG%" echo     ^<User^>wlodbadmin^</User^>
    >>"%APPCFG%" echo     ^<Pass^>0penf1r3^</Pass^>
    >>"%APPCFG%" echo     ^<DataBase^>wlo^</DataBase^>
    >>"%APPCFG%" echo     ^<Port^>3306^</Port^>
    >>"%APPCFG%" echo     ^<ServerIP^>127.0.0.1^</ServerIP^>
    >>"%APPCFG%" echo     ^<Server_Type^>MySQl^</Server_Type^>
    >>"%APPCFG%" echo     ^<TableName_Ref^>user^</TableName_Ref^>
    >>"%APPCFG%" echo     ^<Username_Ref^>username^</Username_Ref^>
    >>"%APPCFG%" echo     ^<Password_Ref^>password^</Password_Ref^>
    >>"%APPCFG%" echo     ^<UserID_Ref^>userID^</UserID_Ref^>
    >>"%APPCFG%" echo     ^<CharacterID1_Ref^>character1ID^</CharacterID1_Ref^>
    >>"%APPCFG%" echo     ^<CharacterID2_Ref^>character2ID^</CharacterID2_Ref^>
    >>"%APPCFG%" echo     ^<IM_Ref^>IM^</IM_Ref^>
    >>"%APPCFG%" echo     ^<Char_Delete_Code_Ref^>char_delete_code^</Char_Delete_Code_Ref^>
    >>"%APPCFG%" echo     ^<PassVerification^>0^</PassVerification^>
    >>"%APPCFG%" echo   ^</DB^>
    >>"%APPCFG%" echo ^</Settings^>
) else (
    echo [1/3] 服务端数据库配置已存在。
)

REM ---- 2. 启动数据库 ----
echo [2/3] 正在启动数据库 (MariaDB)...
pushd "%MYSQL%"
start "WLO-MySQL" /min "%MYSQL%\bin\mysqld.exe" --defaults-file="%MYSQL%\my.ini" --basedir="%MYSQL%" --datadir="%MYSQL%\data"
popd

set /a try=0
:wait_mysql
set /a try+=1
netstat -an | findstr ":3306" | findstr "LISTENING" >nul 2>&1
if errorlevel 1 (
    if !try! gtr 30 (
        echo [错误] 数据库启动超时，请查看 mysql\data 下的错误日志。
        pause
        exit /b 1
    )
    timeout /t 2 /nobreak >nul
    goto wait_mysql
)
echo [2/3] 数据库就绪 (端口 3306)。

:server
REM ---- 3. 启动服务端 ----
echo [3/3] 正在启动游戏服务端...
pushd "%SERVER%"
start "WLO-Server" "%SERVER%\Wonderland Private Server.exe"
popd

set /a try=0
:wait_server
set /a try+=1
netstat -an | findstr ":6414" | findstr "LISTENING" >nul 2>&1
if errorlevel 1 (
    if !try! gtr 30 (
        echo [错误] 服务端启动超时，请确认 6414 端口未被占用。
        pause
        exit /b 1
    )
    timeout /t 2 /nobreak >nul
    goto wait_server
)
echo [3/3] 服务端就绪 (端口 6414)。

:client
REM ---- 4. 启动 Magpie（如已安装且未运行，最小化到系统托盘）----
if exist "%MAGPIE%" (
    tasklist /FI "IMAGENAME eq Magpie.exe" 2>nul | findstr /I "Magpie.exe" >nul
    if errorlevel 1 (
        echo 正在启动 Magpie 缩放工具（系统托盘）...
        pushd "%ROOT%tools\Magpie"
        start "" "%MAGPIE%" -t
        popd
        timeout /t 1 /nobreak >nul
    ) else (
        echo [提示] Magpie 已在运行，跳过启动。
    )
)

REM ---- 5. 启动客户端 ----
echo 正在启动游戏客户端...
pushd "%CLIENT%"
start "" "%CLIENT%\aLogin.exe"
popd
echo.
echo ==============================================
echo  启动完成！
echo  请在游戏中选择 "漂流幻境" 服务器
echo  账号: WR10002   密码: 123456
if exist "%MAGPIE%" echo  视窗放大: 切到游戏窗口按 Win + Shift + A（Magpie 托盘运行中）
echo  （如需关闭，运行 一键停止.bat）
echo ==============================================
echo.
endlocal