# SwiftCommand by hand: one pane, tree, new menu, rename, undo, recycle bin (a test bin), groups, layouts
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
d=prep(True,'',extra={'fm.askdel':False}); a=App(''); h=a.win('Swift'); time.sleep(2)
def grid(): return max([c for c in kids(h) if rect(c)[3]>300 and rect(c)[2]>400 and 'app' in cls(c) and rect(c)[1]>rect(h)[1]+100],key=lambda c:rect(c)[2]*rect(c)[3])
def bar(): return [c for c in kids(h) if 38<=rect(c)[3]<=44 and rect(c)[2]>700 and rect(c)[1]-rect(h)[1]<60 and rect(c)[1]-rect(h)[1]>30][0]
def tree(): return [c for c in kids(h) if rect(c)[3]>500 and 200<rect(c)[2]<260][0]
def menus(): return [x for x in a.tops(60) if x!=h]
g=grid(); b=bar(); t=tree(); print(rect(g),rect(b),rect(t)); names=lambda p=d:sorted(os.listdir(p)); n0=names()
click(b,220,20); m=until(menus,5,'new menu'); time.sleep(.8); pic(m[0],'e-new'); key(m[0],0x28); key(m[0],0x0D); time.sleep(.8); q=[x for x in a.tops() if x!=h]; ok('New > Folder asks for the name',len(q)==1); e=edits(q[0])[0]; settext(e,'만든 폴더'); key(e,0x0D); until(lambda:os.path.isdir(os.path.join(d,'만든 폴더')),5,'folder'); time.sleep(.8)
def pick(i=1): # toolbar undo
    click(b,508,20)
click(b,502,20); time.sleep(1.2); ok('Undo takes the new folder away',names()==n0,set(names())^set(n0)); ok('it lies in the bin',any(x.startswith('$R') for x in os.listdir(os.path.join(RUN,'data','test-bin'))))
click(g,120,26*4+10); time.sleep(.3); key(g,0x71); time.sleep(.4); ed=[x for x in edits(h) if rect(x)[1]>rect(g)[1]]; ok('F2 on a file',len(ed)>=1,[title(x) for x in ed]); old=title(ed[0]); settext(ed[0],'고친 이름'+os.path.splitext(old)[1]); key(ed[0],0x0D); time.sleep(1); ok('renamed',old not in names()); click(b,502,20); time.sleep(1); ok('Undo gives the name back',names()==n0)
click(g,120,26*5+10); time.sleep(.3); key(g,0x2E); until(lambda:len(names())==len(n0)-1,8,'delete'); time.sleep(.8); r=rect(t); click(t,70,27*7+10); time.sleep(1); pic(h,'e-bin'); gone=(set(n0)-set(names())).pop(); g=grid(); click(g,120,26*1+40,dbl=True); time.sleep(.8); q=[x for x in a.tops() if x!=h]; ok('double click in the bin asks',len(q)==1); bt=[c for c in kids(q[0]) if title(c)=='되살리기'][0]; click(bt,rect(bt)[2]//2,rect(bt)[3]//2); time.sleep(1.5); ok('the double-clicked thing is back where it was','만든 폴더' in names() or names()==n0)
click(t,70,27*2+10); time.sleep(1); click(t,17,27*2+10); time.sleep(1); pic(h,'e-tree')
click(b,650,20); time.sleep(.6); m=menus(); ok('sort menu',len(m)>=1); pic(m[0],'e-sort'); key(m[0],0x1B); time.sleep(.3)
g=grid(); click(g,120,26*4+10,right=True); time.sleep(.8); m=menus(); pic(m[0],'e-menu'); key(m[0],0x1B); time.sleep(.3); ok('ends',close(a)==0)
s=json.load(open(os.path.join(RUN,'data','fm.json'),encoding='utf-8')); ok('layout is kept',s['one']==True)
log=open(os.path.join(RUN,'data','log.txt'),encoding='utf-8-sig').read() if os.path.exists(os.path.join(RUN,'data','log.txt')) else ''; ok('no errors in the log','Exception' not in log and '오류' not in log)
print('ok %d fail %d'%tuple(N))
