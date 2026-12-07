@echo off
chcp 65001 >nul
title 漂流幻境一键端 - 停止
setlocal enabledelayedexpansion

echo 正在关闭游戏客户端...
taskkill /IM aLogin.exe /F >nul 2>&1

echo 正在关闭游戏服务端（等待保存角色数据）...
taskkill /IM "Wonderland Private Server.exe" >nul 2>&1
set /a w=0
:wait_srv
tasklist /FI "IMAGENAME eq Wonderland Private Server.exe" 2>nul | find /I "Wonderland Private Server.exe" >nul
if not errorlevel 1 (
    set /a w+=1
    if !w! geq 5 (
        taskkill /IM "Wonderland Private Server.exe" /F >nul 2>&1
        goto stop_db
    )
    timeout /t 1 /nobreak >nul
    goto wait_srv
)

:stop_db
echo 正在安全关闭数据库 (MariaDB)...
pushd "%~dp0mysql\bin"
mysqladmin.exe -h 127.0.0.1 -P 3306 -u root shutdown >nul 2>&1
popd

set /a w=0
:wait_db
tasklist /FI "IMAGENAME eq mysqld.exe" 2>nul | find /I "mysqld.exe" >nul
if not errorlevel 1 (
    set /a w+=1
    if !w! geq 20 (
        echo [警告] 数据库关闭超时，强制结束进程。
        taskkill /IM mysqld.exe /F >nul 2>&1
        goto done
    )
    timeout /t 1 /nobreak >nul
    goto wait_db
)

:done
echo.
echo 全部已安全关闭。可按任意键退出。
endlocal
pause >nul