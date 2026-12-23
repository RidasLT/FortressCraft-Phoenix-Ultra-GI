# Eye Adaptation, Natural Vision and live tuning tests. Independent processes, 4 at a time.
# -Kit: folder built by Gpu/Exposure.ps1. -Lut: folder built by Gpu/Lut.ps1 (Unity's kernels and D3D11 runners). -Out: log folder.
param([Parameter(Mandatory)][string]$Kit,[Parameter(Mandatory)][string]$Lut,[Parameter(Mandatory)][string]$Out)
$ErrorActionPreference='Stop'
New-Item -ItemType Directory -Force $Out | Out-Null
$Out=(Resolve-Path $Out).Path; $Kit=(Resolve-Path $Kit).Path; $Lut=(Resolve-Path $Lut).Path
dotnet build "$PSScriptRoot/EyeTests.csproj" -c Release --no-incremental *> "$Out/build.txt"; if($LASTEXITCODE){throw 'eye tests build'}
$dll="$PSScriptRoot/bin/Release/net10.0/EyeTests.dll"
$codes=@(@('cpu'),@('gpu','1',$Kit),@('gpu','2',$Kit),@('gpu','3',$Kit),@('gpu','4',$Kit),@('gpu','5',$Kit),@('vision'),@('lut','NONE_SRGB_FLOAT',$Lut,$Kit),@('lut','NEUTRAL_SRGB_FLOAT',$Lut,$Kit),@('lut','ACES_APPROX_SRGB_FLOAT',$Lut,$Kit),@('lut','ACES_FULL_ACESCG_FLOAT',$Lut,$Kit),@('lut','ACES_APPROX_SRGB_HALF16',$Lut,$Kit),@('lut','ACES_FULL_ACESCG_HALF16',$Lut,$Kit)) | ForEach-Object -Parallel {
  $a=$_; $f="$using:Out/$($a[0])$(if($a.Count -gt 1){$a[1]}).txt"; dotnet $using:dll @a *> $f; "$([IO.Path]::GetFileName($f)) exit=$LASTEXITCODE" } -ThrottleLimit 4
$t=Get-ChildItem $Out -Filter *.txt | Where-Object Name -ne 'build.txt' | ForEach-Object {Get-Content $_}
$codes; $t -match '^FAIL '
"TOTAL pass=$(($t -match '^TOTAL' | ForEach-Object {[int]($_ -replace '.*pass=(\d+).*','$1')} | Measure-Object -Sum).Sum) fail=$(($t -match '^TOTAL' | ForEach-Object {[int]($_ -replace '.*fail=(\d+).*','$1')} | Measure-Object -Sum).Sum)"
