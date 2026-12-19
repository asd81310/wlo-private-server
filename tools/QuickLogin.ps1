# WLO Quick Login Launcher (PowerShell 5.1 + WinForms)
# Stores accounts locally in client\user\SavedAccounts.json (gitignored under /client/)

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class Win32Focus {
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
}
"@

$script:RootDir = Split-Path -Parent $PSScriptRoot
$script:ClientDir = Join-Path $script:RootDir "client"
$script:ClientExe = Join-Path $script:ClientDir "aLogin.exe"
$script:UserDir = Join-Path $script:ClientDir "user"
$script:AccountListPath = Join-Path $script:UserDir "AccountList.dat"
$script:SavedAccountsPath = Join-Path $script:UserDir "SavedAccounts.json"

function Load-SavedAccounts {
    $list = New-Object System.Collections.ArrayList
    if (Test-Path $script:SavedAccountsPath) {
        try {
            $raw = Get-Content -Path $script:SavedAccountsPath -Raw -Encoding UTF8
            if (-not [string]::IsNullOrWhiteSpace($raw)) {
                $parsed = $raw | ConvertFrom-Json
                if ($parsed -is [System.Array]) {
                    foreach ($item in $parsed) {
                        if ($item.username) {
                            [void]$list.Add([PSCustomObject]@{
                                username = [string]$item.username
                                password = [string]$item.password
                            })
                        }
                    }
                } elseif ($parsed -and $parsed.username) {
                    [void]$list.Add([PSCustomObject]@{
                        username = [string]$parsed.username
                        password = [string]$parsed.password
                    })
                }
            }
        } catch {
            [System.Windows.Forms.MessageBox]::Show("讀取 SavedAccounts.json 失敗: $($_.Exception.Message)", "錯誤") | Out-Null
        }
    } elseif (Test-Path $script:AccountListPath) {
        # Bootstrap from existing aLogin AccountList.dat
        $lines = Get-Content -Path $script:AccountListPath -ErrorAction SilentlyContinue
        $seen = @{}
        foreach ($ln in $lines) {
            $u = $ln.Trim()
            if ($u.Length -gt 0 -and -not $seen.ContainsKey($u.ToLowerInvariant())) {
                $seen[$u.ToLowerInvariant()] = $true
                [void]$list.Add([PSCustomObject]@{
                    username = $u
                    password = ""
                })
            }
        }
    }
    return $list
}

function Save-SavedAccounts($accounts) {
    if (-not (Test-Path $script:UserDir)) {
        New-Item -ItemType Directory -Path $script:UserDir -Force | Out-Null
    }
    $arr = @()
    foreach ($a in $accounts) {
        $arr += [PSCustomObject]@{
            username = [string]$a.username
            password = [string]$a.password
        }
    }
    $json = ConvertTo-Json -InputObject $arr -Depth 3
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($script:SavedAccountsPath, $json, $utf8NoBom)

    # Also keep client\user\AccountList.dat synced with saved usernames
    $names = @()
    foreach ($a in $accounts) {
        if (-not [string]::IsNullOrWhiteSpace($a.username)) {
            $names += [string]$a.username
        }
    }
    if ($names.Count -gt 0) {
        [System.IO.File]::WriteAllText($script:AccountListPath, (($names -join "`r`n") + "`r`n"), [System.Text.Encoding]::ASCII)
    }
}

function Escape-SendKeys([string]$text) {
    if ($null -eq $text) { return "" }
    $sb = New-Object System.Text.StringBuilder
    for ($i = 0; $i -lt $text.Length; $i++) {
        $ch = $text[$i]
        if ('+^%~(){}[]'.IndexOf($ch) -ge 0) {
            [void]$sb.Append('{').Append($ch).Append('}')
        } else {
            [void]$sb.Append($ch)
        }
    }
    return $sb.ToString()
}

function Find-AccountIndex($accounts, [string]$username) {
    $norm = $username.Trim().ToLowerInvariant()
    for ($i = 0; $i -lt $accounts.Count; $i++) {
        if ($accounts[$i].username.Trim().ToLowerInvariant() -eq $norm) {
            return $i
        }
    }
    return -1
}

$script:Accounts = Load-SavedAccounts

# Build WinForms UI
[System.Windows.Forms.Application]::EnableVisualStyles()
$form = New-Object System.Windows.Forms.Form
$form.Text = "WLO 快速登入器"
$form.Size = New-Object System.Drawing.Size(370, 315)
$form.StartPosition = "CenterScreen"
$form.FormBorderStyle = "FixedDialog"
$form.MaximizeBox = $false
$form.TopMost = $true
$form.Font = New-Object System.Drawing.Font("Microsoft JhengHei UI", 9.5)

$lblSaved = New-Object System.Windows.Forms.Label
$lblSaved.Text = "記憶帳號："
$lblSaved.Location = New-Object System.Drawing.Point(16, 18)
$lblSaved.Size = New-Object System.Drawing.Size(80, 24)
$form.Controls.Add($lblSaved)

$cmbSaved = New-Object System.Windows.Forms.ComboBox
$cmbSaved.Location = New-Object System.Drawing.Point(100, 15)
$cmbSaved.Size = New-Object System.Drawing.Size(240, 26)
$cmbSaved.DropDownStyle = "DropDownList"
$form.Controls.Add($cmbSaved)

$lblUser = New-Object System.Windows.Forms.Label
$lblUser.Text = "帳號："
$lblUser.Location = New-Object System.Drawing.Point(16, 56)
$lblUser.Size = New-Object System.Drawing.Size(80, 24)
$form.Controls.Add($lblUser)

$txtUser = New-Object System.Windows.Forms.TextBox
$txtUser.Location = New-Object System.Drawing.Point(100, 53)
$txtUser.Size = New-Object System.Drawing.Size(240, 26)
$form.Controls.Add($txtUser)

$lblPass = New-Object System.Windows.Forms.Label
$lblPass.Text = "密碼："
$lblPass.Location = New-Object System.Drawing.Point(16, 92)
$lblPass.Size = New-Object System.Drawing.Size(80, 24)
$form.Controls.Add($lblPass)

$txtPass = New-Object System.Windows.Forms.TextBox
$txtPass.Location = New-Object System.Drawing.Point(100, 89)
$txtPass.Size = New-Object System.Drawing.Size(185, 26)
$txtPass.UseSystemPasswordChar = $true
$form.Controls.Add($txtPass)

$chkShowPass = New-Object System.Windows.Forms.CheckBox
$chkShowPass.Text = "顯示"
$chkShowPass.Location = New-Object System.Drawing.Point(292, 91)
$chkShowPass.Size = New-Object System.Drawing.Size(55, 24)
$form.Controls.Add($chkShowPass)

$btnAddNew = New-Object System.Windows.Forms.Button
$btnAddNew.Text = "新增帳號"
$btnAddNew.Location = New-Object System.Drawing.Point(16, 128)
$btnAddNew.Size = New-Object System.Drawing.Size(102, 28)
$form.Controls.Add($btnAddNew)

$btnUpdate = New-Object System.Windows.Forms.Button
$btnUpdate.Text = "更新密碼"
$btnUpdate.Location = New-Object System.Drawing.Point(126, 128)
$btnUpdate.Size = New-Object System.Drawing.Size(102, 28)
$form.Controls.Add($btnUpdate)

$btnDelete = New-Object System.Windows.Forms.Button
$btnDelete.Text = "刪除帳號"
$btnDelete.Location = New-Object System.Drawing.Point(238, 128)
$btnDelete.Size = New-Object System.Drawing.Size(102, 28)
$form.Controls.Add($btnDelete)

$chkAutoEnter = New-Object System.Windows.Forms.CheckBox
$chkAutoEnter.Text = "填入後自動按 Enter 登入"
$chkAutoEnter.Checked = $true
$chkAutoEnter.Location = New-Object System.Drawing.Point(16, 168)
$chkAutoEnter.Size = New-Object System.Drawing.Size(200, 24)
$form.Controls.Add($chkAutoEnter)

$chkTopMost = New-Object System.Windows.Forms.CheckBox
$chkTopMost.Text = "視窗置頂"
$chkTopMost.Checked = $true
$chkTopMost.Location = New-Object System.Drawing.Point(238, 168)
$chkTopMost.Size = New-Object System.Drawing.Size(102, 24)
$form.Controls.Add($chkTopMost)

$btnLaunch = New-Object System.Windows.Forms.Button
$btnLaunch.Text = "啟動遊戲"
$btnLaunch.Location = New-Object System.Drawing.Point(16, 200)
$btnLaunch.Size = New-Object System.Drawing.Size(115, 36)
$form.Controls.Add($btnLaunch)

$btnFillLogin = New-Object System.Windows.Forms.Button
$btnFillLogin.Text = "一鍵填入帳密並登入"
$btnFillLogin.Location = New-Object System.Drawing.Point(140, 200)
$btnFillLogin.Size = New-Object System.Drawing.Size(200, 36)
$btnFillLogin.BackColor = [System.Drawing.Color]::FromArgb(46, 134, 193)
$btnFillLogin.ForeColor = [System.Drawing.Color]::White
$btnFillLogin.FlatStyle = "Flat"
$form.Controls.Add($btnFillLogin)

$lblStatus = New-Object System.Windows.Forms.Label
$lblStatus.Text = "提示：進入遊戲登入畫面（游標在帳號欄）後點「一鍵填入」即可。"
$lblStatus.Location = New-Object System.Drawing.Point(16, 246)
$lblStatus.Size = New-Object System.Drawing.Size(330, 30)
$lblStatus.ForeColor = [System.Drawing.Color]::DimGray
$form.Controls.Add($lblStatus)

function Refresh-Combo([string]$selectUsername) {
    $cmbSaved.Items.Clear()
    foreach ($a in $script:Accounts) {
        [void]$cmbSaved.Items.Add($a.username)
    }
    if ($cmbSaved.Items.Count -gt 0) {
        $idx = 0
        if (-not [string]::IsNullOrWhiteSpace($selectUsername)) {
            $found = Find-AccountIndex $script:Accounts $selectUsername
            if ($found -ge 0) { $idx = $found }
        }
        $cmbSaved.SelectedIndex = $idx
    } else {
        $txtUser.Text = ""
        $txtPass.Text = ""
    }
}

$cmbSaved.Add_SelectedIndexChanged({
    $idx = $cmbSaved.SelectedIndex
    if ($idx -ge 0 -and $idx -lt $script:Accounts.Count) {
        $txtUser.Text = $script:Accounts[$idx].username
        $txtPass.Text = $script:Accounts[$idx].password
        if ([string]::IsNullOrEmpty($txtPass.Text)) {
            $lblStatus.Text = "此帳號尚未設定密碼，輸入密碼後按「更新密碼」即可記憶。"
        } else {
            $lblStatus.Text = "已自動帶入帳號與密碼，點「一鍵填入帳密並登入」即可。"
        }
    }
})

$chkShowPass.Add_CheckedChanged({
    $txtPass.UseSystemPasswordChar = (-not $chkShowPass.Checked)
})

$chkTopMost.Add_CheckedChanged({
    $form.TopMost = $chkTopMost.Checked
})

$btnAddNew.Add_Click({
    $u = $txtUser.Text.Trim()
    $p = $txtPass.Text
    if ($u.Length -lt 4 -or $u.Length -gt 14) {
        [System.Windows.Forms.MessageBox]::Show("帳號長度須為 4～14 字元。", "格式錯誤") | Out-Null
        return
    }
    if ($p.Length -lt 4 -or $p.Length -gt 14) {
        [System.Windows.Forms.MessageBox]::Show("密碼長度須為 4～14 字元。", "格式錯誤") | Out-Null
        return
    }
    # Enforce no duplicate accounts (case-insensitive)
    if ((Find-AccountIndex $script:Accounts $u) -ge 0) {
        [System.Windows.Forms.MessageBox]::Show("帳號 '$u' 已存在，不可重複新增！`r`n若要修改密碼請按「更新密碼」。", "帳號重複") | Out-Null
        return
    }
    [void]$script:Accounts.Add([PSCustomObject]@{ username = $u; password = $p })
    Save-SavedAccounts $script:Accounts
    Refresh-Combo $u
    $lblStatus.Text = "已新增並記憶帳號：$u"
})

$btnUpdate.Add_Click({
    $u = $txtUser.Text.Trim()
    $p = $txtPass.Text
    if ($u.Length -lt 4 -or $u.Length -gt 14 -or $p.Length -lt 4 -or $p.Length -gt 14) {
        [System.Windows.Forms.MessageBox]::Show("帳號與密碼長度皆須為 4～14 字元。", "格式錯誤") | Out-Null
        return
    }
    $idx = Find-AccountIndex $script:Accounts $u
    if ($idx -lt 0) {
        [System.Windows.Forms.MessageBox]::Show("找不到帳號 '$u'，請改按「新增帳號」。", "查無帳號") | Out-Null
        return
    }
    $script:Accounts[$idx].password = $p
    Save-SavedAccounts $script:Accounts
    Refresh-Combo $u
    $lblStatus.Text = "已更新帳號 '$u' 的記憶密碼。"
})

$btnDelete.Add_Click({
    $idx = $cmbSaved.SelectedIndex
    if ($idx -lt 0 -or $idx -ge $script:Accounts.Count) { return }
    $u = $script:Accounts[$idx].username
    $res = [System.Windows.Forms.MessageBox]::Show("確定要從記憶清單移除帳號 '$u' 嗎？（不會刪除伺服器資料庫角色）", "確認刪除", "YesNo")
    if ($res -eq "Yes") {
        $script:Accounts.RemoveAt($idx)
        Save-SavedAccounts $script:Accounts
        Refresh-Combo ""
        $lblStatus.Text = "已從記憶清單移除帳號：$u"
    }
})

$btnLaunch.Add_Click({
    if (-not (Test-Path $script:ClientExe)) {
        [System.Windows.Forms.MessageBox]::Show("找不到客戶端：$script:ClientExe", "錯誤") | Out-Null
        return
    }
    Start-Process -FilePath $script:ClientExe -WorkingDirectory $script:ClientDir
    $lblStatus.Text = "已啟動 aLogin.exe，進入登入畫面後點「一鍵填入帳密並登入」。"
})

$btnFillLogin.Add_Click({
    $u = $txtUser.Text.Trim()
    $p = $txtPass.Text
    if ([string]::IsNullOrWhiteSpace($u) -or [string]::IsNullOrEmpty($p)) {
        [System.Windows.Forms.MessageBox]::Show("請先選擇帳號並確認已設定密碼。", "資料不完整") | Out-Null
        return
    }
    $procs = Get-Process -Name "aLogin" -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne [IntPtr]::Zero }
    if (-not $procs) {
        $lblStatus.Text = "偵測不到 aLogin.exe，正在為你啟動遊戲..."
        if (Test-Path $script:ClientExe) {
            Start-Process -FilePath $script:ClientExe -WorkingDirectory $script:ClientDir
        }
        return
    }
    $target = $procs | Select-Object -First 1
    $hwnd = $target.MainWindowHandle
    if ([Win32Focus]::IsIconic($hwnd)) {
        [Win32Focus]::ShowWindow($hwnd, 9) | Out-Null
    }
    [Win32Focus]::SetForegroundWindow($hwnd) | Out-Null
    Start-Sleep -Milliseconds 180

    $escUser = Escape-SendKeys $u
    $escPass = Escape-SendKeys $p
    [System.Windows.Forms.SendKeys]::SendWait("^a{BACKSPACE}")
    Start-Sleep -Milliseconds 40
    [System.Windows.Forms.SendKeys]::SendWait($escUser)
    Start-Sleep -Milliseconds 60
    [System.Windows.Forms.SendKeys]::SendWait("{TAB}")
    Start-Sleep -Milliseconds 60
    [System.Windows.Forms.SendKeys]::SendWait("^a{BACKSPACE}")
    Start-Sleep -Milliseconds 40
    [System.Windows.Forms.SendKeys]::SendWait($escPass)
    if ($chkAutoEnter.Checked) {
        Start-Sleep -Milliseconds 80
        [System.Windows.Forms.SendKeys]::SendWait("{ENTER}")
    }
    $lblStatus.Text = "已送出帳密（$u）至遊戲視窗！"
})

Refresh-Combo ""
[void]$form.ShowDialog()
