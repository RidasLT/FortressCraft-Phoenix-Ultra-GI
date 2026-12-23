$ErrorActionPreference="Stop"
Set-Location $PSScriptRoot
$Ev="../../logs/2026-12-23-gi0317/rerun-$(Get-Date -Format yyyyMMddHHmmssfff)"
New-Item -ItemType Directory -Force $Ev | Out-Null
$Log = [System.Collections.Generic.List[string]]::new()
$fail = 0
function Write-Line([string]$s) { $Log.Add($s); Write-Host $s }
function Test-Step([bool]$ok, [string]$name) { if ($ok) { Write-Line "PASS $name" } else { Write-Line "FAIL $name"; $script:fail++ } }

Write-Line "Phoenix Ultra GI 0.3.17 (0.3.13-gi shaders, unchanged) integrated offline validation $(Get-Date -AsUTC -Format o)"
Write-Line '--- 1. GI kernels (world-space light transport)'
$sdk = 'C:\Program Files (x86)\Windows Kits\10\bin\10.0.19041.0\x64'
$compute = 'PhoenixUltraGI/Compute/PhoenixCapability.compute'
foreach ($k in 'PhxGiClear','PhxGiPalette','PhxGiDirect','PhxGiGather','PhxGiTrace','PhxGiCompare','PhxGiAlbedoProbe','PhxGiSmooth') {
    $out = Join-Path $Ev $k
    $fx = & "$sdk/fxc.exe" /nologo /O3 /T cs_5_0 /E $k /Fo "$out.dxbc" /Fc "$out.asm" $compute 2>&1
    Test-Step ($LASTEXITCODE -eq 0 -and !($fx -match 'warning (?!X3568)')) "FXC O3 $k"
    $dx = & "$sdk/dxc.exe" -T cs_6_0 -E $k -Fo "$out.dxil" -Fc "$out.dxil.txt" $compute 2>&1
    Test-Step ($LASTEXITCODE -eq 0) "DXC $k"
    $Log.Add(($fx + $dx | Out-String))
}
# Light transport must not depend on the camera image: Direct and Gather declare no texture at all,
# Trace reads only depth and normal. No kernel references the removed camera-colour input.
foreach ($k in 'PhxGiDirect','PhxGiGather','PhxGiSmooth') {
    $asm = Get-Content "$Ev/$k.asm" -Raw
    Test-Step (!($asm -match 'dcl_resource_texture') -and $asm -match '_PhxGiLights|_PhxGiFaceEd|_PhxGiFaceOut') "$k reads no texture (world-space only)"
}
$trace = Get-Content "$Ev/PhxGiTrace.asm" -Raw
Test-Step (([regex]::Matches($trace, 'dcl_resource_texture')).Count -eq 2 -and $trace -match '_PhxGiDepth' -and $trace -match '_PhxGiNormal') 'PhxGiTrace reads only the depth and normal textures'
Test-Step (!(Select-String -Path "$Ev/*.asm" -Pattern '_PhxGiColor' -Quiet)) 'no kernel reads the camera colour'
# 0.3.8: the albedo probe reads depth, normal and HDRP GBuffer0 only, never the camera colour.
$probe = Get-Content "$Ev/PhxGiAlbedoProbe.asm" -Raw
Test-Step (([regex]::Matches($probe, 'dcl_resource_texture')).Count -eq 3 -and $probe -match '_PhxGiBase' -and $probe -match '_PhxGiProbe') 'PhxGiAlbedoProbe reads depth, normal and GBuffer0 only'
# 0.3.8: the probe buffer is structured (Unity's Vulkan HLSLcc rejected its raw-buffer atomics).
Test-Step ($probe -match 'dcl_uav_structured u0, 4' -and !($probe -match 'dcl_uav_raw')) 'PhxGiAlbedoProbe writes a structured uint buffer (Vulkan HLSLcc)'
# 0.3.8: the GI composite fragment program (pass 4 / 5) compiles with the extended inputs.
$fx = & "$sdk/fxc.exe" /nologo /O3 /T ps_5_0 /E PhxGiCompositeFrag /Fo "$Ev/PhxGiCompositeFrag.dxbc" /Fc "$Ev/PhxGiCompositeFrag.asm" PhoenixUltraGI/Shaders/PhoenixMarker.hlsl 2>&1
Test-Step ($LASTEXITCODE -eq 0 -and !($fx -match 'warning (?!X3568)')) 'FXC O3 PhxGiCompositeFrag (ps_5_0)'
$Log.Add(($fx | Out-String))
# 0.3.9: the composite vertex program too (GpuHarness draws the production pass 4 / 5 programs).
$fx = & "$sdk/fxc.exe" /nologo /O3 /T vs_5_0 /E PhxGiCompositeVert /Fo "$Ev/PhxGiCompositeVert.dxbc" /Fc "$Ev/PhxGiCompositeVert.asm" PhoenixUltraGI/Shaders/PhoenixMarker.hlsl 2>&1
Test-Step ($LASTEXITCODE -eq 0 -and !($fx -match 'warning (?!X3568)')) 'FXC O3 PhxGiCompositeVert (vs_5_0)'
$Log.Add(($fx | Out-String))

Write-Line '--- 2. numerical reference (CPU mirror) and the same DXBC on the local GPU'
$bin = 'Reference/GpuHarness/bin'
New-Item -ItemType Directory -Force $bin | Out-Null
$bat = 'C:\Program Files (x86)\Microsoft Visual Studio\2019\BuildTools\VC\Auxiliary\Build\vcvars64.bat'
$cl = cmd /c "`"$bat`" >nul 2>nul && cl /nologo /std:c++17 /O2 /EHsc /W3 /WX /Fe:`"$bin\GpuHarness.exe`" /Fo:`"$bin\\`" Reference\GpuHarness\GpuHarness.cpp" 2>&1
Test-Step ($LASTEXITCODE -eq 0) 'MSVC GpuHarness (D3D11)'
$Log.Add(($cl | Out-String))
dotnet build Reference -c Release --no-incremental | Select-Object -Last 3 | ForEach-Object { $Log.Add($_) }
Test-Step ($LASTEXITCODE -eq 0) 'GiReference build (0 warnings as errors)'
$ref = dotnet Reference/bin/Release/net10.0/GiReference.dll --gpu "$bin/GpuHarness.exe" $Ev "$bin/work" 2>&1
$ref | Set-Content "$Ev/reference.txt"
Test-Step ($LASTEXITCODE -eq 0 -and ($ref -match '^TOTAL pass=\d+ fail=0')) "reference: $(@($ref -match '^TOTAL')[0])"
$Log | Set-Content "$Ev/shaders.txt"
if($fail){throw "shader checks failed"}

