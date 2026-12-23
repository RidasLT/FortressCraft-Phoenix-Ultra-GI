$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
Add-Type -Path "$env:USERPROFILE\.nuget\packages\mono.cecil\0.11.5\lib\netstandard2.0\Mono.Cecil.dll"
$managed='X:\Steam\steamapps\common\FortressCraft  Phoenix\FortressCraftPhoenix_Data\Managed'
$hdrp="$managed\Unity.RenderPipelines.HighDefinition.Runtime.dll"
$hash=(Get-FileHash $hdrp).Hash
$plugin=[Mono.Cecil.ModuleDefinition]::ReadModule((Resolve-Path 'src/bin/Release/netstandard2.1/InferSSD.PhoenixReflections.dll').Path)
$hd=[Mono.Cecil.ModuleDefinition]::ReadModule($hdrp)
try{
    $types=@($plugin.GetTypes())
    $entry=@($types | Where-Object {$_.BaseType.Name -eq 'FortressCraftMod'})
    if($entry.Count -ne 1 -or $plugin.Assembly.Name.Version.ToString() -ne '0.3.3.0'){throw 'version or entry'}
    "Entry $($entry[0].FullName) $($plugin.Assembly.Name.Version)"
    $record=$types | Where-Object Name -eq SpotRecord
    $light=$hd.Types | Where-Object Name -eq LightData
    $offset=0
    $fields=@{}
    foreach($f in $light.Fields){
        if($f.IsStatic){continue}
        $fields[$f.Name]=$offset
        if($f.FieldType.Name -match '^Vector([234])$'){$offset+=4*[int]$Matches[1]}
        elseif($f.FieldType.Name -in 'UInt32','Int32','Single','GPULightType','CookieMode'){$offset+=4}
        else{throw $f.FullName}
    }
    if($offset -ne 224 -or $record.ClassSize -ne $offset){throw 'stride'}
    "stride=$offset"
    foreach($f in $record.Fields | Where-Object { !$_.IsStatic }){
        $name=if($f.Name -eq 'radiusSquared'){'size'}else{$f.Name}
        if($fields[$name] -ne $f.Offset){throw $name}
        "$name offset=$($f.Offset)"
    }
    $refs=($types.Methods | Where-Object HasBody).Body.Instructions | ForEach-Object ToString
    if(!($refs -match $hash)){throw 'pin'}
    "HDRP hash pinned $hash"
    if($refs -match '::set_(shapeRadius|intensity|affectDiffuse)\('){throw 'unexpected write'}
    $sun=@($types.Methods | Where-Object { $_.HasBody -and ($_.Body.Instructions | Where-Object { $_.Operand -like '*::set_lightDimmer(*' }) })
    if($sun.Count -ne 1 -or $sun[0].DeclaringType.DeclaringType.FullName -ne 'Astra.ControlCenter.GraphicsPanel'){throw 'unexpected lightDimmer writer'}
    $soft=@($types.Methods | Where-Object { $_.HasBody -and ($_.Body.Instructions | Where-Object { $_.Operand -like '*::set_softnessScale(*' }) })
    if($soft.Count -ne 1 -or $soft[0].FullName -notlike '*GraphicsPanel*::<ShadowOptions>*'){throw 'unexpected PCSS setter'}
    foreach($method in 'SetBufferData','SetGlobalBuffer','RegisterGlobalCustomPass','UnregisterGlobalCustomPass'){
        if(!($refs -match "::$method\(")){throw $method}
    }
    'PASS compiled metadata, sun dimmer writer isolated, PCSS setter isolated to ShadowOptions, no radius or affectDiffuse setters'
}finally{$plugin.Dispose();$hd.Dispose()}
