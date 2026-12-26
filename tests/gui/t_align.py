# 모양 B "글자 맞춤": 막대 · 찾기 창에서 글자를 진짜로 쳐서, 그림의 점으로 맞춤 선 · 띠 · 움직임을 봄
#   python tests/gui/t_align.py      (SWIFT_SCALE=1.5 로 큰 배율)
from gui import *
from PIL import Image
from t_pages import probe,PF,S
FILL={'dark':(41,154,234),'light':(10,111,184)}
def files():
    shutil.rmtree(DRV,ignore_errors=True); d=os.path.join(DRV,'앨범','2026'); os.makedirs(d)
    for n in ['사진 모음.zip','가족사진 봄.jpg','우리 가족 여행 사진 03.jpg','증명사진.png','사진첩.pdf','Holiday photo 7.jpg','Photo.png','my photo list.txt','아주 길고 긴 이름의 여행 기록 모음집 가운데 하나인 바닷가 사진 정리한 것 마지막 판 (최종).docx','😀 사진 👨‍👩‍👧.png','صورة photo قديمة.png','report photo 1.txt','IMG_2041.jpg','IMG_2042.jpg','resume.pdf','résumé.docx']: open(os.path.join(d,n),'wb').write(b'x'*1234)
def start(th,mot='1',extra=None): s={'mode.start':'search','hot.form':'bar','find.look':'B','theme':th,'tray.told':True}; s.update(extra or {}); setup(s); files(); a=App('--tray',{'SWIFT_TEST_MOTION':mot,'SWIFT_TEST_PROBE':PF}); time.sleep(3); hot(a); return a,until(lambda:[x for x in a.tops(300) if '막대' in title(x) or 'bar' in title(x)],10)[0]
def img(h,n): p=os.path.join(OUT,n+'.png'); shot(h,p); return Image.open(p).convert('RGB')
def runs(im,y,pred):   # x ranges in a line where pred holds
    r=[]; s=None
    for x in range(im.width):
        if pred(im.getpixel((x,y))):
            if s is None: s=x
        elif s is not None: r.append((s,x)); s=None
    if s is not None: r.append((s,im.width))
    return r
def band(im,y,col): n=lambda p:sum(abs(a-b) for a,b in zip(p,col))<80; r=[x for x in runs(im,y,n) if x[1]-x[0]>1 and (x[0]>20 or x[1]-x[0]>9)]; return (r[0][0],r[-1][1]) if r else None
def put(ed,s):
    for c in s: u.PostMessageW(ed,0x102,ord(c),1)
def clear(ed): settext(ed,'')
if __name__=='__main__':
    rh=lambda i:round(58*S)+round(4*S)+round(42*S)*i
    for th in ('dark','light'):
        a,h=start(th); ed=edits(h)[0]; time.sleep(.4); im=img(h,'al-%s-empty'%th); b0=band(im,round(50*S),FILL[th]); ax=b0[0]; w=im.width; ok('%s: a thin line at 40 %% when empty'%th,b0[1]-b0[0]<=round(3*S) and abs(ax-w*.4)<4*S,b0)
        put(ed,'사'); t=time.time(); time.sleep(.09); f1=img(h,'al-%s-f1'%th); f2=img(h,'al-%s-f2'%th); time.sleep(.7); f9=img(h,'al-%s-f9'%th); n=round((f9.height-58*S-30*S)/(42*S)); y=[rh(i)+round(3*S) for i in range(n)]
        bs=[band(f9,x,FILL[th]) for x in y]; hit=[b for b in bs if b]; ok('%s: the band stands under the typed letter in all %d rows'%(th,n),n>=6 and len(hit)>=6 and all(abs(b[0]-ax)<=1 and abs(b[1]-hit[0][1])<=1 for b in hit),bs); ok('%s: rows were on their way in between'%th,f1.tobytes()!=f9.tobytes())
        put(ed,'진'); time.sleep(.8); g=img(h,'al-%s-word'%th); b2=band(g,round(50*S),FILL[th]); ok('%s: the band grew with the word'%th,b2[0]==hit[0][0] and b2[1]>hit[0][1]+8*S,(hit[0],b2))
        key(ed,0x28); key(ed,0x28); key(ed,0x09); time.sleep(.08); img(h,'al-%s-open1'%th); time.sleep(.7); o=img(h,'al-%s-open'%th); bo=band(o,o.height-round(40*S),FILL[th]); ok('%s: Tab opens the band to the whole area'%th,bo and bo[0]<4 and bo[1]>w-4,bo); key(ed,0x1B); time.sleep(.7); c=img(h,'al-%s-back'%th); bc=band(c,round(50*S),FILL[th]); ok('%s: Esc closes it, the bar stays'%th,u.IsWindowVisible(h) and bc==b2 and c.height==g.height,(bc,b2))
        p=probe(a); ok('%s: nothing runs when nothing moves'%th,p['clocks']==0,p['clocks']); fr=p['frames']; time.sleep(1.5); ok('%s: no frames at rest'%th,probe(a)['frames']==fr)
        # 빨리 이어 치기: 움직이는 중에도 받아들임, 마지막 결과가 맞음
        clear(ed); time.sleep(.5); put(ed,'photo'); time.sleep(.9); q=img(h,'al-%s-photo'%th); ok('%s: typed fast, letters kept'%th,title(ed)=='photo',title(ed))
        for name,s in (('cho','ㅅㅈ'),('keys','tkwls'),('two','사진 가족'),('cond','ext:jpg 사진'),('glob','IMG_*.jpg'),('path','2026'),('mark','resume'),('calc','12*3'),('none','zzqx')): clear(ed); settext(ed,s); time.sleep(.9); q=img(h,'al-%s-%s'%(th,name)); b=band(q,round(50*S),FILL[th]); ok('%s: %s stands at the line'%(th,name),b and abs(b[0]-ax)<=1,b)
        # 메뉴로 A 로, 다시 B 로
        clear(ed); settext(ed,'사진'); time.sleep(.6); key(ed,0x79); m=until(lambda:[x for x in a.tops(100) if x!=h],8,'menu')[0]; pic(m,'al-%s-menu'%th); key(m,0x28); key(m,0x0D); h2=until(lambda:[x for x in a.tops(300) if ('막대' in title(x)) and x!=h],10,'A')[0]; time.sleep(.8); e2=edits(h2)[0]; ia=img(h2,'al-%s-A'%th); ok('%s: menu changes to A, words kept'%th,title(e2)=='사진' and rect(h2)[2]<rect(h)[2] if u.IsWindow(h) else title(e2)=='사진' and ia.width<w,(title(e2),ia.width,w))
        s=json.load(open(os.path.join(RUN,'data','settings.json'),encoding='utf-8-sig')); ok('%s: kept as the standard'%th,s.get('find.look','A') in('A',None)); key(e2,0x1B); time.sleep(.3); ok('%s: Esc hides the bar'%th,not u.IsWindowVisible(h2)); a.kill(); time.sleep(.4)
    # 움직임을 끈 Windows: 처음부터 끝 모습
    a,h=start('dark','0'); ed=edits(h)[0]; put(ed,'사진'); time.sleep(.5); x=img(h,'al-still1'); time.sleep(.5); y=img(h,'al-still2'); p=probe(a); ok('no movement when Windows says so',p['frames']==0 and x.crop((0,60,x.width,x.height)).tobytes()==y.crop((0,60,y.width,y.height)).tobytes(),p['frames']); a.kill(); time.sleep(.4)
    # 찾기 창
    setup({'mode.start':'search','find.look':'B','theme':'light','tray.told':True}); files(); a=App('',{'SWIFT_TEST_MOTION':'1','SWIFT_TEST_PROBE':PF}); h=a.win('Swift'); time.sleep(3); ed=edits(h)[0]; put(ed,'사진'); time.sleep(1); im=img(h,'al-window'); fr=probe(a)['frames']; ys=range(round(150*S),round(330*S),round(31*S)); bs=[band(im,yy,FILL['light']) for yy in ys]; ok('search window: one line through all rows',all(bs) and len(set(b[0] for b in bs))==1,bs); grid=max([c for c in kids(h) if rect(c)[2]>500],key=lambda c:rect(c)[2]*rect(c)[3]); u.PostMessageW(grid,0x20A,(-120&0xffff)<<16,0); time.sleep(.5); ok('scrolling does not animate',probe(a)['frames']==fr,(fr,probe(a)['frames']))
    ok('ends',close(a)==0); s=open(os.path.join(RUN,'data','log.txt'),encoding='utf-8-sig').read() if os.path.exists(os.path.join(RUN,'data','log.txt')) else ''; ok('log is clean','오류' not in s and 'Exception' not in s,s[-500:]); print('ok %d fail %d'%tuple(N))
