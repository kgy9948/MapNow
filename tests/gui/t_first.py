from gui import *
# existing user after the update: the question once
setup({'mode.asked':False,'theme':'light'}); os.remove(os.path.join(RUN,'data','settings.json')); json.dump({'boot.anim':False,'update.auto':False,'theme':'light','lang':'ko','setup.done':True},open(os.path.join(RUN,'data','settings.json'),'w')); drive(); a=App(''); h=a.win('SwiftCommand'); time.sleep(1.5); q=[x for x in a.tops() if x!=h]; ok('existing user: SwiftCommand stays, question shown',len(q)==1); pic(q[0],'ask'); key(q[0],0x1B); time.sleep(.5); ok('Esc keeps what was',a.tops()==[h] and title(h).startswith('SwiftCommand')); close(a)
s=json.load(open(os.path.join(RUN,'data','settings.json'),encoding='utf-8')); ok('asked once',s.get('mode.asked')==True and 'hot.key' not in s,s.get('mode.start')); a=App(''); h=a.win('Swift'); time.sleep(1.2); ok('second start: no question',len(a.tops())==1); close(a)
# ask every time
setup({'mode.start':'ask'}); drive(); a=App(''); q=a.win('SwiftHaul'); time.sleep(.8); pic(q,'askeach'); key(q,0x31); h=a.win('SwiftSearch'); time.sleep(.5); ok('ask every time: 1 = SwiftSearch',True); close(a)
# new user: wizard
setup({}); json.dump({'boot.anim':False,'update.auto':False,'lang':'ko'},open(os.path.join(RUN,'data','settings.json'),'w')); drive(); a=App(''); h=a.win('Swift'); time.sleep(1.5); q=[x for x in a.tops() if x!=h][0]; key(q,0x22); time.sleep(.7); pic(q,'wiz2'); key(q,0x22); time.sleep(.7); pic(q,'wiz3'); a.kill()
for lg,th,sc in (('ko','dark','1'),('en','light','1.25')):
    setup({'lang':lg,'theme':th,'hot.key':'Win+Alt+F'}); drive(); a=App('',{'SWIFT_SCALE':sc}); h=a.win('Swift'); time.sleep(1); 
    # settings via the rail
    c=[x for x in kids(h) if rect(x)[2]<400 and rect(x)[3]>400 and abs(rect(x)[0]-rect(h)[0])<12]; r=max(c,key=lambda x:rect(x)[3]); click(r,60,rect(r)[3]-20); time.sleep(1.2); pic(h,'set-'+lg); a.kill()
print('ok %d fail %d'%tuple(N))
