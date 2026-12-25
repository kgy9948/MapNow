# Big and odd ZIPs, made here with Python and checked by second programs (Python's zipfile and 7-Zip): over 4 GB, over 65,535 entries, both, data in front, cut, wrong counts.
#   python tests/zip64/check.py [keep]     (needs about 15 GB for a moment in bin/zip64; bin/tests must be built)
import os,sys,struct,zlib,zipfile,subprocess,shutil,ctypes,msvcrt
from ctypes import wintypes
sys.stdout.reconfigure(encoding='utf-8'); ROOT=os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))); D=os.path.join(ROOT,'bin','zip64'); T=os.path.join(ROOT,'bin','tests','CmdrTests.exe'); N=[0,0]
def ok(what,c,more=''): N[0 if c else 1]+=1; print(('ok   ' if c else 'FAIL ')+what,'' if c else more)
def tool(*a): r=subprocess.run([T,'--zip',*a],capture_output=True,timeout=900); return r.returncode,r.stdout.decode('utf-8','replace').strip()
BIG=4617089843   # 4.3 GB
def zcrc(n):
    c=0; b=bytes(1<<24)
    while n: k=min(n,len(b)); c=zlib.crc32(b[:k],c); n-=k
    return c
def sparse(f): r=wintypes.DWORD(); ctypes.windll.kernel32.DeviceIoControl(wintypes.HANDLE(msvcrt.get_osfhandle(f.fileno())),0x900C4,None,0,None,0,ctypes.byref(r),None)
def make(path,big,many,front=b'',shifted=True,count=None,note=b''):
    """stored entries written by hand; shifted: offsets do not know about the data in front (like a stub glued on)"""
    with open(path,'wb') as f:
        sparse(f); f.write(front); base=len(front) if shifted else 0; cd=[]
        def add(name,data=None,size=None,crc=None):
            n=size if data is None else len(data); c=crc if data is None else zlib.crc32(data); nb=name.encode(); at=f.tell()-base; z=n>=0xFFFFFFFF
            f.write(struct.pack('<IHHHHHIIIHH',0x04034b50,45 if z else 20,0x800,0,0,0x5a21,c,0xFFFFFFFF if z else n,0xFFFFFFFF if z else n,len(nb),20 if z else 0)+nb+(struct.pack('<HHQQ',1,16,n,n) if z else b''))
            if data is None: f.seek(n-1,1); f.write(b'\0')
            else: f.write(data)
            x=b''.join(struct.pack('<Q',v) for v in ([n,n] if z else [])+([at] if at>=0xFFFFFFFF else [])); x=struct.pack('<HH',1,len(x))+x if x else b''
            cd.append(struct.pack('<IHHHHHHIIIHHHHHII',0x02014b50,(3<<8)|45,45 if x else 20,0x800,0,0,0x5a21,c,0xFFFFFFFF if z else n,0xFFFFFFFF if z else n,len(nb),len(x),0,0,0,0o100644<<16,0xFFFFFFFF if at>=0xFFFFFFFF else at)+nb+x)
        if big: add('큰 파일.bin',size=BIG,crc=CRC)
        for i in range(many): add('폴더 %d/파일 %05d.txt'%(i%50,i),('내용 %d'%i).encode())
        add('끝.txt','마지막'.encode()); start=f.tell()-base; b=b''.join(cd); f.write(b); n=len(cd) if count is None else count; at=f.tell()-base
        if big or many>=65535: f.write(struct.pack('<IQHHIIQQQQ',0x06064b50,44,45,45,0,0,n,n,len(b),start)+struct.pack('<IIQI',0x07064b50,0,at,1)+struct.pack('<IHHHHIIH',0x06054b50,0,0,min(n,0xFFFF),min(n,0xFFFF),min(len(b),0xFFFFFFFF),min(start,0xFFFFFFFF),len(note)))
        else: f.write(struct.pack('<IHHHHIIH',0x06054b50,0,0,n&0xFFFF,n&0xFFFF,len(b),start,len(note)))
        f.write(note)
    return len(cd)
def second(p,want,what,full=True):
    with zipfile.ZipFile(p) as z: i=z.infolist(); ok(what+': Python counts %d'%want,len(i)==want,len(i)); ok(what+': Unix rights kept',all(x.external_attr>>16==0o100644 for x in i if x.create_system==3) and sum(x.create_system==3 for x in i)>=want-3)
    if full: r=subprocess.run(['7z','t',p],capture_output=True); o=r.stdout.decode('utf-8','replace'); ok(what+': 7-Zip tests it without errors',r.returncode==0 and 'Everything is Ok' in o,o[-300:])
shutil.rmtree(D,ignore_errors=True); os.makedirs(D); P=lambda n:os.path.join(D,n); CRC=zcrc(BIG); new=P('새 파일.txt'); open(new,'wb').write('새 내용'.encode()); STUB=b'MZ'+os.urandom(70000)
try:
    for name,big,many,front,shifted in (('many',0,70000,b'',True),('edge',0,65534,b'',True),('front',0,300,STUB,True),('frontmany',0,70000,STUB,True),('frontfixed',0,300,STUB,False),('big',1,3,b'',True),('both',1,70000,b'',True),('frontbig',1,3,STUB,True)):
        p=P(name+'.zip'); n=make(p,big,many,front,shifted,note='긴 설명'.encode() if name=='front' else b''); second(p,n,name+' as made',False)
        c,o=tool('count',p); ok(name+': entries',(c,o)==(0,str(n)),(c,o)); c,o=tool('test',p); ok(name+': test reads every file',c==0 and o.split()[0]==str(n),(c,o)); size=os.path.getsize(p)
        c,o=tool('add',p,new,''); ok(name+': add a file',c==0,o); ok(name+': nothing thrown away',os.path.getsize(p)>=size,(size,os.path.getsize(p))); second(p,n+1,name+' after adding')
        if front: ok(name+': the data in front is still there',open(p,'rb').read(len(front))==front)
        if name=='front': ok('comment kept','긴 설명'.encode() in open(p,'rb').read()[-200:])
        c,o=tool('remove',p,'끝.txt'); ok(name+': take one out',c==0,o); second(p,n,name+' after taking out',not big)
        with zipfile.ZipFile(p) as z: ok(name+': the right ones are there','끝.txt' not in z.namelist() and z.read('새 파일.txt').decode()=='새 내용')
        ok(name+': no left-overs',sorted(os.listdir(D))==sorted([name+'.zip','새 파일.txt']),os.listdir(D)); os.remove(p)
    p=P('note.zip'); make(p,0,300,note=b'a note with PK\x05\x06 inside, 22 more bytes follow'); c,o=tool('count',p); ok('end mark inside the comment',(c,o)==(0,'301'),(c,o)); os.remove(p)
    # damaged: an error, never an empty or shorter list; and changing it must leave every byte alone
    make(P('m.zip'),0,70000); whole=open(P('m.zip'),'rb').read(); make(P('s.zip'),0,300); small=open(P('s.zip'),'rb').read(); cdat=whole.index(b'PK\1\2'); scd=small.index(b'PK\1\2')
    def bend(b,at,v): b=bytearray(b); b[at:at+len(v)]=v; return bytes(b)
    e=whole.rindex(b'PK\6\6'); se=small.rindex(b'PK\5\6')
    for what,b in (('cut in the middle of a file',whole[:cdat//2]),('cut in the middle of the list',whole[:cdat+(len(whole)-cdat)//2]),('without the last bytes',whole[:-10]),('count too high',bend(whole,e+32,struct.pack('<Q',70005))),('count zero',bend(whole,e+24,struct.pack('<QQ',0,0))),('count and size zero',bend(whole,e+24,struct.pack('<QQQ',0,0,0))),('small, count too low',bend(small,se+8,struct.pack('<HH',300,300))),('small, all zero',bend(small,se+8,struct.pack('<HHII',0,0,0,0))),('broken in the middle of the list',bend(small,scd+5000,b'\xee'*40)),('list moved',bend(small,se+16,struct.pack('<I',scd+90000)))):
        p=P('x.zip'); open(p,'wb').write(b); c,o=tool('count',p); fine=False; ok(what+': '+('found anyway' if fine else 'an error'),(c==0 and o=='301') if fine else c!=0,(c,o)); c,o=tool('test',p); ok(what+': the test does not say it is fine',fine or c!=0,(c,o)); c,o=tool('add',p,new,''); ok(what+': '+('can be changed' if fine else 'not changed at all'),c==0 if fine else c!=0 and open(p,'rb').read()==b,(c,o))
    # one file is damaged from before: still changeable, the others stay right
    i=small.index('내용 7'.encode()); p=P('x.zip'); open(p,'wb').write(bend(small,i+3,b'\0')); c,o=tool('test',p); ok('damaged file: found by the test',c!=0,o); c,o=tool('add',p,new,''); ok('damaged file: the rest can be changed',c==0,o)
    with zipfile.ZipFile(p) as z: ok('damaged file: nothing else lost',len(z.namelist())==302 and z.testzip()=='폴더 7/파일 00007.txt',z.testzip())
    z=zipfile.ZipFile(P('empty.zip'),'w'); z.close(); c,o=tool('count',P('empty.zip')); ok('a really empty ZIP is empty',(c,o)==(0,'0'),(c,o)); c,o=tool('test',P('empty.zip')); ok('but testing nothing is not "fine"',c!=0,(c,o)); c,o=tool('add',P('empty.zip'),new,''); ok('and can be filled',c==0,o); second(P('empty.zip'),1,'filled')
finally:
    if 'keep' not in sys.argv: shutil.rmtree(D,ignore_errors=True)
print('ok %d fail %d'%tuple(N)); sys.exit(N[1])
