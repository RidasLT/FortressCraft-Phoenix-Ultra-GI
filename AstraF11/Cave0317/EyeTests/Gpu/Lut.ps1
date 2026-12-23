# Compiles Unity's own HDRP 17.2 LutBuilder3D.compute (from the local package cache, never copied into the project) for the
# tonemappers the menu offers, and the small D3D11 runner. Usage: ./Lut.ps1 -Out <dir>
param([Parameter(Mandatory)][string]$Out)
$ErrorActionPreference='Stop'
$cache=(Resolve-Path "$PSScriptRoot/../../../../build/Cave0313Builder/Library/PackageCache").Path
New-Item -ItemType Directory -Force "$Out/inc/Packages" | Out-Null
$Out=(Resolve-Path $Out).Path
foreach($n in 'core','high-definition','high-definition-config'){
  $link="$Out/inc/Packages/com.unity.render-pipelines.$n"
  if(!(Test-Path $link)){New-Item -ItemType Junction -Path $link -Target (Get-ChildItem $cache -Directory -Filter "com.unity.render-pipelines.$n@*")[0].FullName | Out-Null}
}
@'
#define SHADER_API_D3D11 1
#define SHADER_STAGE_COMPUTE 1
#define UNITY_VERSION 60000207
#define SHADER_TARGET 50
#define UNITY_COMPILER_HLSL 1
#define SHADER_AVAILABLE_RANDOMWRITE 1
#ifdef HALF16
#define UNITY_UNIFIED_SHADER_PRECISION_MODEL 1
#endif
#include "Packages/com.unity.render-pipelines.high-definition/Runtime/PostProcessing/Shaders/LutBuilder3D.compute"
'@ | Set-Content "$Out/lut.c"
$vc='C:\Program Files (x86)\Microsoft Visual Studio\2019\BuildTools\VC\Auxiliary\Build\vcvars64.bat'
$fxc='C:\Program Files (x86)\Windows Kits\10\bin\10.0.19041.0\x64\fxc.exe'
# Unity's `half` is 32 bit on desktop, or 16 bit with the unified precision model. Which one the game was built with is
# not known, so the ACES path, the sensitive one, is compiled both ways. Independent compilations, 3 at a time.
$jobs=@('NONE','SRGB','FLOAT'),@('NEUTRAL','SRGB','FLOAT'),@('ACES_APPROX','SRGB','FLOAT'),@('ACES_FULL','ACESCG','FLOAT'),@('ACES_APPROX','SRGB','HALF16'),@('ACES_FULL','ACESCG','HALF16')
$jobs | ForEach-Object -Parallel {
  $ErrorActionPreference='Stop'; $m,$g,$h=$_; $Out=$using:Out; $vc=$using:vc; $fxc=$using:fxc
  $f="$Out/Lut_${m}_${g}_$h"
  cmd /c "`"$vc`" >nul 2>nul && cl /nologo /EP /D$h=1 /DTONEMAPPING_$m=1 /DGRADE_IN_$g=1 /I`"$Out\inc`" /TC `"$Out\lut.c`" > `"$f.hlsl`" 2> `"$f.pre.txt`""
  if($LASTEXITCODE){throw "preprocess $m"}
  # /Gec: 32 bit half as a legacy type, as Unity compiles it.
  (Get-Content -Raw "$f.hlsl") -replace '#pragma[^\n]*','' | Set-Content "$f.hlsl"
  $t=& $fxc /nologo /O3 /Gec /T cs_5_0 /E KBuild /Fo "$f.dxbc" "$f.hlsl" 2>&1
  if($LASTEXITCODE){$t | Select-Object -Last 8;throw "fxc $m $g"} } -ThrottleLimit 3
cmd /c "`"$vc`" >nul 2>nul && cl /nologo /std:c++17 /O2 /EHsc /W3 /WX /Fe:`"$Out\LutGpu.exe`" /Fo:`"$Out\\`" `"$PSScriptRoot\LutGpu.cpp`""
if($LASTEXITCODE){throw 'runner build'}
"built $Out"
