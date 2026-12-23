# Offline test of Live.ps1 against the production LiveSession class (EyeTests "serve" mode). No game is involved.
param([Parameter(Mandatory)][string]$Work,[string]$Tests="$PSScriptRoot/../../AstraF11/Cave0315/EyeTests/bin/Release/net10.0/EyeTests.dll")
$ErrorActionPreference='Stop'; Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory $Work | Out-Null; $Work=(Resolve-Path $Work).Path; $live="$Work\live"; New-Item -ItemType Directory $live | Out-Null
$script:n=0;$script:bad=0
function Check($ok,$name,$detail=''){ if($ok){$script:n++;"PASS $name  $detail"}else{$script:bad++;"FAIL $name  $detail"} }
function Srgb([double]$l){[int][Math]::Round(255*$(if($l -le .0031308){12.92*$l}else{1.055*[Math]::Pow($l,1/2.4)-.055}))}
# Light that falls by 5 EV from left to right; the second picture is 1.5 EV brighter. Bottom tenth is black.
function Ramp($file,$gain){ $m=[Drawing.Bitmap]::new(320,180); $g=[Drawing.Graphics]::FromImage($m); $g.Clear('Black')
  for($x=0;$x -lt 320;$x++){$c=Srgb ($gain*[Math]::Pow(2,-5*($x+.5)/320)); $b=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb($c,$c,$c));$g.FillRectangle($b,$x,0,1,162);$b.Dispose()}
  $g.Dispose();$m.Save($file,'Png');$m.Dispose() }
Ramp "$Work\a.png" .25; Ramp "$Work\b.png" (.25*[Math]::Pow(2,1.5))
$tool="$PSScriptRoot/Live.ps1"
function L { $o=& $tool @args -Folder $live 2>&1 | Out-String; $o }
function Fails($text,[scriptblock]$b){ try{$null=& $b;$false}catch{"$_" -match $text} }
Check ((L status) -match 'No session') 'status without a session'
Check (Fails 'No live session' {& $tool set gi.intensity=15 -Folder $live}) 'commands need a session'
$p=Start-Process dotnet -ArgumentList "`"$Tests`"",'serve',"`"$live`"","`"$Work\a.png`"","`"$Work\b.png`"",'60' -PassThru -WindowStyle Hidden
try{
 for($i=0;$i -lt 100 -and -not((Test-Path "$live\state.txt"));$i++){Start-Sleep -Milliseconds 100}
 Check ((L status) -match 'gi.intensity=80') 'status shows the values'
 Check ((L set gi.intensity=15) -match 'gi.intensity = 15') 'set'
 Check (Fails 'needs 0..80' {& $tool set gi.intensity=99 -Folder $live}) 'an out of range value is refused with the reason'
 Check (Fails 'unknown parameter' {& $tool set sun.intensity=1 -Folder $live}) 'an unlisted parameter is refused'
 $null=L restore; Check ((L status) -match 'gi.intensity=80') 'restore'
 $o=L compare gi.intensity=15 -Label B -Wait 1 -Undo -Line 0,0.5,1,0.5
 Check ($o -match 'B-before.png' -and $o -match 'B-after.png' -and $o -match 'mean x2\.8[0-9]') 'compare: two pictures, brightness ratio 2^1.5 = 2.83' (($o -split "`n") -match 'second').Trim()
 Check (([regex]::Matches($o,'to end 4\.(6|7)\d EV, falling steps 15/15')).Count -eq 2) 'line profile: 5 EV ramp measured as 5*15/16 = 4.69 EV in both pictures' (($o -split "`n") -match 'falloff' -join ' ').Trim()
 Check ($o -match 'black=10\.' ) 'black share 10 %'
 Check ((L status) -match 'gi.intensity=80') 'compare -Undo returns the value'
 Check ((L mark enter) -match 'ok') 'mark'
 Start-Sleep 5
 $null=L mark leave; $t=L trace
 # The trace has one row per 0.1 s: the first row after the mark may already have moved by up to 0.15 EV.
 Check ($t -match 'mark enter\s+[\d.]+s\s+EV -5\.[01]\d -> -[67]\.\d\d.*10%\.\.90%') 'trace summary shows the exposure change between marks' (($t -split "`n") -match 'mark enter').Trim()
 $null=L set gi.intensity=30; $o=L stop
 Check ($o -match 'stopped: stopped: STOP file' -and (L status) -match 'gi.intensity=80' -and -not (Test-Path "$live\STOP")) 'stop restores and is confirmed'
 Check (Fails 'No live session' {& $tool shot x -Folder $live}) 'nothing is accepted after stop'
}finally{ if(-not $p.HasExited){$p.Kill()} }
"TOTAL pass=$n fail=$bad"; if($bad){exit 1}
