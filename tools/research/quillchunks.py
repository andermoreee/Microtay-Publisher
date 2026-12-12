"""List Quill (CHNKINK) chunk directory entries: name, id, offset, length (per libmspub parseQuillChunkReference)."""
import sys, struct, olefile
for p in sys.argv[1:]:
    o=olefile.OleFileIO(p)
    if not o.exists('Quill/QuillSub/CONTENTS'): print(p,'no quill'); continue
    q=o.openstream('Quill/QuillSub/CONTENTS').read(); off=0x18; out=[]; seen=set()
    while off!=0xffffffff and off not in seen and off+8<=len(q):
        seen.add(off); n,=struct.unpack_from('<H',q,off+2); nxt,=struct.unpack_from('<I',q,off+4); pos=off+8
        for i in range(n):
            e=q[pos:pos+24]; name=e[2:6].decode('latin1'); cid,=struct.unpack_from('<H',e,6); o2,l=struct.unpack_from('<II',e,16); out.append(f"{name}#{cid}@{o2:x}+{l}"); pos+=24
        off=nxt
    print(p.split('/')[-1]+':', ' '.join(out))
