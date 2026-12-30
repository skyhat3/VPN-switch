# Only test the new release window. No start, test-node or save click.
$ErrorActionPreference='Stop'
$exe=Join-Path (Split-Path -Parent $PSScriptRoot) 'VPN-switch.exe'
if (Test-Path -LiteralPath "$env:LOCALAPPDATA\VPN-switch\restore.bin") {throw 'An active recovery record exists. Skipping UI launch.'}
if (Get-Process -Name 'VPN-switch' -ErrorAction SilentlyContinue) {throw 'VPN-switch already running; skipping.'}
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$p=Start-Process -FilePath $exe -PassThru -WindowStyle Hidden
try {
    $clock=[diagnostics.stopwatch]::StartNew()
    do {
        Start-Sleep -Milliseconds 250
        $p.Refresh()
        if ($p.HasExited) { throw "Unexpected exit: $($p.ExitCode)" }
    } until ($p.MainWindowHandle -ne [IntPtr]::Zero -or $clock.Elapsed.TotalSeconds -ge 10)
    if ($p.MainWindowHandle -eq [IntPtr]::Zero) {throw 'No window'}
    $w=[System.Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
    if ($w.Current.ProcessId -ne $p.Id -or $w.Current.Name -ne 'VPN-switch') { throw 'Unexpected window' }
    function FindControl([string]$id) {
        $cond=[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$id)
        return $w.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$cond)
    }
    do {
        Start-Sleep -Milliseconds 200
        $b=FindControl 'Power'
    } until (($b -and $b.Current.IsEnabled) -or $clock.Elapsed.TotalSeconds -ge 17)
    if (!$b -or !$b.Current.IsEnabled) {throw 'Not ready'}
    Write-Output "Release UI ready: $($w.Current.Name); status=$((FindControl 'State').Current.Name); $($b.Current.Name)"
    $message=(FindControl 'Message').Current.Name
    Write-Output "UI status: $message"
    if ($message -notmatch '已读取') {throw 'Failed to import caches'}
    foreach ($id in @('Tab1','Tab3','Tab0','Tab4')) {
        $el=FindControl $id
        $el.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        Write-Output "PASS switch to $($el.Current.Name)"
    }
    Write-Output "PASS clean startup without activating any network changes"
} finally {
    if (!$p.HasExited) {
        # Closing the main window can now leave the process in the tray.
        $invoke=[System.Windows.Automation.InvokePattern]::Pattern
        (FindControl 'Preferences').GetCurrentPattern($invoke).Invoke()
        $deadline=[DateTime]::UtcNow.AddSeconds(6)
        $processCondition=[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$p.Id)
        $exitCondition=[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'ExitNow')
        do {
            Start-Sleep -Milliseconds 100
            $top=[System.Windows.Automation.AutomationElement]::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children,$processCondition)
            foreach ($window in $top) {
                $quit=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$exitCondition)
                if ($quit) {break}
            }
        } until ($quit -or [DateTime]::UtcNow -ge $deadline)
        if (!$quit) {throw "No exit button for test instance: $($p.Id)"}
        $quit.GetCurrentPattern($invoke).Invoke()
        if (!$p.WaitForExit(6500)) {throw "Release test instance still open: $($p.Id)"}
        Write-Output "Released window exit: $($p.ExitCode)"
    }
}
