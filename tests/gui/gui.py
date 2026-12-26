# 보이지 않는 데스크톱에서 창을 실제로 조작하는 시험. bin\dev 에 빌드한 앱의 사본을 자기 설정 · 지어낸 파일로 돌림 (설치된 앱 · 진짜 드라이브 · 단축키는 건드리지 않음)
#   python tests/gui/t_windows.py   (Python 3 + Pillow)
import sys,os,time,shutil,json,ctypes as C
HERE=os.path.dirname(os.path.abspath(__file__)); ROOT=os.path.dirname(os.path.dirname(HERE)); sys.path.insert(0,HERE); from desk import *
u.PostMessageW.argtypes=[W.HWND,W.UINT,W.WPARAM,W.LPARAM]; u.SendMessageW.argtypes=[W.HWND,W.UINT,W.WPARAM,C.c_void_p]; k.SetEnvironmentVariableW.argtypes=[W.LPCWSTR,W.LPCWSTR]
sys.stdout.reconfigure(encoding='utf-8'); import atexit; ALL=[]; atexit.register(lambda:[a.kill() for a in ALL if a.code() is None])   # only processes started here
SRC=os.path.join(ROOT,'bin','dev'); RUN=os.path.join(ROOT,'bin',os.environ.get('SWIFT_GUI','gui')); OUT=os.path.join(ROOT,'bin','shots'); os.makedirs(OUT,exist_ok=True)
def setup(settings,keep=False):
    if not keep:
        shutil.rmtree(RUN,ignore_errors=True); os.makedirs(RUN)
    for f in os.listdir(SRC):
        p=os.path.join(SRC,f)
        if os.path.isfile(p): shutil.copy2(p,RUN)
    open(os.path.join(RUN,'portable.txt'),'w').close(); open(os.path.join(RUN,'swift-test'),'w').close(); d=os.path.join(RUN,'data'); os.makedirs(d,exist_ok=True)
    base={'boot.anim':False,'update.auto':False,'theme':'dark','lang':'ko','setup.done':True,'mode.asked':True}; base.update(settings); p=os.path.join(d,'settings.json')
    if keep and os.path.exists(p): b=json.load(open(p,encoding='utf-8')); b.update(settings); base=b
    json.dump(base,open(p,'w',encoding='utf-8'),ensure_ascii=False)
DRV=os.path.join(RUN,'drive')
def drive(fm=True):   # made-up files only: both panes and the index look at this folder, never at the real drives
    import random; r=random.Random(4); w='여름휴가 회의록 예산안 발표자료 사진 영수증 계약서 노트 Report Budget Holiday Invoice draft'.split(); e='md pdf jpg png xlsx mp4 zip hwp txt'.split()
    for i in range(40):
        d=os.path.join(DRV,['문서','사진','프로젝트','보관'][i%4],['2024','2025','2026'][i%3],'%s %d'%(w[i%len(w)],i)); os.makedirs(d)
        for j in range(30): open(os.path.join(d,'%s %d %s.%s'%(r.choice(w),j,r.choice(['최종','v2','(1)','원본']),r.choice(e))),'wb').write(b'x'*r.randint(0,90000))
    if fm:
        t=lambda p,s='name':{'loc':os.path.join(DRV,p),'sort':s,'desc':False,'lock':False,'view':'Details'}
        json.dump({'a':[t('문서\\2025')],'b':[t('사진\\2025')],'ca':0,'cb':0,'active':0,'split':.5,'dual':True,'stacked':False,'places':True,'dock':0,'dockh':220},open(os.path.join(RUN,'data','fm.json'),'w',encoding='utf-8'))
ENV={'NOWKIT_AUTOSTART_SIM':os.path.join(RUN,'sim.json'),'SWIFT_TEST_DRIVES':DRV}
class App(Proc):
    def __init__(s,args='',env=None): e=dict(ENV); e.update(env or {}); Proc.__init__(s,'"%s\\SwiftHaul.exe" %s'%(RUN,args),RUN,None,e); ALL.append(s)
    def win(s,part=None,wait=20,minw=150):
        e=time.time()+wait
        while time.time()<e:
            for h in s.tops(minw):
                if part is None or part in title(h): return h
            if s.code() is not None: raise SystemExit('exited %s'%s.code())
            time.sleep(.1)
        raise SystemExit('no window %s: %s'%(part,[title(h) for h in s.tops(1)]))
def kids(h):
    r=[]
    def f(c,_):
        if u.IsWindowVisible(c): r.append(c)
        return True
    u.EnumChildWindows(h,P(f),0); return r
def cls(h): b=C.create_unicode_buffer(200); u.GetClassNameW(h,b,200); return b.value
def click(h,x,y,right=False,dbl=False):
    l=(y<<16)|(x&0xffff); dn,up,bt=(0x204,0x205,2) if right else (0x201,0x202,1); u.PostMessageW(h,0x200,0,l); u.PostMessageW(h,dn,bt,l); u.PostMessageW(h,up,0,l)
    if dbl: u.PostMessageW(h,0x203,1,l); u.PostMessageW(h,up,0,l)
    time.sleep(.25)
def typ(h,s):
    for c in s: u.PostMessageW(h,0x102,ord(c),1)
    time.sleep(.2)
def key(h,vk): u.PostMessageW(h,0x100,vk,1); u.PostMessageW(h,0x101,vk,0xC0000001); time.sleep(.2)
def edits(h): return [c for c in kids(h) if 'EDIT' in cls(c).upper()]
def settext(h,t): b=C.create_unicode_buffer(t); u.SendMessageW(h,12,0,C.cast(b,C.c_void_p)); time.sleep(.1)
def pic(h,n,sc=1): p=os.path.join(OUT,n+'.png'); shot(h,p); print(p,rect(h)); return p
def close(a):
    for h in a.tops(1): u.PostMessageW(h,0x112,0xF060,0)
    for _ in range(60):
        if a.code() is not None: return a.code()
        time.sleep(.1)
    a.kill(); return 'killed'

def host(a):
    r=[]
    def f(x,_):
        d=W.DWORD(); u.GetWindowThreadProcessId(x,C.byref(d))
        if d.value==a.pid and title(x)=='SwiftHaul host': r.append(x)
        return True
    u.EnumWindows(P(f),0); return r[0]
def hot(a): u.PostMessageW(host(a),0x312,0x51F1,0)
def modebar(h): return [c for c in kids(h) if abs(rect(c)[1]-rect(h)[1])<12 and rect(c)[3]<50*3 and rect(c)[2]>300][0]
def until(f,s=10,what=''):
    e=time.time()+s
    while time.time()<e:
        r=f()
        if r: return r
        time.sleep(.01)
    raise SystemExit('timeout '+what)
N=[0,0]
def ok(name,c,extra=''):
    N[0 if c else 1]+=1; print(('ok   ' if c else 'FAIL ')+name+(' '+str(extra) if extra!='' else ''))
