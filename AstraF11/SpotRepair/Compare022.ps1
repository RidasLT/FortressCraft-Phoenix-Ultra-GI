param([string]$Candidate="$PSScriptRoot/src/bin/Release/netstandard2.1/InferSSD.PhoenixReflections.dll")
$ErrorActionPreference="Stop"
$zip=Get-ChildItem "$PSScriptRoot/../../releases/testing/v0.2.2/*.zip"
if((Get-FileHash $zip).Hash -ne 'E6BA980026BF3C0451E0012A5E804C5894B45DA7BC386F0BAD24088FEB209E52'){throw '0.2.2 reference mismatch'}
$archive=[IO.Compression.ZipFile]::OpenRead($zip.FullName)
try{
    $stream=$archive.GetEntry("InferSSD.PhoenixReflections/1/plugin_InferSSD.PhoenixReflections.dll").Open()
    $mem=[IO.MemoryStream]::new()
    $stream.CopyTo($mem)
    $old=[Reflection.Assembly]::Load($mem.ToArray())
}finally{$archive.Dispose()}
$new=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path $Candidate).Path))
function Get-SpotResults($assembly){
    $t=$assembly.GetType('Astra.ControlCenter.Softness',$true)
    $r=$assembly.GetType('Astra.ControlCenter.SpotRecord',$true)
    $flags=[Reflection.BindingFlags]'NonPublic,Static,Instance'
    $adjust=$t.GetMethod('Adjust',$flags)
    $floor=$t.GetMethod('FloorForRadius',$flags)
    $row=[Activator]::CreateInstance($r)
    foreach($radius in [single[]]@(0,.025,.1,.25,.49,.5)){
        $r.GetField('radiusSquared',$flags).SetValue($row,[single]($radius*$radius))
        $r.GetField('minRoughness',$flags).SetValue($row,$floor.Invoke($null,@($radius)))
        foreach($type in 1,2,3){
            $r.GetField('lightType',$flags).SetValue($row,$type)
            foreach($d in [single[]]@(0,.001,1)){
                $r.GetField('specularDimmer',$flags).SetValue($row,$d)
                foreach($level in 0..100){[BitConverter]::SingleToInt32Bits($adjust.Invoke($null,@($row,$level)))}
            }
        }
    }
}
$a=@(Get-SpotResults $old)
$b=@(Get-SpotResults $new)
if($a.Count -ne 5454 -or $a.Count -ne $b.Count){throw 'case count'}
for($i=0;$i -lt $a.Count;$i++){if($a[$i] -ne $b[$i]){throw "0.2.2 mismatch at $i"}}
"PASS $($b.Count) bit-exact Softness.Adjust cases vs packaged 0.2.2, candidate $($new.GetName().Version)"
