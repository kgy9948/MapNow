# 세 모드의 아이콘 (SwiftHaul 아이콘과 같은 판 · 색에 모드마다 다른 그림).  python branding/modes.py
from PIL import Image, ImageDraw
import os
S=8; HERE=os.path.dirname(os.path.abspath(__file__)); CREAM=(255,249,236,255); GOLD=(255,203,61,255)
def bez(p0,p1,p2,p3,n=24): return [tuple(sum(c*k for c,k in zip(q,((1-t)**3,3*t*(1-t)**2,3*t*t*(1-t),t**3))) for q in zip(p0,p1,p2,p3)) for t in (i/n for i in range(n+1))]
def tile():
    p=[(45,18),(81,18)]+bez((81,18),(85.97,18),(90,22.03),(90,27))+[(90,63)]+bez((90,63),(90,77.91),(77.91,90),(63,90))+[(27,90)]+bez((27,90),(22.03,90),(18,85.97),(18,81))+[(18,45)]+bez((18,45),(18,30.09),(30.09,18),(45,18)); return p
def base():
    n=72*S; im=Image.new('RGBA',(n,n)); m=Image.new('L',(n,n)); ImageDraw.Draw(m).polygon([((x-18)*S,(y-18)*S) for x,y in tile()],fill=255); g=Image.new('RGBA',(n,n)); d=ImageDraw.Draw(g); d.rectangle((0,0,n,n),fill=(10,111,184,255))
    for r,c in ((55,(32,124,190,255)),(32,(57,138,197,255))): d.ellipse((-r*S,-r*S,r*S,r*S),fill=c)
    im.paste(g,(0,0),m); return im
def P(*a): return [((x-18)*S,(y-18)*S) for x,y in a]
def line(d,pts,w,c=CREAM):
    q=P(*pts); d.line(q,fill=c,width=int(w*S),joint='curve'); r=w*S/2
    for x,y in q: d.ellipse((x-r,y-r,x+r,y+r),fill=c)
def rr(d,x,y,w,h,r,c): a,b=P((x,y),(x+w,y+h)); d.rounded_rectangle((*a,*b),r*S,fill=c)
def search(d):
    a,b=P((31,31),(63,63)); d.ellipse((*a,*b),outline=CREAM,width=int(7*S)); line(d,((61,61),(75,75)),8.5); rr(d,41,44,12,6,3,GOLD)
def mv(d):
    line(d,((32,43),(69,43)),7.5); line(d,((58,31.5),(70,43),(58,54.5)),7.5); line(d,((50,68),(76,68)),7.5,GOLD); line(d,((38,68),(38.1,68)),7.5,GOLD)
def command(d):
    rr(d,30,31,21,46,5,CREAM); rr(d,57,31,21,46,5,CREAM); rr(d,34.5,37,12,5.5,2.7,(10,111,184,255)); rr(d,34.5,47,12,5.5,2.7,GOLD); rr(d,61.5,37,12,5.5,2.7,(10,111,184,255)); rr(d,61.5,47,12,5.5,2.7,(57,138,197,255)); rr(d,34.5,57,8,5.5,2.7,(57,138,197,255)); rr(d,61.5,57,9,5.5,2.7,(57,138,197,255))
sheet=Image.new('RGBA',(3*140,300),(243,243,243,255)); ImageDraw.Draw(sheet).rectangle((0,150,420,300),fill=(24,24,27,255))
for k,f in enumerate((search,mv,command)):
    im=base(); f(ImageDraw.Draw(im)); sz=[256,64,48,40,32,24,20,16]; ims=[im.resize((s,s),Image.LANCZOS) for s in sz]; ims[0].save(os.path.join(HERE,f.__name__+'.ico'),sizes=[(s,s) for s in sz],append_images=ims[1:])
    for y in (10,160): sheet.alpha_composite(ims[0].resize((96,96),Image.LANCZOS),(k*140+6,y)); sheet.alpha_composite(ims[4],(k*140+104,y)); sheet.alpha_composite(ims[7],(k*140+108,y+50))
sheet.save(os.path.join(HERE,'..','bin','modes.png'))
