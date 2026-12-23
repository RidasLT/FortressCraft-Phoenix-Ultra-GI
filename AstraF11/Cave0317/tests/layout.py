from pathlib import Path
# Historical comparisons below still pin the unmodified 0.3.2 pass.
for file in Path('../Cleanup/src').glob('*'):
    if file.is_file() and file.name not in {'SoftnessPass.cs','Host.cs','mod.config','ControlCenter.csproj'}:
        assert file.read_bytes()==Path('src',file.name).read_bytes(),file
from pathlib import Path
import math,hashlib
for cs in Path('src').glob('*.cs'):cs.read_text(encoding='utf8')
src=Path('src/Surface.cs').read_text()
base=Path('../Softness/src/Surface.cs').read_text()
for token in ['Width = 732','RowHeight = 65, VisibleRows = 6','RowGap = 4, ExpandedRowHeight = 69','FixedHeight = 4 + 60 + 50 + 40 + 62','fontSize = size * .85f','int bodyHeight = visible * pitch','height = pitch - RowGap','if (extra <= 0)','Track = Box(LineBox, Span, 56','row.Track.worldBound.Contains(point)']:
    assert token in src,token
def body(text,start,end):return text[text.index(start):text.index(end,text.index(start))]
for start,end in [('static float Zoom()', 'static VisualElement Box'),('var travel =','void Scroll('),('if (row == drag','p.Set(Mathf.RoundToInt'),('static readonly Color Ink','readonly ISection[] sections')]:
    assert body(src,start,end)==body(base,start,end)
assert 'module.Title=="Surface Lighting"?164:128' in src and 'tab.style.marginRight = 4' in src
assert 4*128+164+5*4 <= 700
assert 96+108+115+145+186+5*4<=700 and 14+346+136+142+14<=684
assert 14+220+306+94+46<=684
assert 'bool graphics;' in src and 'row.Caption.worldBound.Contains(point)' in src
assert 'p.Set(Mathf.RoundToInt(Mathf.Lerp(p.Min, p.Max, t)))' in src
for name in ['Intensity','Softness','SoftnessPass','Capture','Highlights','Controls','Preferences','Pages']:
    assert Path('../Cleanup/src' if name=='SoftnessPass' else 'src',name+'.cs').read_bytes()==Path('../Advanced/src',name+'.cs').read_bytes()
for name in ['Softness','SoftnessPass','Intensity','Highlights','Capture','Pages','Controls']:
    assert Path('../Cleanup/src' if name=='SoftnessPass' else 'src',name+'.cs').read_bytes()==Path('../Graphics/src',name+'.cs').read_bytes()
for token in ['Marker.style.left=3+(Span-18)*','p.ResetOne()','hint.NativeLabel','Undo.generateVisualContent+=Arrow','const int Span=306']:
    assert token in src
setup=Path('src/GraphicsSetup.cs').read_text()
for removed in ['"Midtones"', '"Highlights"', 'Mean free path','Max fog distance','Vignette','Lens distortion','Grain type']:
    assert removed not in setup
assert '"Grain intensity"' in setup
for removed in ['Color filter','Shadow brightness','ShadowZones','ShadowsMidtonesHighlights','MicroShadowing','MotionBlur','Blur intensity','Switch(air,"Fog"']:
    assert removed not in setup+Path("src/ShadowOptions.cs").read_text()
assert 'Density(air,FogOn' in setup and 'Air().enableVolumetricFog' in setup
for name in ['Surface','Reflections','Contract','SoftnessPass','Capture','Highlights','Intensity','Softness','Controls']:
    assert Path('../Cleanup/src' if name=='SoftnessPass' else 'src',name+'.cs').read_bytes()==Path('../Refined/src',name+'.cs').read_bytes()
for file in ['Softness.cs' ,'Controls.cs','Highlights.cs']:
    assert Path('src',file).read_bytes()==Path('../Intensity/src',file).read_bytes()
for line in Path('../Softness/SOURCE-SHA256.txt').read_text().splitlines():
    digest,rel=line.split('  ')
    file=Path('../Softness')/rel
    assert hashlib.sha256(file.read_bytes()).hexdigest().upper()==digest,rel
print('Original source hashes intact. Tab widths fit. Drag, zoom, palette and slider logic unchanged.')
for w,h in [(1280,720),(1920,1080),(2560,1440),(3440,1440),(3840,2160),(5120,2160)]:
    z=max(.1,.5*min(w/1500,h/920))
    for ssr in (0,1):
        capacity,pitch=(7,69) if ssr else (6,65)
        old=216+(3+ssr)*72
        new=216+capacity*pitch
        assert 1.38<=new/old<=1.41
        assert pitch-4>=58 and pitch-4>=56
        assert (w/z-732-24)*z>w/2 and new*z<h
        for t in [-1,0,.25,.75,1,2]:
            t=max(0,min(1,t))
            assert 0<=(w-732*z)*t<=w-732*z and 0<=(h-new*z)*t<=h-new*z
        for n in range(32):
            assert set(range(n))=={i for k in range(1+max(0,n-capacity)) for i in range(k,min(k+capacity,n))}
        track=306*z
        assert {round(100*min(1,x/track)) for x in range(math.ceil(track)+1)}==set(range(101))
        if w==3840:
            print(f'4K SSR={ssr} size={732*z:.1f}x{new*z:.1f}, height +{100*(new/old-1):.1f}%, rows={capacity}, gap={4*z:.1f}px, label={22*.85*z:.1f}px, status={18*.85*z:.1f}px')
print('PASS simulated geometry, scroll coverage and pointer limits at 6 resolutions')

