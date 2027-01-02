# Interactive Windows x64 smoke test. Run with a playing wallpaper and pause-on-cover enabled.
param([Parameter(Mandatory)][int]$MainProcessId)
$ErrorActionPreference = 'Stop'
if ([IntPtr]::Size -ne 8) { throw 'Use 64-bit PowerShell' }
Add-Type -AssemblyName System.Windows.Forms
Add-Type 'using System;using System.Runtime.InteropServices;public class MemTest { [DllImport("psapi.dll")]public static extern bool GetProcessMemoryInfo(IntPtr p, long[] b,int n);[DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow(); }'
$main = Get-Process -Id $MainProcessId
if ($main.ProcessName -ne 'DeskWidgets') { throw 'Expected DeskWidgets' }
$a=New-Object Windows.Forms.Form
$b=New-Object Windows.Forms.Form
$a.WindowState='Maximized'
    $a.BackColor='MidnightBlue'
    $a.Text='DeskWidgets RAM testi'
    $b.Text='Odak testi'
$buf=New-Object long[] 12
function Measure-Phase($label,$n,$window){
$v=for($i=0;$i -lt $n;$i++){
[Windows.Forms.Application]::DoEvents()
if(![MemTest]::GetProcessMemoryInfo($main.Handle,$buf,96)){throw 'mem'}
$main.Refresh()
[pscustomobject]@{phase=$label;focus=([MemTest]::GetForegroundWindow() -eq $window.Handle);ram=[math]::Round($buf[10]/1MB,1);commit=[math]::Round($main.PrivateMemorySize64/1MB,1);threads=$main.Threads.Count}
Start-Sleep -Milliseconds 100}
if ($v.focus -contains $false -or $v.ram -contains 0) { throw 'Invalid sample or focus lost' }
$script:phases[$label] = $v
"$label focus=$(@($v|Where-Object focus).Count)/$n end=$($v[-1].ram) peak=$(($v.ram|Measure-Object -Maximum).Maximum) commit=$(($v.commit|Measure-Object -Maximum).Maximum) threads=$($v[-1].threads)"}
$phases = @{}
try {
    $a.Show()
    $a.Activate()
    Measure-Phase covered 170 $a
    $b.Show()
    $b.Activate()
    Measure-Phase popup 40 $b
    $b.Hide()
    $a.Activate()
    Measure-Phase coveredAgain 140 $a
} finally {
    $b.Dispose()
    $a.Dispose()
}
$delta = ($phases.popup.ram | Measure-Object -Maximum).Maximum - $phases.covered[-1].ram
if ($delta -gt 64) { throw "Popup reactivation suspected (+$delta MiB)" }
