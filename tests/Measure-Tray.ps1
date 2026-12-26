param([int]$TargetPid, [int]$Seconds=60)
$ErrorActionPreference='Stop'
$start=Get-Process -Id $TargetPid
$startCPU=$start.TotalProcessorTime.TotalMilliseconds
$clk=[Diagnostics.Stopwatch]::StartNew()
$stats=for ($i=0;$i -lt $Seconds;$i++) {
 Start-Sleep -Seconds 1
 $p=Get-Process -Id $TargetPid
 [pscustomobject]@{Working=$p.WorkingSet64/1MB;Private=$p.PrivateMemorySize64/1MB;Visible=($p.MainWindowHandle -ne 0)}
}
$cpu=$p.TotalProcessorTime.TotalMilliseconds-$startCPU
$elapsed=$clk.Elapsed.TotalSeconds
[pscustomobject]@{ProcessName=$p.Name;Sec=[Math]::Round($elapsed,2);CpuMs=$cpu;CpuTotalPercent=[Math]::Round($cpu/10/$elapsed/[Environment]::ProcessorCount,5);LogicalProcessors=[Environment]::ProcessorCount;WorkingMiB=[Math]::Round(($stats.Working | Measure-Object -Average).Average,2);PrivateMiB=[Math]::Round(($stats.Private | Measure-Object -Average).Average,2);Visible=[bool]($stats.Visible -contains $true)} | ConvertTo-Json
