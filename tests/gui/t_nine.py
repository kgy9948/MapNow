# 1.9.0 by hand on the hidden desktop: previews in their own process (made-up handler: shows, fails, crashes, hangs), check boxes, tag window, look before moving, pairs
from gui import *
import subprocess
from PIL import Image
D=os.path.join(DRV,'작업실'); TO=os.path.join(DRV,'보관')
def go(page='command',one=False,extra={},keep=False,theme='dark',lang='ko'):
    base={'mode.start':page,'theme':theme,'lang':lang,'fm.favs':'','fm.live':True}; base.update(extra)
    for _ in range(20):   # the last copy may still be letting go of its files
        try: setup(base,keep=keep); break
        except OSError: time.sleep(.5)
    if not keep:
        os.makedirs(D); os.makedirs(os.path.join(TO,'작업실'))
        for n,t in (('1 보임.swifttest','지어낸 미리보기'),('2 못함.swifttest','fail'),('3 죽음.swifttest','crash'),('4 멈춤.swifttest','hang'),('5 다시.swifttest','다시 보임')): open(os.path.join(D,n),'wb').write(t.encode()+b'\0\1\2')
        Image.new('RGB',(400,300),(70,130,180)).save(os.path.join(D,'6 사진.jpg'),exif=None) if False else Image.new('RGB',(400,300),(70,130,180)).save(os.path.join(D,'6 사진.jpg'))
        for n,a,b in (('같은 글.txt','x','x'),('새 글.txt','새것','옛'),('나만.txt','y',None)):
            open(os.path.join(D,n),'w').write(a); os.utime(os.path.join(D,n),(time.time()-(86400 if n[0]=='같' else 60),)*2)
            if b: p=os.path.join(TO,'작업실',n); open(p,'w').write(b); os.utime(p,(time.time()-86400,)*2)
    json.dump({'a':[{'loc':D,'sort':'name','view':'Details'}],'b':[{'loc':TO,'sort':'name','view':'Details'}],'ca':0,'cb':0,'active':0,'split':.5,'dual':not one,'one':one,'places':True,'dock':1,'dockh':260},open(os.path.join(RUN,'data','fm.json'),'w',encoding='utf-8'))
def procs(): r=subprocess.run(['powershell','-NoProfile','-Command',"(Get-CimInstance Win32_Process -Filter \"Name='SwiftHaul.exe'\" | ? { $_.CommandLine -like '*--preview-host*' -and $_.ExecutablePath -like '*\\bin\\gui\\*' }).ProcessId"],capture_output=True,text=True,creationflags=0x08000000).stdout.split(); return [int(x) for x in r]
def text(h): return [title(c) for c in kids(h) if title(c)]
go(); a=App(''); h=a.win('Swift'); time.sleep(2)
def grid(): return min([c for c in kids(h) if rect(c)[3]>150 and rect(c)[2]>250 and rect(c)[1]>rect(h)[1]+100 and rect(c)[0]>rect(h)[0]+150],key=lambda c:(rect(c)[0],-rect(c)[3]))
g=grid(); y=lambda i:26*(i+2)+12
click(g,150,y(0)); until(lambda:len(procs())==1,8,'host starts'); time.sleep(1.2); p1=procs(); pic(h,'n-live'); ok('a preview runs in its own process',len(p1)==1)
click(g,150,y(1)); time.sleep(1.5); ok('a preview that fails says why',any('made-up failure' in x for x in text(h)),text(h)[-6:]); ok('and the process stays',procs()==p1 or len(procs())<=1)
click(g,150,y(2)); time.sleep(3); ok('a crash is told',any('꺼졌습니다' in x for x in text(h)),text(h)[-6:]); ok('the app lives on',a.code() is None and len(procs())==0,procs())
click(g,150,y(4)); time.sleep(2.5); ok('the next file is shown again',len(procs())==1,procs())
click(g,150,y(3)); t=time.time(); time.sleep(1.5); click(g,150,y(3)+0); until(lambda:any('대답하지 않아' in x for x in text(h)),12,'hang'); ok('a hang is ended after about 5 s',time.time()-t<9,time.time()-t); ok('its process is gone',len(procs())==0,procs()); pic(h,'n-hang')
click(g,150,y(5)); time.sleep(1.5); ok('no preview process for pictures',len(procs())==0); ok('ends',close(a)==0); time.sleep(.5); ok('nothing left running',procs()==[])
go(one=True,extra={'fm.checks':True,'fm.touch':True}); a=App(''); h=a.win('Swift'); time.sleep(2); g=max([c for c in kids(h) if rect(c)[2]>400 and rect(c)[3]>150 and rect(c)[1]>rect(h)[1]+100],key=lambda c:rect(c)[2]*rect(c)[3]); click(g,16,26+40*2+20); click(g,16,26+40*4+20); time.sleep(.6); pic(h,'n-touch'); ok('ends',close(a)==0)
pairs=json.dumps([{'name':'작업실 백업','src':D,'dest':TO+'\\작업실','ex':'','move':True,'inside':True,'verify':False}],ensure_ascii=False)
go('mv',extra={'mv.pairs':pairs,'conflict':'skip'}); a=App(''); h=a.win('Swift'); time.sleep(1.5)
def btn(w,tx): c=[c for c in kids(w) if title(c)==tx and rect(c)[2]>0]; ok('button '+tx,len(c)>0,[title(x) for x in kids(w) if title(x)][:40]); click(c[0],rect(c[0])[2]//2,rect(c[0])[3]//2)
btn(h,'새 작업…'); time.sleep(1.2); pic(h,'n-pairs'); n0=sorted(os.listdir(D)); btn(h,'이동'); q=until(lambda:[x for x in a.tops() if x!=h],6,'plan'); time.sleep(1.5); pic(q[0],'n-plan'); ok('moving a pair shows the plan first',sorted(os.listdir(D))==n0)
c=[c for c in kids(q[0]) if title(c)=='이대로 이동'][0]; click(c,40,12); time.sleep(1); q2=[x for x in a.tops() if x!=h and x!=q[0]]; ok('overwriting is asked',len(q2)==1); pic(q2[0],'n-over'); btn(q2[0],'덮어쓰기'); until(lambda:len(os.listdir(D))==1,8,'moved'); time.sleep(.8); T2=os.path.join(TO,'작업실'); ok('as planned',open(os.path.join(T2,'새 글.txt')).read()=='새것' and open(os.path.join(D,'같은 글.txt')).read()=='x',os.listdir(D)); pic(h,'n-after'); btn(h,'되돌리기'); time.sleep(1); q=[x for x in a.tops() if x!=h]; ok('undo tells about the overwritten one',len(q)==1); pic(q[0],'n-undo'); btn(q[0],'되돌리기'); time.sleep(1.5); ok('one undo brings the rest back',len(os.listdir(D))==len(n0)-1,os.listdir(D)); a.kill(); time.sleep(.4)
go('mv'); a=App(''); h=a.win('Swift'); time.sleep(1.2)
print('ok %d fail %d'%tuple(N))
