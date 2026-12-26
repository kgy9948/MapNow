# 화면을 이리저리 오가기: 왼쪽 막대 · 페이지가 언제나 하나인지, 처리기 · 핸들 · 메모리가 쌓이지 않는지, 느린 휴대폰이 창을 멈추지 않는지
#   python tests/gui/t_pages.py [걸음 수]
from gui import *
import random
STEPS=int(sys.argv[1]) if sys.argv[1:] and sys.argv[1].isdigit() else 300; PF=os.path.join(RUN,'probe.json'); k.OpenProcess.restype=W.HANDLE; u.GetGuiResources.argtypes=[W.HANDLE,W.DWORD]
def probe(a):
    if os.path.exists(PF): os.remove(PF)
    u.PostMessageW(host(a),0x8051,0,0); until(lambda:os.path.exists(PF),30,'probe'); time.sleep(.02); return json.load(open(PF,encoding='utf-8-sig'))
def res(a): return u.GetGuiResources(a.h,0),u.GetGuiResources(a.h,1)
def side(h): return [c for c in kids(h) if 100<rect(c)[2]<round(320*S) and rect(c)[3]>rect(h)[3]*.7 and rect(c)[0]-rect(h)[0]<30]   # 왼쪽 끝의 막대 (보이는 것)
def row(h,n,rail):   # 막대 맨 아래: 작업 0 · 새 작업 1 · 설정 2 / 메뉴: 위에서 n 번째
    c=side(h)[-1]; w,hh=rect(c)[2:]; click(c,w//3,hh-round(((2-n)*34+18)*S) if rail else round((28+n*40)*S))
S=float(os.environ.get('SWIFT_SCALE','1'))
if __name__=='__main__':
    # 1. 휴대폰이 4초 걸려 답해도 창은 바로 바뀜
    setup({'mode.start':'command','tray.told':True}); drive(); a=App('',{'SWIFT_TEST_PHONE':'4000|Made-up Phone','SWIFT_TEST_PROBE':PF}); h=a.win('Swift'); time.sleep(1.5)
    for n,name in ((2,'settings'),(1,'new'),(0,'jobs')):
        t=time.time(); row(h,n,True); until(lambda:probe(a)['page']==name,8,name); d=time.time()-t; p=probe(a); s=side(h); ok('%s from the side bar comes at once (%.2f s) and there is one bar'%(name,d),d<2.5 and len(s)==1 and p['n.Rail']==0 and p['pages']==1,(d,len(s),p)); pic(h,'pg-'+name)
        if name=='new': time.sleep(4.6); pic(h,'pg-new-phone')
        row(h,0,False); until(lambda:probe(a)['page']=='files',8,'files'); p=probe(a); ok('back in the files, one bar',p['v.Rail']==1 and p['v.TNav']==0 and len(side(h))==1,p)
    a.kill(); time.sleep(.5)
    # 2. 아무렇게나 오가기
    setup({'mode.start':'command','tray.told':True}); drive(); a=App('',{'SWIFT_TEST_PHONE':'30|Made-up Phone','SWIFT_TEST_PROBE':PF}); r=random.Random(7); time.sleep(2); bad=[]; mem0=None
    main=lambda:[x for x in a.tops(600) if 'SwiftHaul' in title(x)]
    keys_='mode mode mode home side side side side again again two rebuild hot theme resize'.split(); log=[]
    for i in range(STEPS):
        h=until(main,20,'main window')[0]; p=probe(a); st=r.choice(keys_); log.append((st,p['page']))
        if st=='mode': b=modebar(h); w=rect(b)[2]; click(b,round((40+r.randrange(3)*120)*S),round(18*S))
        elif st=='home' and p['page'] in('jobs','new','settings') and p['mode']=='command': row(h,0,False)
        elif st in('side','again'):
            if p['page']=='files' and p['v.Rail']==1: row(h,r.randrange(3),True)
            elif p['page'] in('jobs','new','settings'): row(h,r.randrange(3),False)
            if st=='again' and probe(a)['page']=='files' and probe(a)['v.Rail']==1: row(h,r.randrange(3),True)
        elif st=='two' and p['page']=='files':
            js=os.path.join(RUN,'data','x'); c=[x for x in kids(h) if 'EDIT' in cls(x).upper() and rect(x)[1]>rect(h)[1]+rect(h)[3]*.8]
            if c: settext(c[0],'>'+r.choice(['두 창','폴더 나무','미리보기'])); key(c[0],0x0D); time.sleep(.2); [key(x,0x1B) for x in a.tops(100) if x!=h]
        elif st in('rebuild','theme'): p1=C.c_int(0); u.PostMessageW(host(a),0x8052,r.randrange(4),0); time.sleep(.6)
        elif st=='hot': hot(a); time.sleep(.3); [key((edits(x) or [x])[0],0x1B) for x in a.tops(300) if x!=h and x not in main()[:1]]
        elif st=='resize': u.SetWindowPos(h,None,0,0,r.randrange(780,1500),r.randrange(540,950),0x16)
        time.sleep(.05); h=until(main,20,'main window')[0]; p=probe(a); pg=p['page']; want=(1 if pg=='files' else 0)
        good=p['pages']==1 and p['n.Rail']==want and p['n.Fm']==want and p['n.TNav']==1 and p['n.ModeBar']==1 and p['n.SearchView']==(1 if pg=='search' else 0) and p['n.PreviewBox']<=1 and p['v.Rail']+p['v.FolderTree']+p['v.TNav']<=1 and p['e.Ops.Touched']<=1+want+p['n.FolderTree'] and p['e.OpLog.Changed']<=want and p['e.Icons.Ready']<=2+p['forms']+p['n.FolderTree'] and p['e.UndoLog.Changed']<=want+1 and p['e.Jobs.Changed']<=1 and len(side(h))<=1
        if not good: bad.append((i,st,p)); pic(h,'pg-bad%d'%len(bad)); print('BAD',i,st,p,flush=True)
        if len(bad)>3: break
        if i==STEPS//5: mem0=(res(a),p)
    ok('%d steps: every part is there once'%STEPS,not bad); p=probe(a); print('steps',{x:sum(1 for y in log if y[0]==x) for x in set(keys_)},'pages',{x:sum(1 for y in log if y[1]==x) for x in set(y[1] for y in log)})
    g1=res(a); print('GDI/USER after a fifth',mem0[0],'at the end',g1,'heap %d -> %d KB'%(mem0[1]['heap']//1024,p['heap']//1024),{x:(mem0[1][x],p[x]) for x in p if x[:2]=='e.'})
    ok('no handles pile up',g1[0]<mem0[0][0]+350 and g1[1]<mem0[0][1]+350,(mem0[0],g1)); ok('no memory piles up',p['heap']<mem0[1]['heap']*1.6+8e6)
    pic(main()[0],'pg-end'); s=open(os.path.join(RUN,'data','log.txt'),encoding='utf-8-sig').read() if os.path.exists(os.path.join(RUN,'data','log.txt')) else ''; ok('log is clean','오류' not in s and 'Exception' not in s,s[-600:])
    a.kill(); print('ok %d fail %d'%tuple(N))
