# questions before something is lost: no recycle bin, nothing undone quietly, format refused. Made-up drive and files only
from gui import *
import random
r=random.Random(2)
def prep(one=True,group='',view='Details',theme='dark',lang='ko',extra={}):
    setup(dict({'mode.start':'command','theme':theme,'lang':lang,'fm.favs':''},**extra)); d=os.path.join(DRV,'작업실'); names='견적서 회의록 여행계획 가족사진 노트 보고서 악보 레시피'.split(); os.makedirs(os.path.join(d,'새 집')); os.makedirs(os.path.join(d,'2025 정리','안쪽')); os.makedirs(os.path.join(DRV,'보관'))
    from PIL import Image
    for i in range(26):
        p=os.path.join(d,'%s %d.%s'%(r.choice(names),i,r.choice('pdf txt md zip hwp mp3'.split()))); open(p,'wb').write(b'x'*r.choice([0,900,40000,2000000])); t=time.time()-r.choice([100,90000,400000,900000,3e6,3e7,9e7]); os.utime(p,(t,t))
    for i in range(6): Image.new('RGB',(640+i*160,480+i*90),(40*i,120,200-30*i)).save(os.path.join(d,'사진 %d.png'%i))
    json.dump({'a':[{'loc':d,'sort':'name','desc':False,'lock':False,'view':view,'group':group}],'b':[{'loc':os.path.join(d,'새 집'),'sort':'name','view':'Details'}],'ca':0,'cb':0,'active':0,'split':.5,'dual':not one,'one':one,'places':True,'dock':0,'dockh':220},open(os.path.join(RUN,'data','fm.json'),'w',encoding='utf-8')); return d
d=prep(True,'',extra={'fm.askdel':False}); a=App('',{'SWIFT_TEST_NOBIN':'1'}); h=a.win('Swift'); time.sleep(2)
def grid(): return max([c for c in kids(h) if rect(c)[3]>300 and rect(c)[2]>400 and 'app' in cls(c) and rect(c)[1]>rect(h)[1]+100],key=lambda c:rect(c)[2]*rect(c)[3])
def bar(): return [c for c in kids(h) if 38<=rect(c)[3]<=44 and rect(c)[2]>700 and rect(c)[1]-rect(h)[1]<60 and rect(c)[1]-rect(h)[1]>30][0]
def tree(): return [c for c in kids(h) if rect(c)[3]>500 and 200<rect(c)[2]<260][0]
def menus(): return [x for x in a.tops(60) if x!=h]
g=grid(); b=bar(); t=tree(); print(rect(g),rect(b),rect(t)); names=lambda p=d:sorted(os.listdir(p)); n0=names()
def dlg(): return [x for x in a.tops() if x!=h]
def press(q,tx): c=[c for c in kids(q) if title(c)==tx][0]; click(c,rect(c)[2]//2,rect(c)[3]//2)
click(g,120,26*4+10); time.sleep(.3); key(g,0x2E); q=until(dlg,5,'ask'); time.sleep(.5); pic(q[0],'s-nobin'); ok('without a bin it asks although asking is off',len(q)==1 and names()==n0); press(q[0],'취소'); time.sleep(.6); ok('Cancel keeps the file',names()==n0)
key(g,0x2E); q=until(dlg,5,'ask'); time.sleep(.4); press(q[0],'완전히 지우기'); until(lambda:len(names())==len(n0)-1,8,'erase'); time.sleep(.8); click(b,502,20); q=until(dlg,5,'no undo'); time.sleep(.5); pic(q[0],'s-noundo'); ok('Undo says that it cannot be undone',len(q)==1); press(q[0],'확인'); time.sleep(.6)
click(t,70,27*7+10); time.sleep(1.2); g=grid(); click(g,120,26*1+10,right=True); m=until(menus,5,'drive menu'); time.sleep(.6); pic(m[0],'s-drive'); key(m[0],0x26); key(m[0],0x0D); q=until(dlg,5,'format'); time.sleep(.6); pic(q[0],'s-format'); ok('Format of the drive with the app is refused',len(q)==1 and '확인' in [title(c) for c in kids(q[0])] and '포맷' not in [title(c) for c in kids(q[0])],[[title(c) for c in kids(x)] for x in q]); press(q[0],'확인'); time.sleep(.6)
ok('ends',close(a)==0); print('ok %d fail %d'%tuple(N))
