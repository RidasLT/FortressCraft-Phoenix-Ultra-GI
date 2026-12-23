# Text widths of the new menu parts. The game's UI font cannot be read offline, so Arial and Segoe UI stand in for it; the
# wider one counts. Two-line texts are checked for their number of lines. -Texts: file written by "ShareTests.dll <file>".
param([Parameter(Mandatory)][string]$Texts)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationCore,WindowsBase
$bad=0;$n=0
foreach($l in Get-Content $Texts){
  $w,$s,$b,$k,$t=$l -split '\|',5
  $max=0
  foreach($f in 'Arial','Segoe UI'){
    $face=[Windows.Media.Typeface]::new([Windows.Media.FontFamily]::new($f),[Windows.FontStyles]::Normal,$(if($b -eq '1'){[Windows.FontWeights]::Bold}else{[Windows.FontWeights]::Normal}),[Windows.FontStretches]::Normal)
    $x=[Windows.Media.FormattedText]::new($t,[Globalization.CultureInfo]::InvariantCulture,'LeftToRight',$face,[double]$s*.85,[Windows.Media.Brushes]::Black,1.0)
    if([int]$k -gt 1){$x.MaxTextWidth=[double]$w;$h=[math]::Round($x.Height/($face.FontFamily.LineSpacing*[double]$s*.85))/[int]$k;if($h -gt $max){$max=$h}}else{$r=$x.Width/[double]$w;if($r -gt $max){$max=$r}}
  }
  $n++;if($max -gt 1){$bad++;"FAIL {0:p0} of the space: {1}" -f $max,$l}elseif($max -gt .93){"tight {0:p0}: {1}" -f $max,$l}
}
"TOTAL pass=$($n-$bad) fail=$bad"
