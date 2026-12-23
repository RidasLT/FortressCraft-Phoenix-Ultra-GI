# Read-only release checker. Usage from the project root: python -I tools/release/verify-releases.py . releases
import hashlib, sys, zipfile, pathlib, re
root = pathlib.Path(sys.argv[1]); rel = root / sys.argv[2]
def h(b): return hashlib.sha256(b).hexdigest().upper()
fails = 0; lines = []
def out(s): lines.append(s); print(s)
A = 'archive/gi-diagnostics-0.3-0.5/'
pkgmap = {'v0.3.0-observer': A + 'package', 'v0.5.0': A + 'package-0.5'}
for v in ('0.5.1', '0.5.2', '0.5.3', '0.5.4'): pkgmap['v' + v] = A + 'package-' + v
for v in ('0.6.0', '0.6.1', '0.6.2', '0.6.3', '0.6.4'): pkgmap['v' + v] = 'archive/gi-staging-0.6/package-' + v
pkgmap['v0.6.5'] = 'build/staging/package-0.6.5'
for d in sorted(p for p in rel.rglob('v*') if p.is_dir()):
    name = d.name
    files = {p.name for p in d.iterdir()}
    zips = [p for p in d.iterdir() if p.suffix == '.zip']
    ok = {'SHA256SUMS.txt', 'CHANGELOG.md', 'STATUS.md'} <= files and len(zips) == 1 and len(files) == 4
    out(f"{'PASS' if ok else 'FAIL'} layout {d.relative_to(root)} files={sorted(files)}"); fails += not ok
    sums = (d / 'SHA256SUMS.txt').read_text(encoding='utf-8-sig').splitlines()
    z = zips[0]; zb = z.read_bytes(); zh = h(zb)
    zipline = [l for l in sums if l.strip().endswith(z.name)]
    ok = bool(zipline) and zipline[0].split()[0].upper() == zh
    out(f"{'PASS' if ok else 'FAIL'} zip sha {z.name} {zh}"); fails += not ok
    with zipfile.ZipFile(z) as zf:
        bad = zf.testzip(); ok = bad is None
        out(f"{'PASS' if ok else 'FAIL'} zip CRC integrity ({len(zf.namelist())} entries)"); fails += not ok
        entries = {i.filename.replace('\\','/'): h(zf.read(i)) for i in zf.infolist() if not i.is_dir()}
        # other lines in SHA256SUMS describe payload files: match by trailing path suffix
        for l in sums:
            parts = l.split(None, 1)
            if len(parts) < 2 or parts[1].strip().endswith('.zip'): continue
            sh, path = parts[0].upper(), parts[1].strip().lstrip('*').replace('\\','/')
            m = [e for e in entries if e.endswith(path.split('/1/')[-1]) or path.endswith(e)]
            ok = any(entries[e] == sh for e in m)
            out(f"{'PASS' if ok else 'FAIL'} payload {path} listed sha matches zip entry"); fails += not ok
        ver = re.match(r'v(\d+\.\d+\.\d+)', name).group(1)
        pkg = root / pkgmap.get(name, f'package-{ver}')
        if name.startswith(('v0.5', 'v0.6')) or name == 'v0.3.0-observer':
            for e, sh in entries.items():
                f = pkg / e
                ok = f.is_file() and h(f.read_bytes()) == sh
                out(f"{'PASS' if ok else 'FAIL'} zip entry {e} == {f.relative_to(root)}"); fails += not ok
            n = sum(1 for p in pkg.rglob('*') if p.is_file())
            ok = n == len(entries); out(f"{'PASS' if ok else 'FAIL'} {pkg.name} file count {n} == zip {len(entries)}"); fails += not ok
out(f"TOTAL failures={fails}")
sys.exit(1 if fails else 0)
