from gui import *
setup({'mode.start':'search','find.clear':False}); drive(); a=App(''); h=a.win('Swift'); time.sleep(1.5); ed=edits(h)[0]
def grid(): return max([c for c in kids(h) if rect(c)[2]>500 and rect(c)[3]>400 and rect(c)[1]>rect(h)[1]+100],key=lambda c:rect(c)[2]*rect(c)[3])
def foot(): return [title(c) for c in kids(h) if 'STATIC' in cls(c).upper() and ('개' in title(c) or '⚠' in title(c))]
g=grid(); print(cls(g),rect(g)); settext(ed,'영수증 hwp'); time.sleep(.6); n0=foot(); print(n0)
# live: a new file shows up by itself
p=os.path.join(DRV,'문서','영수증 방금 만든 것.hwp'); open(p,'w').write('x'); t9=time.time(); until(lambda:foot()[0].split('개')[0]!=n0[0].split('개')[0],30,'live'); ok('new file appears while the words stay (%.1f s)'%(time.time()-t9),foot()[0].split('개')[0]!=n0[0].split('개')[0],(n0,foot()))
settext(ed,'"영수증 방금"'); until(lambda:foot()[0].startswith('1개'),15,'found'); time.sleep(.3); click(g,200,42); time.sleep(.3); key(g,0x71); until(lambda:len(edits(h))>1,25,'name box'); e2=[x for x in edits(h) if x!=ed]; ok('F2 opens the name box',len(e2)==1 and title(e2[0])=='영수증 방금 만든 것.hwp'); [(open(os.path.join(DRV,'문서','영수증 방금 %d.txt'%i),'w').close(),time.sleep(.5)) for i in range(5)]; ok('the box stays while other files change',u.IsWindow(e2[0]) and len(edits(h))>1); [os.remove(os.path.join(DRV,'문서','영수증 방금 %d.txt'%i)) for i in range(5)]; settext(e2[0],'영수증 새 이름.hwp'); key(e2[0],0x0D); time.sleep(.8); ok('renamed on disk',os.path.exists(os.path.join(DRV,'문서','영수증 새 이름.hwp')) and not os.path.exists(p)); settext(ed,'"새 이름"'); time.sleep(1.2); ok('index has the new name',foot()[0].startswith('1개'),foot())
# right-click menu
click(g,200,42,right=True); time.sleep(.6); m=[x for x in a.tops() if x!=h]; ok("menu",len(m)>=1); pic(m[0],'menu'); 
for _ in range(3): key(m[0],0x28)
key(m[0],0x0D); time.sleep(1.2); ok('menu: show in SwiftCommand',title(h).startswith('SwiftCommand'),title(h)); pic(h,'showin')
b=modebar(h); click(b,60,18); time.sleep(1); ed=edits(h)[0]; ok('back in SwiftSearch, words kept',title(ed)=='"새 이름"'); g=grid()
# wrong words, slow words
settext(ed,'size:abc'); time.sleep(.5); ok('wrong size is explained',any('크기가 아닙니다' in x for x in foot()),foot()); settext(ed,'content:xxxx ext:txt'); time.sleep(2.2); ok('content search',not foot()[0].startswith('0'),foot()); settext(ed,'zzzz'); time.sleep(.5); pic(h,'none'); settext(ed,'')
# filter chips
c=[x for x in kids(h) if rect(x)[3]<45 and rect(x)[2]>900 and 90<rect(x)[1]-rect(h)[1]<120][0]; click(c,240,18); time.sleep(.6); f=foot(); ok('pictures only',f[0]!=n0[0],f); pic(h,'pics'); 
r=[x for x in kids(h) if rect(x)[2]<320 and rect(x)[3]<70 and rect(x)[0]>rect(h)[0]+900 and rect(x)[1]<rect(h)[1]+60 and rect(x)[1]>rect(h)[1]+30]; click(r[0],98,28); time.sleep(1.5); pic(h,'thumbs'); click(r[0],98,28); click(r[0],166,28); time.sleep(.6); m=[x for x in a.tops() if x!=h]; pic(m[0],'big'); key(m[0],0x1B); ok('ends',close(a)==0)
s=open(os.path.join(RUN,'data','log.txt'),encoding='utf-8-sig').read() if os.path.exists(os.path.join(RUN,'data','log.txt')) else ''; ok('log is clean','오류' not in s and 'Exception' not in s,s[-400:]); ok('no made-up name in the log either','영수증' not in s)
print('ok %d fail %d'%tuple(N))
