# Clean-path check: on a separate copy, verify that --restore is a no-op
# when no backup exists. A mock IProxy covers all actual writes in Tests.exe.
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath "$env:LOCALAPPDATA\VPN-switch\restore.bin"){throw 'Live backup detected. Not testing.'}
if(Get-Process -Name 'VPN-switch' -ErrorAction SilentlyContinue){throw 'Application already running. Skipping.'}
$root=Split-Path -Parent $PSScriptRoot
$copy=Join-Path $root 'checks\restore-copy'
[void](New-Item -ItemType Directory -Force -Path $copy)
foreach($name in @('VPN-switch.exe','恢复系统代理.cmd')) {
    Copy-Item -LiteralPath (Join-Path $root $name) -Destination $copy -Force
    if((Get-FileHash -LiteralPath (Join-Path $root $name)).Hash -ne (Get-FileHash -LiteralPath (Join-Path $copy $name)).Hash){throw 'Copy mismatch'}
}
$reg='HKCU:\Software\Microsoft\Windows\CurrentVersion\Internet Settings'
function Snapshot { (Get-ItemProperty -LiteralPath $reg | Select-Object ProxyEnable,ProxyServer,ProxyOverride,AutoConfigURL | ConvertTo-Json -Compress) }
$before=Snapshot
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$p=Start-Process -FilePath (Join-Path $copy '恢复系统代理.cmd') -PassThru -WorkingDirectory $copy -WindowStyle Hidden
$watch=[diagnostics.stopwatch]::StartNew()
do {
    Start-Sleep -Milliseconds 200
    $q=Get-Process 'VPN-switch' -ErrorAction SilentlyContinue |Where-Object { $_.Path -eq (Join-Path $copy 'VPN-switch.exe') -and $_.MainWindowHandle -ne [IntPtr]::Zero }| Select-Object -First 1
}until ($q -or $watch.Elapsed.TotalSeconds -gt 10)
if(!$q){throw 'No restoration prompt from copy'}
try {
    $w=[System.Windows.Automation.AutomationElement]::FromHandle($q.MainWindowHandle)
    $els=$w.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition)
    $msg=$els | ForEach-Object {$_.Current.Name} | Where-Object {$_ -like '没有待恢复*'} |Select-Object -First 1
    if(!$msg){throw 'Restore guard message missing'}
    "PASS recovery copy: $msg"
} finally {
    [void]$q.CloseMainWindow()
    if(!$p.WaitForExit(5000)){throw 'Recovery check has not exited'}
}
if($before -ne (Snapshot)){throw 'Proxy changed'}
"PASS system settings unchanged. Exit=$($p.ExitCode)"
