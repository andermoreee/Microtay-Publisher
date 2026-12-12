"""List OLE streams of .pub files and the Contents header/version byte."""
import sys, olefile, hashlib
for p in sys.argv[1:]:
    data=open(p,'rb').read()
    print(f"\n### {p.split('/')[-1]}  size={len(data)} sha256={hashlib.sha256(data).hexdigest()[:16]} ole={olefile.isOleFile(p)}")
    if not olefile.isOleFile(p): print("  first bytes:", data[:16].hex()); continue
    o=olefile.OleFileIO(p)
    print("  root CLSID:", o.root.clsid)
    for s in o.listdir(streams=True, storages=False):
        print(f"  {'/'.join(s):45s} {o.get_size('/'.join(s)):>8}")
    if o.exists('Contents'):
        c=o.openstream('Contents').read(32); print("  Contents magic:", c[:4].hex(), "version byte: 0x%02x"%c[2])
    if o.exists('Quill/QuillSub/CONTENTS'):
        q=o.openstream('Quill/QuillSub/CONTENTS').read(); print("  Quill header:", q[:24])
    m=o.get_metadata()
    print("  meta: title=%r author=%r app=%r created=%r"%(m.title,m.author,m.creating_application,m.create_time))
