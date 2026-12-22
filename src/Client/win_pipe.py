"""Bounded Windows-only named pipe server. Two independent endpoints are required.
OS token identity, protected DACL, first-instance and remote-client rejection.
No network or unauthenticated fallback.

Name: win_pipe.py
Component: AWAC Desktop
Summary: Exchange framed JSON with local AWAC endpoints.
Description: Check the server owner on client connections and use the caller's Windows identity when dispatching requests. Limit each frame to 4096 bytes.
Parameters: client(name, request, timeout=10) uses seconds. Pipe(name, sids, dispatch, api=None) uses the Windows API by default.
Example: client('AWAC-Production', {'action': 'status'})
Maintainer: HomeLab
Execution: Imported Windows IPC module
Trigger: A client call or an explicit server start
Dependencies: Python ctypes, Windows named pipes and token APIs
Permissions: Local identities accepted by the endpoint security descriptor
Inputs: Pipe name, framed JSON requests, timeout and authorized identities
Outputs: Decoded replies or errors
Logging: The caller handles failures.
ExitCodes: No standalone exit code. Errors propagate to the caller.
SideEffects: Opens local pipe handles and starts a thread when serving requests.
Recovery: Close the affected endpoint and verify its owner before reconnecting.
"""
import ctypes as C
from ctypes import wintypes as W
import json, os, re, threading, time

MAX=4096

def envelope(dispatch,identity,raw):
    try:
        if len(raw)>MAX or not raw.endswith(b'\n'): raise ValueError('Invalid frame')
        obj=json.loads(raw.decode('utf-8'))
        if not isinstance(obj,dict): raise ValueError('Invalid request')
        result={'ok':True,'result':dispatch(identity,obj)}
    except Exception:
        result={'ok':False,'error':'Command rejected'}
    data=(json.dumps(result,separators=(',',':'))+'\n').encode()
    if len(data)>MAX: raise RuntimeError('Response too large')
    return data

class SECURITY_ATTRIBUTES(C.Structure):
    _fields_=[('nLength',W.DWORD),('lpSecurityDescriptor',C.c_void_p),('bInheritHandle',W.BOOL)]
class SID_AND_ATTRIBUTES(C.Structure):
    _fields_=[('Sid',C.c_void_p),('Attributes',W.DWORD)]
class API:
    def __init__(self):
        if os.name!='nt': raise OSError('Windows required')
        self.k=C.WinDLL('kernel32',use_last_error=True); self.a=C.WinDLL('advapi32',use_last_error=True)
        def bind(lib,name,ret,args):
            f=getattr(lib,name); f.restype=ret; f.argtypes=args; setattr(self,name,f)
        P=C.c_void_p; H=W.HANDLE; D=W.DWORD; B=W.BOOL; PD=C.POINTER(D); PH=C.POINTER(H)
        for lib,name,ret,args in [
            (self.a,'ConvertStringSecurityDescriptorToSecurityDescriptorW',B,[W.LPCWSTR,D,C.POINTER(P),PD]),
            (self.k,'CreateNamedPipeW',H,[W.LPCWSTR,D,D,D,D,D,D,C.POINTER(SECURITY_ATTRIBUTES)]),
            (self.k,'ConnectNamedPipe',B,[H,P]),(self.k,'DisconnectNamedPipe',B,[H]),
            (self.k,'ReadFile',B,[H,P,D,PD,P]),(self.k,'WriteFile',B,[H,P,D,PD,P]),
            (self.k,'CloseHandle',B,[H]),(self.k,'LocalFree',P,[P]),
            (self.a,'ImpersonateNamedPipeClient',B,[H]),(self.a,'RevertToSelf',B,[]),
            (self.k,'GetCurrentThread',H,[]),(self.k,'GetCurrentProcess',H,[]),
            (self.a,'OpenThreadToken',B,[H,D,B,PH]),(self.a,'OpenProcessToken',B,[H,D,PH]),
            (self.a,'GetTokenInformation',B,[H,D,P,D,PD]),
            (self.a,'ConvertSidToStringSidW',B,[P,C.POINTER(P)]),
            (self.k,'CreateFileW',H,[W.LPCWSTR,D,D,P,D,D,H]),
            (self.k,'SetNamedPipeHandleState',B,[H,PD,PD,PD]),
            (self.a,'GetSecurityInfo',D,[H,D,D,C.POINTER(P),P,P,P,C.POINTER(P)])]:
            bind(lib,name,ret,args)
    @staticmethod
    def check(ok):
        if not ok: raise C.WinError(C.get_last_error())
    def sid_string(self,p):
        out=C.c_void_p(); self.check(self.ConvertSidToStringSidW(p,C.byref(out)))
        try: return C.wstring_at(out.value)
        finally: self.LocalFree(out)
    def token_sid(self,token):
        size=W.DWORD(); self.GetTokenInformation(token,1,None,0,C.byref(size))
        if not 0<size.value<65536: raise RuntimeError('Invalid token size')
        buf=C.create_string_buffer(size.value); self.check(self.GetTokenInformation(token,1,buf,size,C.byref(size)))
        return self.sid_string(C.cast(buf,C.POINTER(SID_AND_ATTRIBUTES)).contents.Sid)
    def process_sid(self):
        token=W.HANDLE(); self.check(self.OpenProcessToken(self.GetCurrentProcess(),8,C.byref(token)))
        try: return self.token_sid(token)
        finally: self.CloseHandle(token)
    def caller(self,h):
        self.check(self.ImpersonateNamedPipeClient(h))
        try:
            token=W.HANDLE(); self.check(self.OpenThreadToken(self.GetCurrentThread(),8,True,C.byref(token)))
            try: return self.token_sid(token)
            finally: self.CloseHandle(token)
        finally:
            if not self.RevertToSelf(): os._exit(5)
    def owner(self,h):
        owner=C.c_void_p(); sd=C.c_void_p()
        result=self.GetSecurityInfo(h,6,1,C.byref(owner),None,None,None,C.byref(sd)) # SE_KERNEL_OBJECT, OWNER_SECURITY_INFORMATION
        if result: raise OSError(result,'Pipe owner unavailable')
        try: return self.sid_string(owner)
        finally: self.LocalFree(sd)
    def make(self,name,sids):
        if not re.fullmatch(r'AWAC-[A-Za-z0-9-]{1,80}',name): raise ValueError('Invalid pipe name')
        if any(not re.fullmatch(r'S-1-5-(?:21-(?:\d+-){3}\d+|18)',s) for s in sids): raise ValueError('Invalid SID')
        sd=C.c_void_p(); sddl='O:SYG:SYD:P(A;;GA;;;SY)'+''.join('(A;;0x12019b;;;'+s+')' for s in sorted(set(sids)-{'S-1-5-18'}))
        self.check(self.ConvertStringSecurityDescriptorToSecurityDescriptorW(sddl,1,C.byref(sd),None))
        try:
            sa=SECURITY_ATTRIBUTES(C.sizeof(SECURITY_ATTRIBUTES),sd,False)
            # FILE_FLAG_FIRST_PIPE_INSTANCE | PIPE_ACCESS_DUPLEX; PIPE_NOWAIT | PIPE_REJECT_REMOTE_CLIENTS.
            h=self.CreateNamedPipeW('\\\\.\\pipe\\'+name,0x80003,9,1,8192,8192,0,C.byref(sa))
            if h==C.c_void_p(-1).value: raise C.WinError(C.get_last_error())
            return h
        finally: self.LocalFree(sd)
    def read_frame(self,h,deadline,stop):
        buf=C.create_string_buffer(1024); n=W.DWORD(); raw=b''
        while not stop.is_set() and time.monotonic()<deadline:
            ok=self.ReadFile(h,buf,len(buf),C.byref(n),None)
            if ok and n.value:
                raw+=buf.raw[:n.value]
                if len(raw)>MAX: raise ValueError('Frame too large')
                if b'\n' in raw:
                    if raw.count(b'\n')!=1 or not raw.endswith(b'\n'): raise ValueError('Multiple frames')
                    return raw
            elif not ok and C.get_last_error() not in (232,233): raise C.WinError(C.get_last_error())
            time.sleep(.02)
        raise TimeoutError('Pipe read timeout')
    def write_frame(self,h,data,deadline,stop):
        while data and not stop.is_set() and time.monotonic()<deadline:
            n=W.DWORD(); buf=C.create_string_buffer(data)
            ok=self.WriteFile(h,buf,len(data),C.byref(n),None)
            if not ok: raise C.WinError(C.get_last_error())
            data=data[n.value:]
            if data: time.sleep(.02)
        if data: raise TimeoutError('Pipe write timeout')

class Pipe:
    def __init__(self,name,sids,dispatch,api=None):
        self.api=api or API(); self.dispatch=dispatch; self.sids=frozenset(sids); self.stop=threading.Event(); self.failure=None
        if self.api.process_sid()!='S-1-5-18': raise PermissionError('SYSTEM required')
        self.h=self.api.make(name,self.sids); self.thread=threading.Thread(target=self.run,daemon=True)
    def start(self): self.thread.start()
    def run(self):
        try:
            while not self.stop.is_set():
                ok=self.api.ConnectNamedPipe(self.h,None)
                err=0 if ok else C.get_last_error()
                if not ok and err not in (535,536,232): raise C.WinError(err)
                if err in (536,232):
                    if err==232: self.api.DisconnectNamedPipe(self.h)
                    self.stop.wait(.05); continue
                try:
                    raw=self.api.read_frame(self.h,time.monotonic()+5,self.stop)
                    identity=self.api.caller(self.h)
                    if identity not in self.sids: raise PermissionError('Caller denied')
                    data=envelope(self.dispatch,identity,raw)
                    self.api.write_frame(self.h,data,time.monotonic()+5,self.stop)
                    # Wait for client disconnect; DisconnectNamedPipe discards unread data.
                    deadline=time.monotonic()+5; buf=C.create_string_buffer(1); n=W.DWORD()
                    while not self.stop.is_set() and time.monotonic()<deadline:
                        if not self.api.ReadFile(self.h,buf,1,C.byref(n),None) and C.get_last_error() in (109,233): break
                        self.stop.wait(.02)
                except (OSError,ValueError,PermissionError,TimeoutError): pass
                finally: self.api.DisconnectNamedPipe(self.h)
        except BaseException as e: self.failure=e
        finally: self.api.CloseHandle(self.h)
    def close(self):
        self.stop.set()
        if self.thread.ident is None: self.api.CloseHandle(self.h)
        else: self.thread.join(10)
        if self.thread.is_alive(): raise TimeoutError('Pipe operation still active')

def client(name,request,timeout=10):
    a=API(); stop=threading.Event(); deadline=time.monotonic()+timeout
    while True:
        # Explicit access excludes FILE_CREATE_PIPE_INSTANCE. Request impersonation, not delegation.
        h=a.CreateFileW('\\\\.\\pipe\\'+name,0x12019b,0,None,3,0x120000,None)
        if h!=C.c_void_p(-1).value: break
        if C.get_last_error() not in (2,231) or time.monotonic()>=deadline: raise C.WinError(C.get_last_error())
        time.sleep(.05)
    try:
        if a.owner(h)!='S-1-5-18': raise PermissionError('Untrusted pipe owner')
        mode=W.DWORD(1); a.check(a.SetNamedPipeHandleState(h,C.byref(mode),None,None))
        raw=(json.dumps(request,separators=(',',':'))+'\n').encode()
        if len(raw)>MAX: raise ValueError('Request too large')
        a.write_frame(h,raw,deadline,stop)
        return json.loads(a.read_frame(h,deadline,stop))
    finally: a.CloseHandle(h)
