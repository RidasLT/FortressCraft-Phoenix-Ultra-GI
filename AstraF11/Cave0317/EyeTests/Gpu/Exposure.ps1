# Compiles Unity's own HDRP 17.2 HistogramExposure.compute (from the local package cache, never copied into the project)
# and the small D3D11 runner. Output goes to -Out. Usage: ./Exposure.ps1 -Out <dir>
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
#define UNITY_UNIFIED_SHADER_PRECISION_MODEL 0
#include "Packages/com.unity.render-pipelines.high-definition/Runtime/PostProcessing/Shaders/HistogramExposure.compute"
'@ | Set-Content "$Out/entry.c"
$vc='C:\Program Files (x86)\Microsoft Visual Studio\2019\BuildTools\VC\Auxiliary\Build\vcvars64.bat'
$fxc='C:\Program Files (x86)\Windows Kits\10\bin\10.0.19041.0\x64\fxc.exe'
foreach($k in @('KHistogramGen','GEN_PASS'),@('KHistogramReduce','REDUCE_PASS')){
  cmd /c "`"$vc`" >nul 2>nul && cl /nologo /EP /D$($k[1])=1 /I`"$Out\inc`" /TC `"$Out\entry.c`" > `"$Out\$($k[0]).hlsl`" 2> `"$Out\$($k[0]).pre.txt`""
  if($LASTEXITCODE){throw "preprocess $($k[0])"}
  # Unity's compiler also treats half as float on this API.
  "#define half float`n#define half2 float2`n#define half3 float3`n#define half4 float4`n#define half3x3 float3x3`n#define half4x4 float4x4`n"+(Get-Content -Raw "$Out/$($k[0]).hlsl") -replace '#pragma[^\n]*','' | Set-Content "$Out/$($k[0]).hlsl"
  $t=& $fxc /nologo /O3 /T cs_5_0 /E $k[0] /Fo "$Out/$($k[0]).dxbc" /Fc "$Out/$($k[0]).asm" "$Out/$($k[0]).hlsl" 2>&1
  if($LASTEXITCODE){$t | Select-Object -Last 8;throw "fxc $($k[0])"}
}
cmd /c "`"$vc`" >nul 2>nul && cl /nologo /std:c++17 /O2 /EHsc /W3 /WX /Fe:`"$Out\ExposureGpu.exe`" /Fo:`"$Out\\`" `"$PSScriptRoot\ExposureGpu.cpp`""
if($LASTEXITCODE){throw 'runner build'}
"built $Out"
