<#
Phoenix Live Tuning, PC side. Reads and writes text files in one local folder. It has no network access, sends no
keys or mouse input, and sees only pictures that the game makes of its own frame.
The owner starts a session in the game: Advanced Graphics > Diagnostics > Live Tuning ON, then close the menu.

  ./Live.ps1 status
  ./Live.ps1 set gi.intensity=15 exposure.comp=0
  ./Live.ps1 shot A-lit
  ./Live.ps1 compare eye.enabled=1 -Label B-eye -Wait 4 [-Undo]   picture, change, wait, picture, measure
  ./Live.ps1 mark enter-cave
  ./Live.ps1 trace [-Session <folder>]          exposure and GPU time between the marks
  ./Live.ps1 measure a.png [b.png] [-Region x0,y0,x1,y1] [-Line x0,y0,x1,y1]     positions 0..1 from the top left
  ./Live.ps1 restore                            starting values, session goes on
  ./Live.ps1 stop                               STOP file: starting values, session ends
#>
[CmdletBinding(PositionalBinding=$false)]
param([Parameter(Mandatory,Position=0)][ValidateSet('status','set','shot','compare','mark','trace','measure','restore','stop')][string]$Do,
 [Parameter(Position=1,ValueFromRemainingArguments)][string[]]$Items=@(),
 [string]$Label='compare',[double]$Wait=3,[switch]$Undo,[string]$Session,[double[]]$Region,[double[]]$Line,
 [string]$Folder="$env:USERPROFILE\AppData\LocalLow\ProjectorGames\FortressCraftPhoenix\PhoenixUltraGI\live")
$ErrorActionPreference='Stop'
$inv=[Globalization.CultureInfo]::InvariantCulture
if(-not ('PhoenixLive.Meter' -as [type])){Add-Type -TypeDefinition @'
using System;
namespace PhoenixLive { public static class Meter {
 static readonly double[] Lin=Make();
 static double[] Make(){var t=new double[256];for(int i=0;i<256;i++){double v=i/255.0;t[i]=v<=.04045?v/12.92:Math.Pow((v+.055)/1.055,2.4);}return t;}
 // Rec.709 luminance of the finished picture (after exposure and tone mapping), 0..1. bgr rows, 4 bytes per pixel.
 public static double[] Luminance(byte[] p,int w,int h,int stride){var y=new double[w*h];for(int j=0;j<h;j++)for(int i=0;i<w;i++){int o=j*stride+4*i;y[j*w+i]=.0722*Lin[p[o]]+.7152*Lin[p[o+1]]+.2126*Lin[p[o+2]];}return y;}
 // mean, p5, p50, p95, share below 0.002, share above 0.95, mean relative step between neighbouring 1/64 cells
 public static double[] Stats(double[] y,int w,int h,double[] r){
  int x0=(int)(r[0]*w),y0=(int)(r[1]*h),x1=Math.Max(x0+1,(int)(r[2]*w)),y1=Math.Max(y0+1,(int)(r[3]*h));int n=(x1-x0)*(y1-y0),k=0;var s=new double[n];double sum=0;int lo=0,hi=0;
  for(int j=y0;j<y1;j++)for(int i=x0;i<x1;i++){double v=y[j*w+i];s[k++]=v;sum+=v;if(v<.002)lo++;if(v>.95)hi++;}
  Array.Sort(s);int g=16;double step=0;int c=0;var m=new double[g,g];
  for(int a=0;a<g;a++)for(int b=0;b<g;b++){double t=0;int q=0;for(int j=y0+(y1-y0)*a/g;j<y0+(y1-y0)*(a+1)/g;j++)for(int i=x0+(x1-x0)*b/g;i<x0+(x1-x0)*(b+1)/g;i++){t+=y[j*w+i];q++;}m[a,b]=q>0?t/q:0;}
  for(int a=0;a<g;a++)for(int b=0;b+1<g;b++){double u=m[a,b]+.002,v=m[a,b+1]+.002;step+=Math.Abs(Math.Log(u/v,2));u=m[b,a]+.002;v=m[b+1,a]+.002;step+=Math.Abs(Math.Log(u/v,2));c+=2;}
  return new[]{sum/n,s[(int)(.05*(n-1))],s[(int)(.5*(n-1))],s[(int)(.95*(n-1))],(double)lo/n,(double)hi/n,step/c};}
 // 16 averages along a line, each over a band 2 % of the height wide
 public static double[] Profile(double[] y,int w,int h,double[] l){var o=new double[16];int half=Math.Max(1,h/100);
  double dx=(l[2]-l[0])*w,dy=(l[3]-l[1])*h,len=Math.Sqrt(dx*dx+dy*dy);double nx=-dy/len,ny=dx/len;
  for(int k=0;k<16;k++){double t=0;int q=0;for(int a=0;a<24;a++)for(int b=-half;b<=half;b++){double f=(k+(a+.5)/24)/16;int i=(int)(l[0]*w+dx*f+nx*b),j=(int)(l[1]*h+dy*f+ny*b);if(i>=0&&j>=0&&i<w&&j<h){t+=y[j*w+i];q++;}}o[k]=q>0?t/q:0;}return o;}
}}
'@}
function State {
  $f="$Folder\state.txt"; if(-not(Test-Path $f)){return $null}
  for($i=0;$i -lt 20;$i++){ try{$t=[IO.File]::ReadAllText($f)}catch{$t=''}; if($t -match '(?m)^end=1'){break}; Start-Sleep -Milliseconds 50 }
  $h=[ordered]@{}; foreach($l in $t -split "`n"){$k,$v=$l.Trim() -split '=',2; if($k){$h[$k]=$v}}
  $h.age=((Get-Date)-(Get-Item $f).LastWriteTime).TotalSeconds; $h }
function Alive { $s=State; if(-not $s -or $s.active -ne '1' -or $s.age -gt 3){throw 'No live session. In the game: Diagnostics > Live Tuning ON, then close the menu with NUM / (0.3.15: or switch windows). Opening the menu ends a session.'}; $s }
function Send([string[]]$Lines,[double]$Seconds=5) {
  $null=Alive; $id=(Get-Date).ToString('HHmmssfff',$inv); $c="$Folder\command.txt"
  if(Test-Path $c){throw 'The previous command has not been read yet.'}
  [IO.File]::WriteAllText("$c.tmp","id=$id`n"+($Lines -join "`n")+"`n"); [IO.File]::Move("$c.tmp",$c)
  $end=(Get-Date).AddSeconds($Seconds+5)
  while((Get-Date) -lt $end){ Start-Sleep -Milliseconds 100; $s=State
    if($s.id -eq $id -and $s.result -ne 'running'){ if($s.result -ne 'done'){throw "Game answered: $($s.result)"}; return $s }
    if($s.active -ne '1'){throw "Session ended: $($s.result)"} }
  throw 'No answer from the game in time.' }
function Picture([string]$Path) { # the game writes the file a moment after the frame
  for($i=0;$i -lt 150;$i++){ if(Test-Path $Path){ try{ $b=[IO.File]::ReadAllBytes($Path); if($b.Length -gt 60 -and $b[-1] -eq 0x82 -and $b[-2] -eq 0x60 -and $b[-3] -eq 0x42 -and $b[-4] -eq 0xAE){return $Path} }catch{} }; Start-Sleep -Milliseconds 100 }
  throw "Picture not finished: $Path" }
function Load([string]$Path) {
  Add-Type -AssemblyName System.Drawing
  $m=[Drawing.Bitmap]::new((Resolve-Path $Path).Path)
  try{ $d=$m.LockBits([Drawing.Rectangle]::new(0,0,$m.Width,$m.Height),'ReadOnly','Format32bppRgb'); $p=[byte[]]::new($d.Stride*$m.Height)
    [Runtime.InteropServices.Marshal]::Copy($d.Scan0,$p,0,$p.Length); $m.UnlockBits($d)
    @{w=$m.Width;h=$m.Height;y=[PhoenixLive.Meter]::Luminance($p,$m.Width,$m.Height,$d.Stride)} }finally{$m.Dispose()} }
function F($v,$n=4){([double]$v).ToString("F$n",$inv)}
function Measure-Picture([string[]]$Paths) {
  $r=if($Region){$Region}else{0,0,1,1}; $all=@()
  foreach($p in $Paths){ $i=Load $p; $s=[PhoenixLive.Meter]::Stats($i.y,$i.w,$i.h,$r); $all+=,$s
    "$(Split-Path $p -Leaf)  $($i.w)x$($i.h)  mean=$(F $s[0]) p5=$(F $s[1]) p50=$(F $s[2]) p95=$(F $s[3]) black=$(F (100*$s[4]) 1)% clipped=$(F (100*$s[5]) 1)% contrast=$(F $s[6] 3)EV/cell"
    if($Line){ $q=[PhoenixLive.Meter]::Profile($i.y,$i.w,$i.h,$Line); $down=0; for($k=1;$k -lt 16;$k++){if($q[$k] -le $q[$k-1]*1.02){$down++}}
      "  line: $(($q|ForEach-Object{F $_}) -join ' ')"
      "  falloff start to end $(F ([Math]::Log2(($q[0]+1e-5)/($q[15]+1e-5))) 2) EV, falling steps $down/15" } }
  if($all.Count -eq 2){"second / first: mean x$(F ($all[1][0]/[Math]::Max($all[0][0],1e-6)) 2), median x$(F ($all[1][2]/[Math]::Max($all[0][2],1e-6)) 2), contrast x$(F ($all[1][6]/[Math]::Max($all[0][6],1e-6)) 2)"} }
function Summary([string]$Dir) {
  $rows=Get-Content "$Dir\trace.csv" | Select-Object -Skip 1; $name='start'; $part=[Collections.Generic.List[object]]::new()
  function Out-Part { $e=@($part|Where-Object ev -ne $null); if($e.Count -lt 2){return}
    $a=$e[0];$b=$e[-1];$d=$b.ev-$a.ev; $t='steady'
    if([Math]::Abs($d) -gt .3){ $x=$e|Where-Object {[Math]::Abs($_.ev-$a.ev) -ge .1*[Math]::Abs($d)}|Select-Object -First 1; $y=$e|Where-Object {[Math]::Abs($_.ev-$a.ev) -ge .9*[Math]::Abs($d)}|Select-Object -First 1; $t="10%..90% $(F ($y.t-$x.t) 2)s" }
    $g=$part|Where-Object gpu -gt 0|Measure-Object gpu -Average
    "{0,-34} {1,6}s  EV {2} -> {3} (min {4}, max {5})  {6}  GPU {7} ms" -f $name,(F ($part[-1].t-$part[0].t) 1),(F $a.ev 2),(F $b.ev 2),(F ($e.ev|Measure-Object -Minimum).Minimum 2),(F ($e.ev|Measure-Object -Maximum).Maximum 2),$t,$(if($g.Count){F $g.Average 2}else{'-'}) }
  foreach($l in $rows){ if($l.StartsWith('# ')){Out-Part;$part.Clear();$name=$l.Substring(2);continue}
    $c=$l -split ','; if($c.Count -lt 5){continue}
    $part.Add([pscustomobject]@{t=[double]::Parse($c[0],$inv);ev=$(if($c[2]){[double]::Parse($c[2],$inv)}else{$null});gpu=[double]::Parse($c[4],$inv)}) }
  Out-Part }
function SessionDir { if($Session){return (Resolve-Path $Session).Path}; $d=Get-ChildItem $Folder -Directory -Filter 'session-*' -ErrorAction SilentlyContinue|Sort-Object Name|Select-Object -Last 1; if(-not $d){throw 'No recorded session.'}; $d.FullName }
function Shots($s,[int]$Count) { Get-ChildItem "$Folder\$($s.session)" -Filter '*.txt'|Where-Object Name -match '^\d{3}-'|Sort-Object Name|Select-Object -Last $Count|ForEach-Object {Picture ($_.FullName -replace '\.txt$','.png')} }

switch($Do){
 'status'  { $s=State; if(-not $s){'No session has run yet.'}else{ $s.age=F $s.age 1; $s.GetEnumerator()|Where-Object Key -ne 'end'|ForEach-Object{"$($_.Key)=$($_.Value)"} } }
 'set'     { if(-not $Items){throw 'set key=value ...'}; $s=Send ($Items|ForEach-Object{"set $_"}); foreach($i in $Items){$k=($i -split '=')[0];"$k = $($s[$k])"} }
 'shot'    { $s=Send @("shot $($Items[0])"); Shots $s 1 }
 'mark'    { $null=Send @("mark $($Items[0])"); 'ok' }
 'compare' { if(-not $Items){throw 'compare key=value ... -Label name'}
             $w=$Wait.ToString($inv); $s=Send (@("shot $Label-before")+($Items|ForEach-Object{"set $_"})+@("wait $w","shot $Label-after")) ($Wait+3)
             $p=@(Shots $s 2); $p; Measure-Picture $p
             if($Undo){ $b=Get-Content ($p[0] -replace '\.png$','.txt'); $back=foreach($i in $Items){$k=($i -split '=')[0]; "set $k="+(($b|Where-Object{$_.StartsWith("$k=")}) -replace '^[^=]+=(-?\d+).*','$1')}
               $back=@($back); [array]::Reverse($back); $null=Send $back; 'previous values set again' } }
 'measure' { Measure-Picture $Items }
 'trace'   { $d=SessionDir; $d; Summary $d }
 'restore' { $null=Send @('restore'); 'starting values restored' }
 'stop'    { if(-not(Test-Path $Folder)){throw 'No live folder.'}; [IO.File]::WriteAllText("$Folder\STOP",''); $end=(Get-Date).AddSeconds(5)
             do{Start-Sleep -Milliseconds 100;$s=State}while($s -and $s.active -eq '1' -and (Get-Date) -lt $end)
             if($s -and $s.active -eq '1'){throw 'The game did not confirm STOP. Press NUM / in the game.'}; Remove-Item "$Folder\STOP" -ErrorAction SilentlyContinue; "stopped: $($s.result)" }
}
