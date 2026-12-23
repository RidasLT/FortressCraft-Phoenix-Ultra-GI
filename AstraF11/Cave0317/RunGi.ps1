# GI regression of 0.3.17: unchanged 0.3.13-gi shaders. Acceptance sections run as separate processes, 6 at a time.
# Sections that report GPU milliseconds (11, 13) run alone afterwards, so parallel work cannot distort them.
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$log=(Resolve-Path '../../logs/2026-12-23-gi0317').Path; $final="$log/gi"
if(Test-Path $final){throw "$final exists"}
New-Item -ItemType Directory $final | Out-Null
./Shaders.ps1 *> "$final/shaders-console.txt"
$dx=(Get-ChildItem $log -Directory -Filter 'rerun-*' | Sort-Object Name | Select-Object -Last 1).FullName
Move-Item $dx "$final/shaders"; $dx="$final/shaders"
$old=(Resolve-Path '../../logs/2026-12-23-gi0313/final/shaders').Path
$diff=@(Get-ChildItem $dx -Filter *.dxbc | Where-Object {(Get-FileHash $_).Hash -ne (Get-FileHash "$old/$($_.Name)").Hash})
"dxbc files $((Get-ChildItem $dx -Filter *.dxbc).Count), different from 0.3.13: $($diff.Count)" | Set-Content "$final/dxbc-compare.txt"
dotnet build Acceptance -c Release --no-incremental *> "$final/acceptance-build.txt"; if($LASTEXITCODE){throw 'acceptance build'}
dotnet build Diagnose -c Release --no-incremental *> "$final/diagnose-build.txt"; if($LASTEXITCODE){throw 'diagnose build'}
$exe=(Resolve-Path Reference/GpuHarness/bin/GpuHarness.exe).Path
$l=(Resolve-Path '../../logs').Path
$prev="$l/2026-12-23-gi039/dxbc-0.3.8","$l/2026-12-23-gi0310/baseline","$l/2026-12-23-gi0311/final","$l/2026-12-23-gi0312/final/shaders"
$acc=(Resolve-Path Acceptance/bin/Release/net10.0/Acceptance.dll).Path
$run={ param($n)
  $env:PHX_ACCEPTANCE_ONLY="$n"; $o="$using:final/acceptance/s$n"; $w="$using:final/work/s$n"
  New-Item -ItemType Directory -Force $o,$w | Out-Null
  dotnet $using:acc $using:exe $using:dx $w $o @using:prev *> "$o/console.txt"; "$n exit=$LASTEXITCODE" }
$par=1..17 | Where-Object {$_ -notin 11,13}
$jobs=$par | ForEach-Object -Parallel { $n=$_
  $env:PHX_ACCEPTANCE_ONLY="$n"; $o="$using:final/acceptance/s$n"; $w="$using:final/work/s$n"
  New-Item -ItemType Directory -Force $o,$w | Out-Null
  $p=$using:prev
  $psi=[Diagnostics.ProcessStartInfo]::new('dotnet'); foreach($a in @($using:acc,$using:exe,$using:dx,$w,$o)+$p){$psi.ArgumentList.Add($a)}
  $psi.Environment['PHX_ACCEPTANCE_ONLY']="$n"; $psi.RedirectStandardOutput=$true; $psi.WorkingDirectory=$using:PSScriptRoot
  $x=[Diagnostics.Process]::Start($psi); $t=$x.StandardOutput.ReadToEnd(); $x.WaitForExit(); $t | Set-Content "$o/console.txt"
  "section $n exit=$($x.ExitCode)" } -ThrottleLimit 6
foreach($n in 11,13){ $env:PHX_ACCEPTANCE_ONLY="$n"; $o="$final/acceptance/s$n"; $w="$final/work/s$n"; New-Item -ItemType Directory -Force $o,$w | Out-Null
  dotnet $acc $exe $dx $w $o @prev *> "$o/console.txt"; $jobs+="section $n exit=$LASTEXITCODE" }
$env:PHX_ACCEPTANCE_ONLY=$null
New-Item -ItemType Directory -Force "$final/work/diag" | Out-Null
dotnet Diagnose/bin/Release/net10.0/Diagnose.dll $exe $dx "$final/work/diag" "$final/diagnose.txt" *> "$final/diagnose-console.txt"; $jobs+="diagnose exit=$LASTEXITCODE"
$all=Get-ChildItem "$final/acceptance" -Recurse -Filter console.txt | ForEach-Object {Get-Content $_}
$jobs+="ACCEPTANCE pass=$(@($all -match '^PASS ').Count) fail=$(@($all -match '^FAIL ').Count)"
$jobs+="DIAGNOSE "+(Get-Content "$final/diagnose-console.txt" | Select-String '^TOTAL')
$jobs+="SHADERS "+(Get-Content "$final/shaders-console.txt" | Select-String 'reference: ')
$jobs+="SHADERS pass=$(@((Get-Content "$final/shaders-console.txt") -match '^PASS ').Count) fail=$(@((Get-Content "$final/shaders-console.txt") -match '^FAIL ').Count)"
Remove-Item -Recurse -Force "$final/work"
$jobs | Set-Content "$final/SUMMARY.txt"; $jobs
