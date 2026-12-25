# 보이지 않는 데스크톱에서 프로그램 실행 + 창 찍기
import ctypes as C,time,sys,os
from ctypes import wintypes as W
from PIL import Image
u=C.windll.user32; g=C.windll.gdi32; k=C.windll.kernel32; u.SetProcessDpiAwarenessContext(C.c_void_p(-4))
u.CreateDesktopW.restype=C.c_void_p; u.SetThreadDesktop.argtypes=[C.c_void_p]; u.CreateDesktopW.argtypes=[W.LPCWSTR,C.c_void_p,C.c_void_p,W.DWORD,W.DWORD,C.c_void_p]
NAME='swifttest%d'%os.getpid()
D=u.CreateDesktopW(NAME,None,None,0,0x10000000,None); assert D and u.SetThreadDesktop(D)
class SI(C.Structure): _fields_=[('cb',W.DWORD),('a',W.LPWSTR),('desk',W.LPWSTR),('t',W.LPWSTR),('n',W.DWORD*7),('fl',W.DWORD),('sw',W.WORD),('c2',W.WORD),('r2',C.c_void_p),('hi',W.HANDLE),('ho',W.HANDLE),('he',W.HANDLE)]
class PI(C.Structure): _fields_=[('hp',W.HANDLE),('ht',W.HANDLE),('pid',W.DWORD),('tid',W.DWORD)]
class SA(C.Structure): _fields_=[('n',W.DWORD),('d',C.c_void_p),('i',W.BOOL)]
k.CreateFileW.restype=W.HANDLE; k.CreateFileW.argtypes=[W.LPCWSTR,W.DWORD,W.DWORD,C.c_void_p,W.DWORD,W.DWORD,W.HANDLE]
class Proc:
    def __init__(s,cmd,cwd=None,out=None,env=None):
        si=SI(); si.cb=C.sizeof(SI); si.desk=NAME; pi=PI(); inh=False
        if out:
            sa=SA(C.sizeof(SA),None,True); h=k.CreateFileW(out,0x40000000,3,C.byref(sa),2,0x80,None); si.fl=0x100; si.ho=h; si.he=h; inh=True
        old={}
        for a,b in (env or {}).items(): old[a]=os.environ.get(a); os.environ[a]=b
        assert k.CreateProcessW(None,C.create_unicode_buffer(cmd),None,None,inh,0,None,cwd,C.byref(si),C.byref(pi)),k.GetLastError()
        s.h=pi.hp; s.pid=pi.pid
    def code(s): c=W.DWORD(); k.GetExitCodeProcess(W.HANDLE(s.h),C.byref(c)); return None if c.value==259 else c.value
    def kill(s): k.TerminateProcess(W.HANDLE(s.h),1)
    def tops(s,minw=150):
        r=[]
        def f(h,_):
            d=W.DWORD(); u.GetWindowThreadProcessId(h,C.byref(d))
            if d.value==s.pid and u.IsWindowVisible(h) and rect(h)[2]>minw: r.append(h)
            return True
        u.EnumWindows(P(f),0); return r
P=C.WINFUNCTYPE(W.BOOL,W.HWND,W.LPARAM)
def rect(h): r=W.RECT(); u.GetWindowRect(h,C.byref(r)); return r.left,r.top,r.right-r.left,r.bottom-r.top
def title(h): b=C.create_unicode_buffer(300); u.SendMessageW(h,13,300,C.cast(b,C.c_void_p)); return b.value
def shot(h,path):
    _,_,w,hh=rect(h); dc=u.GetDC(0); m=g.CreateCompatibleDC(dc); b=g.CreateCompatibleBitmap(dc,w,hh); g.SelectObject(m,b); u.PrintWindow(h,m,2)
    class BI(C.Structure): _fields_=[('s',W.DWORD),('w',W.LONG),('h',W.LONG),('p',W.WORD),('b',W.WORD),('c',W.DWORD),('z',W.DWORD*5)]
    bi=BI(40,w,-hh,1,32); buf=C.create_string_buffer(w*hh*4); g.GetDIBits(m,b,0,hh,buf,C.byref(bi),0)
    Image.frombuffer('RGB',(w,hh),buf,'raw','BGRX',0,1).save(path); g.DeleteObject(b); g.DeleteDC(m); u.ReleaseDC(0,dc)
