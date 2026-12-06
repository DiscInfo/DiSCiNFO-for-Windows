# GUI smoke test (runs in the interactive session via run-interactive.ps1 on a Windows test machine):
# opens a disc, scans it, opens the report and the settings, screenshots each step.
param([Parameter(Mandatory)][string]$Exe, [Parameter(Mandatory)][string]$Disc,
      [Parameter(Mandatory)][string]$OutDir, [int]$ScanTimeoutSec = 900)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
New-Item -ItemType Directory -Force $OutDir | Out-Null
$log = Join-Path $OutDir "gui-test.log"
function Log($m) { "$(Get-Date -Format HH:mm:ss) $m" | Add-Content $log }
function Shot($name) {
    $b = [System.Windows.Forms.SystemInformation]::VirtualScreen
    $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($b.Left, $b.Top, 0, 0, $bmp.Size)
    $bmp.Save((Join-Path $OutDir "$name.png"), [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose(); Log "shot $name"
}
$root = [System.Windows.Automation.AutomationElement]::RootElement
$TS = [System.Windows.Automation.TreeScope]
$AE = [System.Windows.Automation.AutomationElement]
function Find($parent, $name, $scope = $TS::Descendants) {
    $c = New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, $name)
    return $parent.FindFirst($scope, $c)
}
function WaitFor($parent, $name, $sec = 60, $scope = $TS::Descendants) {
    for ($i = 0; $i -lt $sec * 2; $i++) { $e = Find $parent $name $scope; if ($e) { return $e }; Start-Sleep -Milliseconds 500 }
    throw "not found: $name"
}
Add-Type -Namespace W -Name U -MemberDefinition '[DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);'
# WinForms buttons show up as panes without InvokePattern: click them with BM_CLICK
function Button($parent, $name) { return Find $parent $name }
function Click($e) { if (-not $e) { throw "Click: element missing" }; [W.U]::PostMessage([IntPtr]$e.Current.NativeWindowHandle, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }

# another window of the process (dialogs owned by the main window sit below it in the UIA tree)
function OtherWindow() {
    $c = New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::Window)
    foreach ($w in $main.FindAll($TS::Children, $c)) { return $w }
    foreach ($w in $root.FindAll($TS::Children, [System.Windows.Automation.Condition]::TrueCondition)) {
        if ($w.Current.ProcessId -eq $p.Id -and $w.Current.Name -ne $mainName) { return $w }
    }
    return $null
}

Remove-Item $log -ErrorAction SilentlyContinue
$p = Start-Process -FilePath $Exe -ArgumentList "`"$Disc`"" -PassThru
try {
    $main = $null
    for ($i = 0; $i -lt 120 -and -not $main; $i++) {
        $c = New-Object System.Windows.Automation.PropertyCondition($AE::ProcessIdProperty, $p.Id)
        $main = $root.FindFirst($TS::Children, $c); if (-not $main) { Start-Sleep -Milliseconds 500 }
    }
    if (-not $main) { throw "main window not found" }
    $mainName = $main.Current.Name
    Log "main window up"
    $scan = WaitFor $main "Scan Bitrates" 60
    for ($i = 0; $i -lt 120 -and -not $scan.Current.IsEnabled; $i++) { Start-Sleep -Milliseconds 500 }
    Start-Sleep 1; Shot "1-opened"
    Click (Button $main "Select All"); Start-Sleep 1
    Click $scan; Log "scan started"
    Start-Sleep 3; Shot "2-scanning"
    $t = 0
    while ($t -lt $ScanTimeoutSec) {
        $dlg = OtherWindow
        if ($dlg) { Start-Sleep 1; Shot "3-scan-finished-dialog"; Log "dialog: $($dlg.Current.Name)"; $ok = Button $dlg "OK"; if ($ok) { Click $ok }; break }
        $sb = Find $main "Scan Bitrates"; if ($sb -and $sb.Current.IsEnabled -and $t -gt 5) { break }
        Start-Sleep 1; $t++
    }
    Log "scan done after ~$t s"
    Start-Sleep 1; Shot "4-scanned"
    Click (Button $main "View Report...")
    Start-Sleep 5
    $rep = OtherWindow
    if ($rep) { [System.Windows.Forms.SendKeys]::SendWait("^{HOME}") }
    Shot "5-report"; Log "report window: $($rep.Current.Name)"
    if ($rep) {
        Click (Button $rep "Generate Chart...")
        Start-Sleep 6; Shot "5b-chart"
        $c = New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::Window)
        $chart = $null
        foreach ($w in $root.FindAll($TS::Children, [System.Windows.Automation.Condition]::TrueCondition)) {
            if ($w.Current.ProcessId -eq $p.Id -and $w.Current.Name -ne $mainName -and $w.Current.Name -ne $rep.Current.Name) { $chart = $w }
        }
        if (-not $chart) { foreach ($w in $rep.FindAll($TS::Children, $c)) { $chart = $w } }
        Log "chart window: $($chart.Current.Name)"
        if ($chart) { $chart.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() }
        Start-Sleep 1
        $rep.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
    }
    Start-Sleep 1
    Click (Button $main "Settings...")
    Start-Sleep 2; Shot "6-settings"
    $w = OtherWindow; if ($w) { Click (Button $w "Cancel") }
    Log "done"
} catch { Log "ERROR: $_"; Shot "error" }
finally { Start-Sleep 1; if (-not $p.HasExited) { $p.Kill() } }
