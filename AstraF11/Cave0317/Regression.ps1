# The ten Control Center suites. Each suite has its own build and output folder, so they run at the same time.
$ErrorActionPreference="Stop"
Set-Location $PSScriptRoot
if(Test-Path tests/obj){throw 'tests/obj would be compiled into the separate builds; remove it first'}
$ev="../../logs/2026-12-23-gi0317/rerun-$(Get-Date -Format yyyyMMddHHmmssfff)"
New-Item -ItemType Directory $ev | Out-Null
$ev=(Resolve-Path $ev).Path; $w=[IO.Directory]::CreateTempSubdirectory('phx-reg').FullName
try{
$r='Test','FoundationTests','HighlightTests','SoftnessTests','IntensityTests','AdvancedTests','GraphicsTests','SpotRegressionTests','SpotPageMatrix','SpotIntegrationTests' | ForEach-Object -Parallel {
  $t=$_; $d="$using:w/$t"
  $b=dotnet build "$using:PSScriptRoot/tests" -c Release "-p:StartupObject=$t" "-p:BaseIntermediateOutputPath=$d/obj/" "-p:OutputPath=$d/bin/" -nodeReuse:false
  $c=$LASTEXITCODE; $n=($b -match 'Warning\(s\)') -join ''; $b | Set-Content "$using:ev/$t-build.txt"
  if($c){"FAIL $t build"}else{
    dotnet "$d/bin/Foundation.dll" *> "$using:ev/$t.txt"
    "$(if($LASTEXITCODE){'FAIL'}else{'ok'}) $t |$n | $(Get-Content "$using:ev/$t.txt" | Select-Object -Last 1)" }
} -ThrottleLimit 4
}finally{Remove-Item -Recurse -Force $w}
$r; if($r -match '^FAIL'){throw 'regression'}
$ev
