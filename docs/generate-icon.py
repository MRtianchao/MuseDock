from struct import pack
from math import hypot
from zlib import compress,crc32
from pathlib import Path
def chunk(tag,data):
    return pack('>I',len(data))+tag+data+pack('>I',crc32(tag+data))
def tile(n):
    def sample(x,y):
        def rr(cx,cy,w,h,r):
            return hypot(max(abs(x-cx)-w/2+r,0),max(abs(y-cy)-h/2+r,0))<=r
        if not rr(32,32,62,62,15):return (0,0,0,0)
        if rr(36.5,37,31,25,5):
            if hypot(x-32,y-34)<3.7 or rr(32,42,13,6,3):return (25,83,205,255)
            if rr(44.5,34,7,2.3,1) or rr(44.5,40,7,2.3,1):return (52,117,245,255)
            return (255,255,255,255)
        if rr(36.5,37,37,31,8):return (27,86,207,255)
        if rr(27,26.5,31,25,5):return (127,228,252,255)
        return (25,136-int(y*1.45),252-int(y*0.65),255)
    k=4 if n<128 else 2
    rows=bytearray()
    for y in range(n):
        rows.append(0)
        for x in range(n):
            samples=[sample((x+(i+.5)/k)*64/n,(y+(j+.5)/k)*64/n) for i in range(k) for j in range(k)]
            solid=[c for c in samples if c[3]]
            rows.extend([sum(c[t] for c in solid)//max(1,len(solid)) for t in range(3)]+[round(255*len(solid)/len(samples))])
    return b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',pack('>IIBBBBB',n,n,8,6,0,0,0))+chunk(b'IDAT',compress(rows,9))+chunk(b'IEND',b'')
sizes=[16,24,32,48,64,128,256]
data=b''
head=pack('<HHH',0,1,len(sizes))
for n in sizes:
    pic=tile(n)
    head+=pack('<BBBBHHII',n%256,n%256,0,0,1,32,len(pic),6+16*len(sizes)+len(data))
    data+=pic
Path('Muse.ico').write_bytes(head+data)
