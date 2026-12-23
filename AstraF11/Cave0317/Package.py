from pathlib import Path as P
import hashlib,zipfile,json,shutil,xml.etree.ElementTree as ET
d=P(__file__).resolve().parent
root=d.parents[1]
ver='0.3.17'
out=root/'releases/testing'/('v'+ver)
if out.exists() or (root/'releases/stable'/out.name).exists():raise FileExistsError(ver)
id='InferSSD.PhoenixReflections'
b=root/'build/Cave0313Builder/Build/StandaloneWindows64/out' # GI shaders are unchanged: the 0.3.13 bundle is reused
dll=d/'src/bin/Release/netstandard2.1'/(id+'.dll')
files={'mod.config':d/'src/mod.config','plugin_'+id+'.dll':dll,'GI/phoenix_ultra_gi_shaders.bundle':b/'phoenix_ultra_gi_shaders.bundle'}
def sha(data):return hashlib.sha256(data).hexdigest().upper()
def h(p):return sha(p.read_bytes())
m=json.loads((b/'phoenix-build-manifest.json').read_text(encoding='utf-8-sig'))
assert m['determinism.secondBuildIdentical']=='true'
# The Unity build log of this bundle must contain no shader error on any platform (Vulkan included).
ulog=(root/'logs/2026-12-23-gi0313/unity/unity-final.log').read_text(encoding='utf-8',errors='replace')
assert m['bundle.sha256'] in ulog and 'Shader error in' not in ulog
assert h(files['GI/phoenix_ultra_gi_shaders.bundle'])==m['bundle.sha256']
assert m['bundle.sha256']=='CBA7B912E6B96BFF7F063EAF2141A61E3CA87529589E27A66E3D1C08474999A1'
assert m['bundle.sha256'].encode('utf-16le') in dll.read_bytes()
for k,v in m.items():
 if k.startswith('source.sha256.Assets/'):assert h(d/k.split('Assets/')[1])==v
assert ET.parse(files['mod.config']).findtext('Id')==id
# One version everywhere: package, mod.config, project and settings codes.
assert ver in (d/'src/mod.config').read_text(encoding='utf-8') and ver in (d/'src/ControlCenter.csproj').read_text(encoding='utf-8') and f'Version="{ver}"' in (d/'src/ShareCode.cs').read_text(encoding='utf-8')
assert h(root/'releases/stable/v0.3.3/Phoenix-Graphics-0.3.3.zip')=='0942B54D626DF24AB985D90317165CE07E4E415F4669BF723D297BB74B930AEC'
assert h(root/'releases/testing/v0.3.8/Phoenix-Graphics-GI-0.3.8.zip')=='168E9B91222E0281E45E48F2CA9034A057DF0E2E0311604E371C5266CF8B7573'
assert h(root/'releases/testing/v0.3.9/Phoenix-Graphics-GI-0.3.9.zip')=='5192D118597807738EFD7481011564D97518B38F3B4EE4F6B14F078BB2C7BFB8' # owner-tested baseline untouched
assert h(root/'releases/testing/v0.3.10/Phoenix-Graphics-GI-0.3.10.zip')=='BF4446A73A821A4F30A20783256E8E6AAA48EC0A41DE60057741092491C5CDA2'
assert h(root/'releases/testing/v0.3.11/Phoenix-Graphics-GI-0.3.11.zip')=='1A63F65868CF4A4DE26DCADC9E37B69F003D79D78662954FB411727E4EEF465F' # Astra's 0.3.11 untouched
assert h(root/'releases/testing/v0.3.12/Phoenix-Graphics-GI-0.3.12.zip')=='32BA40CB66450638A6755A27D387B69CD6BF58C6F3B1160F380839BBC6D7062D' # owner-tested 0.3.12 untouched
assert h(root/'releases/testing/v0.3.13/Phoenix-Graphics-GI-0.3.13.zip')=='291DDC478ED7757DDEAD42F015952E38C4379032FFD0E8032D3BC2B2BC91F37D' # owner-tested 0.3.13 untouched
assert h(root/'releases/testing/v0.3.14/Phoenix-Graphics-GI-0.3.14.zip')=='4FFDA3A0023FFFE0FAA43E471A36F400159003939C3C496C60290EA7766D1B74' # owner-installed 0.3.14 untouched
assert h(root/'releases/testing/v0.3.15/Phoenix-Graphics-GI-0.3.15.zip')=='C4AEAE97DE366A7BEB7552482B6EC648969A55D7302C275D98A41EE90137663A' # owner-installed 0.3.15 untouched
assert h(root/'releases/testing/v0.3.16/Phoenix-Graphics-GI-0.3.16.zip')=='412F60F8A807EE404F5F48D54FDF2EA4A85750F7BC85AD31333883A24C61B4D5' # owner-tested 0.3.16 untouched
# Only Natural Vision, Share Settings and their menu may differ from 0.3.16. Nothing else may differ silently.
old=root/'AstraF11/Cave0316'
def tree(t):return {f.relative_to(t).as_posix():h(f) for f in t.rglob('*') if f.is_file() and not {'bin','obj'}&set(f.relative_to(t).parts)}
o,n=tree(old),tree(d)
changed={k for k in o.keys()|n.keys() if o.get(k)!=n.get(k)}
print('changed since 0.3.16:',sorted(changed))
assert changed<={'src/VisionModel.cs','src/NaturalVision.cs','src/SceneMeter.cs','src/ShareCode.cs','src/Share.cs','src/ShareItems.cs',
 'src/EyeAdaptation.cs','src/GraphicsPanel.cs','src/GraphicsState.cs','src/Contract.cs','src/Reflections.cs','src/Surface.cs','src/Host.cs','src/LiveHost.cs','GI/Center.cs','src/mod.config','src/ControlCenter.csproj',
 'EyeTests/Program.cs','EyeTests/Vision.cs','EyeTests/Stubs.cs','EyeTests/EyeTests.csproj','EyeTests/Run.ps1','EyeTests/Gpu/Lut.ps1','EyeTests/Gpu/LutGpu.cpp',
 'ShareTests/Program.cs','ShareTests/ShareTests.csproj','ShareTests/Layout.ps1','ShareTests/schema-1.txt','ModuleTests/Program.cs','ModuleTests/ModuleTests.csproj','tests/Foundation.csproj','Package.py','STATUS.md','CHANGELOG.md','Regression.ps1','RunGi.ps1','Shaders.ps1'},changed
log=root/'logs/2026-12-23-gi0317'
def text(f):return (log/f).read_text(encoding='utf-8-sig')
eye=''.join(text(f'eye/{x}.txt') for x in ['cpu','gpu1','gpu2','gpu3','gpu4','gpu5','vision']+['lut'+v for v in ['NONE_SRGB_FLOAT','NEUTRAL_SRGB_FLOAT','ACES_APPROX_SRGB_FLOAT','ACES_FULL_ACESCG_FLOAT','ACES_APPROX_SRGB_HALF16','ACES_FULL_ACESCG_HALF16']])
import re
t=re.findall(r'TOTAL pass=(\d+) fail=(\d+)',eye)
assert len(t)==13 and sum(int(a) for a,_ in t)==248 and all(b=='0' for _,b in t) and 'FAIL' not in eye and 'pass=15 fail=0' in text('livetool.txt')
assert 'PASS 73 ' in text('world.txt') and 'PASS 175 ' in text('module.txt') and 'TOTAL pass=62 fail=0' in text('share.txt') and 'TOTAL pass=277 fail=0' in text('layout.txt') and text('regression.txt').count('ok ')==10 and 'FAIL' not in text('regression.txt')
gi=text('gi/SUMMARY.txt')
for t in ['ACCEPTANCE pass=130 fail=0','DIAGNOSE TOTAL pass=23 fail=0','SHADERS pass=28 fail=0','TOTAL pass=153 fail=0']:assert t in gi,t
st=(d/'STATUS.md').read_text(encoding='utf-8');assert '@' not in st
out.mkdir()
z=out/('Phoenix-Graphics-GI-'+ver+'.zip')
payload={id+'/1/'+k:v for k,v in files.items()}
with zipfile.ZipFile(z,'x',zipfile.ZIP_DEFLATED) as arc:
 for n,f in payload.items():arc.write(f,n)
with zipfile.ZipFile(z) as arc:
 assert arc.testzip() is None and arc.namelist()==list(payload)
 for n,f in payload.items():assert sha(arc.read(n))==h(f)
for f in ['STATUS.md','CHANGELOG.md']:shutil.copyfile(d/f,out/f)
(out/'SHA256SUMS.txt').write_text(''.join(h(f)+'  '+n+'\n' for n,f in {z.name:z,**payload}.items()),encoding='ascii')
print(z,h(z))
