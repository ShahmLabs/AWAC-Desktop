"""Local native UI bridge. Uses the unchanged SYSTEM-owner-verified production client.

Name: bridge.py
Component: AWAC Desktop
Summary: Serve AWAC dashboard status and control requests.
Description: Combine controller and telemetry replies with the local lease state. Check action preconditions before dispatch and report unconfirmed requests without retrying.
Parameters: Required mode observe, stream or command. Only command takes a second argument, the action validated by command(). No default.
Example: python -I -B bridge.py observe
Maintainer: HomeLab
Execution: Desktop child process
Trigger: AWAC dashboard request or status stream
Dependencies: Python, win_pipe, Windows APIs and the local AWAC controller
Permissions: Authorized Windows desktop user
Inputs: Command arguments, dashboard requests and controller state
Outputs: JSON responses and status events on standard output
Logging: Standard error and the calling dashboard
ExitCodes: 0 on success, 1 for an unconfirmed request, 2 for an invalid command
SideEffects: Approved commands can change controller state and local lease data.
Recovery: Check live controller state before retrying an unconfirmed command.
"""
import json, os, sys, pathlib, ctypes, re
from concurrent.futures import ThreadPoolExecutor
from contextlib import closing
from http.client import HTTPConnection, HTTPException
FIELDS=('Ollama','WhisperSubs','HEVC encoding','PhotoPrism','Nextcloud','Training lease','Transition','Ollama update','Monitoring','Last event','Controller health','Backend version','Staged backend','AI availability')
MODES=('normal','maintenance','training')
RESIDENCY_STATES=('unloaded','loading','loaded','unloading','recovering','failed')
CONTEXT_CHANGES=('residency-context-64k','residency-context-128k')
GAME_ACTIONS=('residency-game-allow','residency-game-protect')
RP_LOADS=('residency-load-rp',) + tuple(f'residency-load-rp-mtp{i}' for i in range(1,5))
PROFILE_FIELDS=('profile','target','pocketrisu','draft')

def model_status(raw, result):
    """The controller's verified placement and its requested target may differ."""
    if not any(key in raw for key in PROFILE_FIELDS):
        return  # Unmodified R11 still supports the existing coding controls.
    if (raw.get('profile') not in ('normal','intel','compact','large','rp','rp-intel')
            or raw.get('target') not in ('normal','large','rp')
            or type(raw.get('pocketrisu')) is not bool
            or type(raw.get('draft')) is not int or raw['draft'] not in range(5)):
        result.update(can_change=False, action=None, blocker='Incomplete model status')
        return
    result.update({key:raw[key] for key in PROFILE_FIELDS})
    result['rp_selection']=True
    if raw.get('compact_4b') is True:result['compact_4b']=True
    profile=raw['profile']
    if raw['state']=='failed':
        # A failed load may leave a model resident. Never admit another
        # load until the controller has authoritatively restored normal.
        result['action']='unload'
    if result['action']=='load' and (profile!='normal' or raw['target']!='normal'
                                     or raw['desired'] or raw['pocketrisu']):
        result.update(action=None, can_change=False, blocker='Waiting for normal placement')
    # ALWAYSON1 publishes a separate read-only service observation. It must
    # never become a model admission predicate or influence failed-load routing.
    if raw.get('rp_frontend_policy') == 'ALWAYSON1':
        result['pocketrisu_always_on'] = True
        online = raw.get('pocketrisu_online')
        result['pocketrisu_online'] = online if type(online) is bool else None
        if raw['state'] in ('loaded','unloaded'):
            result['pocketrisu'] = online is True


def unwrap(x):
    if not isinstance(x,dict) or x.get('ok') is not True or not isinstance(x.get('result'),dict): raise RuntimeError('Controller rejected or invalid response')
    return x['result']
def present(status,telemetry):
    t={k:telemetry[k] if isinstance(telemetry,dict) and isinstance(telemetry.get(k),str) and len(telemetry[k])<=512 and telemetry[k].isprintable() else 'Unavailable' for k in FIELDS}
    s=status if isinstance(status,dict) and set(status)=={'mode','target','ready','fault'} and status['mode'] in MODES and status['target'] in (None,*MODES) and type(status['ready']) is bool and type(status['fault']) is bool else None
    if s and t['Controller health']=='Recovering topology': state='Recovering'
    elif s and (s['fault'] or t['Controller health'].startswith('Fault')): state='Fault'
    elif t['Controller health'].startswith('Fault'): state='Fault'
    elif s and s['target']=='maintenance': state='Draining'
    elif s and s['target']=='normal': state='Restoring'
    elif s and s['target']=='training': state='Preparing training'
    elif 'release intent' in t['Training lease']: state='Releasing training'
    elif 'acquire intent' in t['Training lease']: state='Preparing training'
    elif t['Transition'].endswith(' -> maintenance'): state='Draining'
    elif t['Transition'].endswith(' -> normal'): state='Restoring'
    elif not s: state='Reconnecting' if t['Controller health']!='Unavailable' else 'Disconnected'
    elif t['Ollama update'] in ('Pending recovery','Docker outcome ambiguous'): state='Recovering'
    elif not s['ready']: state='Not ready'
    else: state=s['mode'].capitalize()
    complete=all(t[k]!='Unavailable' for k in ('Controller health','Transition','Training lease','Ollama update','Ollama','Monitoring'))
    ready=bool(s and s['ready'] and not s['fault'] and s['target'] is None and state==s['mode'].capitalize() and complete and t['Controller health']=='Ready flag set' and t['Transition']=='Committed '+s['mode'])
    # Do not present a stable mode from a partial or contradictory snapshot.
    if not ready and state in ('Normal','Maintenance','Training'):
        state='Reconnecting' if not complete else 'Not ready'
    result={'state':state,'ready':ready,'mode':s['mode'] if s else None,'details':t}
    residency=telemetry.get('Native residency') if isinstance(telemetry,dict) else None
    if isinstance(residency,dict) and residency.get('state') in RESIDENCY_STATES and all(
            type(residency.get(key)) is bool for key in ('desired','can_change')):
        result['residency']={key:residency[key] for key in ('state','desired','can_change')}
        result['residency']['action']={'unloaded':'load','loaded':'unload'}.get(residency['state'])
        if residency.get('context_selection') is True:result['residency']['context_selection']=True
        if type(residency.get('context')) is int and residency['context'] in (65536,131072,262144):
            result['residency']['context']=residency['context']
        for key in ('stage','blocker'):
            text=residency.get(key)
            if isinstance(text,str) and text.isprintable() and len(text)<=256:result['residency'][key]=text
        for key,maximum in (('progress',100),('elapsed_seconds',86400)):
            number=residency.get(key)
            if type(number) in (int,float) and 0<=number<=maximum:result['residency'][key]=number
        if residency.get('qwen4_available') is True:
            result['residency'].update(qwen4_available=True, qwen4=residency.get('qwen4') is True)
        model_status(residency,result['residency'])
        game=residency.get('game_name')
        if isinstance(game,str) and game.isprintable() and 0<len(game)<=160:
            result['residency'].update(game_name=game,game_override=residency.get('game_override') is True,
                                       game_can_override=residency.get('game_can_override') is True)
        cancel_id=residency.get('cancel_id')
        if (residency['state']=='loading' and isinstance(cancel_id,str)
                and re.fullmatch('[0-9a-f]{32}',cancel_id)):
            result['residency']['cancel_id']=cancel_id
        if (residency.get('quick_context') is True and residency['state']=='loaded'
                and residency.get('profile')==residency.get('target')=='large'
                and result['residency'].get('context') in (65536,131072)):
            result['residency']['quick_context']=True
    return result

def running_27b():
    small='qwen3.5:4b-q4_K_M'
    large=('huihui_ai/Qwen3.8-abliterated:latest','DavidAU/Qwen3.8-27B-Turbo-Fable-Cold-Fusion:iq4_xs','OS-Software/Qwen4-35B-A3B-Heretic-v3:ud-iq4_xs')
    try:
        with closing(HTTPConnection('127.0.0.1',11434,timeout=2)) as connection:
            connection.request('GET','/api/ps')
            with connection.getresponse() as response:
                if response.status != 200: return None
                data=response.read(65537)
        if len(data)>65536: return None
        rows=json.loads(data)['models']
        if not isinstance(rows,list) or not rows: return None
        names=set()
        for row in rows:
            name=row['name']
            if name not in (small,*large) or name in names or type(row.get('residency_epoch')) is not int:
                return None
            names.add(name)
        return bool(names.intersection(large)) if small in names and len(names)<=2 else None
    except (OSError, HTTPException, ValueError, TypeError, KeyError, AttributeError):
        return None

def observe(client):
    def read(pipe,action):
        try:return unwrap(client(pipe,{'action':action},timeout=2.0))
        except Exception:return None
    with ThreadPoolExecutor(max_workers=2) as ex:
        a=ex.submit(read,'AWAC-Production','status');b=ex.submit(read,'AWAC-Telemetry','telemetry')
        observation=present(a.result(),b.result())
    residency=observation.get('residency')
    if (observation['ready'] and residency and residency['state']=='failed'
            and residency['can_change'] and not residency.get('rp_selection')):
        resident=running_27b()
        residency['action']=None if resident is None else 'unload' if resident else 'load'
    return observation

def dpapi(data, decrypt=False):
    from ctypes import wintypes as W
    class Blob(ctypes.Structure): _fields_=[('cbData',W.DWORD),('pbData',ctypes.c_void_p)]
    buf=ctypes.create_string_buffer(data); src=Blob(len(data),ctypes.cast(buf,ctypes.c_void_p)); dst=Blob()
    dll=ctypes.WinDLL('crypt32',use_last_error=True); k=ctypes.WinDLL('kernel32',use_last_error=True)
    fn=dll.CryptUnprotectData if decrypt else dll.CryptProtectData
    fn.argtypes=[ctypes.POINTER(Blob),ctypes.c_void_p,ctypes.c_void_p,ctypes.c_void_p,ctypes.c_void_p,W.DWORD,ctypes.POINTER(Blob)];fn.restype=W.BOOL
    k.LocalFree.argtypes=[ctypes.c_void_p];k.LocalFree.restype=ctypes.c_void_p
    if not fn(ctypes.byref(src),None,None,None,None,1,ctypes.byref(dst)):raise OSError('DPAPI failed')
    try:return ctypes.string_at(dst.pbData,dst.cbData)
    finally:k.LocalFree(dst.pbData)

class LeaseStore:
    def __init__(self,root,protect=dpapi):self.root=pathlib.Path(root);self.protect=protect
    @property
    def token(self):return self.root/'training.dpapi'
    @property
    def intent(self):return self.root/'training.pending'
    def status(self):return 'Unresolved' if self.intent.exists() else 'Local token' if self.token.exists() else 'None'
    def begin(self):
        self.root.mkdir(parents=True,exist_ok=True)
        with self.intent.open('x',encoding='utf8') as f:f.write('Training request outcome may be unknown. Do not replay.');f.flush();os.fsync(f.fileno())
    def save(self,token):
        if not isinstance(token,str) or not re.fullmatch(r'[A-Za-z0-9_-]{20,256}',token):raise RuntimeError('Invalid lease token')
        with self.token.open('xb') as f:f.write(self.protect(token.encode()));f.flush();os.fsync(f.fileno())
        self.intent.unlink()
    def load(self):return self.protect(self.token.read_bytes(),True).decode()
    def released(self):self.token.unlink();self.intent.unlink()

def submit_coding_load(client, action):
    # A live session event cannot strand a reservation when the bridge exits.
    import subprocess, time
    kernel = ctypes.WinDLL('kernel32', use_last_error=True)
    kernel.CreateEventW.restype = ctypes.c_void_p
    started = time.time()
    event = kernel.CreateEventW(None, True, True, r'Local\HomeLab.AWAC.ReserveCodingGpu')
    if not event:
        raise ctypes.WinError(ctypes.get_last_error())
    duplicate = ctypes.get_last_error() == 183
    try:
        if duplicate:
            return {'ok':False,'message':'Another coding model is already reserving GPU memory.'}
        sample = pathlib.Path(r'C:\ProgramData\HomeLab\AWAC\gaming-pressure.json')
        deadline = time.monotonic() + 78
        next_run = 0
        reason = 'HLV could not confirm the GPU reservation. Check ReleaseGamingMemory.'
        while time.monotonic() < deadline:
            if time.monotonic() >= next_run:
                result = subprocess.run([r'C:\Windows\System32\schtasks.exe','/Run','/TN',
                    r'\HomeLab\Applications\AWAC\ReleaseGamingMemory'],capture_output=True,
                    creationflags=subprocess.CREATE_NO_WINDOW,timeout=5)
                if result.returncode:
                    return {'ok':False,'message':'HLV GPU reservation task could not start.'}
                next_run = time.monotonic() + 10
            time.sleep(0.4)
            try:
                state = json.loads(sample.read_bytes())
            except (OSError, ValueError):
                continue
            if state.get('preload', 0) < started:
                continue
            if state.get('stage') == 'Draining whisper':
                reason = 'WhisperSubs is finishing an active transcription. Try again when it finishes.'
            if state.get('stage') in ('Whisper paused', 'Whisper already stopped'):
                if unwrap(client('AWAC-Production',{'action':action},timeout=10)) != {'accepted':True}:
                    raise RuntimeError('Unexpected residency receipt')
                return {'ok':True,'message':'GPU reserved. Residency request accepted.'}
        return {'ok':False,'message':reason}
    finally:
        kernel.CloseHandle(ctypes.c_void_p(event))


def command(client,store,action):
    if re.fullmatch('residency-cancel-[0-9a-f]{32}',action):
        result=unwrap(client('AWAC-Production',{'action':'residency-cancel','id':action[-32:]},timeout=5))
        return {'ok':result=={'accepted':True},'message':'Cancellation requested.'}
    residency_actions=('residency-load','residency-load-64k','residency-load-128k','residency-load-qwen4','residency-load-qwen4-64k','residency-unload',*GAME_ACTIONS,*RP_LOADS,*CONTEXT_CHANGES)
    if action not in ('normal','maintenance','acquire','release','ai-disable','ai-enable',*residency_actions):raise ValueError('Unsupported action')
    s=observe(client)
    if action in residency_actions:
        residency=s.get('residency')
        if (residency and residency.get('game_name') and not residency.get('game_override')
                and action not in GAME_ACTIONS and action!='residency-unload'):
            return {'ok':False,'message':'Game Mode is protecting GPU memory. Check the game controls above.'}
        if (not s['ready'] or s['mode']!='normal' or s['details']['AI availability']!='Enabled'
                or s['details']['Training lease']!='None recorded' or store.status()!='None'
                or s['details']['Ollama update'] not in ('No transaction database','No pending intent')
                or not residency or residency['can_change'] is not True
                or (action in CONTEXT_CHANGES and not residency.get('quick_context'))
                or (action not in GAME_ACTIONS and action not in CONTEXT_CHANGES and residency['action'] != ('unload' if action=='residency-unload' else 'load'))
                or (action in ('residency-load-qwen4','residency-load-qwen4-64k') and not residency.get('qwen4_available'))
                or (action in RP_LOADS and residency.get('rp_selection') is not True)
                or (action in ('residency-load-64k','residency-load-128k')
                    and residency.get('context_selection') is not True)):
            raise RuntimeError('Residency request not applicable')
        if action.startswith('residency-load') and action not in RP_LOADS:
            return submit_coding_load(client, action)
        result=unwrap(client('AWAC-Production',{'action':action},timeout=10))
        if result!={'accepted':True}:raise RuntimeError('Unexpected residency receipt')
        return {'ok':True,'message':'Residency request accepted. See live progress.'}
    if action in ('ai-disable','ai-enable'):
        d=s['details']; phase=d['AI availability']
        eligible=('Enabled','Disabling') if action=='ai-disable' else ('Disabled','Enabling')
        if d['Backend version']!='R11' or s['mode']!='normal' or d['Transition']!='Committed normal' or d['Training lease']!='None recorded' or store.status()!='None' or d['Ollama update'] not in ('No transaction database','No pending intent') or phase not in eligible or (not s['ready'] and not (phase in ('Disabling','Enabling') and s['state']=='Not ready')):raise RuntimeError('AI request not applicable')
        result=unwrap(client('AWAC-Production',{'action':action},timeout=600))
        if result!={'state':'Disabled' if action=='ai-disable' else 'Enabled'}:raise RuntimeError('Unexpected AI receipt')
        return {'ok':True,'message':'AI availability request acknowledged. Verify live state.'}
    if s['details']['Backend version']=='R11' and s['details']['AI availability']!='Enabled':raise RuntimeError('Enable AI before changing operating mode')
    if not s['ready'] or s['details']['Ollama update'] not in ('No transaction database','No pending intent') or store.status()=='Unresolved':raise RuntimeError('Not safe to request transition')
    mode=s['mode']; lease=s['details']['Training lease']
    if action=='normal' and (mode!='maintenance' or lease!='None recorded' or store.status()!='None'):raise RuntimeError('Normal request not applicable')
    if action=='maintenance' and (mode!='normal' or lease!='None recorded' or store.status()!='None'):raise RuntimeError('Maintenance request not applicable')
    if action=='acquire' and (mode!='maintenance' or lease!='None recorded' or store.status()!='None'):raise RuntimeError('Acquire request not applicable')
    if action=='release' and (mode!='training' or lease!='Held' or store.status()!='Local token'):raise RuntimeError('No locally owned training token')
    req={'action':action}
    if action=='release':req['token']=store.load();store.begin()
    if action=='acquire':store.begin()
    result=unwrap(client('AWAC-Production',req,timeout=360))
    if action=='acquire':store.save(result.get('token'))
    elif result!={'ok':True}:raise RuntimeError('Unexpected command receipt')
    if action=='release':store.released()
    return {'ok':True,'message':'Controller acknowledged request. Verify resulting state.'}

def pocketrisu_status():
    """Independent local HTTP readiness. Do not infer service state from model placement."""
    try:
        with closing(HTTPConnection('127.0.0.1', 6001, timeout=1.5)) as connection:
            connection.request('GET', '/', headers={'Connection':'close'})
            with connection.getresponse() as response:
                status=response.status
        return f'Online · HTTP {status}' if 200 <= status < 300 else f'HTTP {status} · Not ready'
    except (OSError, HTTPException, ValueError):
        return 'Unreachable · Local HTTP probe'

def observe_ui(client):
    with ThreadPoolExecutor(max_workers=2) as ex:
        service=ex.submit(pocketrisu_status)
        result=observe(client)
        result['details']['PocketRisu']=service.result()
    return result

def stream(client,store):
    """Publish read-only snapshots over the desktop's private process pipe."""
    import threading, time
    from queue import Queue, Empty

    events=Queue()
    def sample(label,read,interval):
        while True:
            started=time.monotonic()
            try: value=read()
            except Exception: value=None
            events.put((label,started,value))
            time.sleep(interval)

    def requests():
        for line in sys.stdin:
            events.put(('refresh',time.monotonic(),int(line)))
        events.put(('exit',0,None))

    boundary=time.monotonic()
    threading.Thread(target=requests,daemon=True).start()
    for label,pipe,action in [('status','AWAC-Production','status'),('telemetry','AWAC-Telemetry','telemetry'),
                              ('progress','AWAC-Telemetry','residency-progress')]:
        def read(pipe=pipe,action=action):
            data=unwrap(client(pipe,{'action':action},timeout=4.0))
            if action=='telemetry' and isinstance(data,dict):
                model=data.get('Native residency')
                if isinstance(model,dict) and model.get('state')=='failed' and model.get('can_change') and not model.get('rp_selection'):
                    data['_large_loaded']=running_27b()
            return data
        threading.Thread(target=sample,args=(label,read,1.0),daemon=True).start()
    threading.Thread(target=sample,args=('service',pocketrisu_status,5.0),daemon=True).start()

    latest={}
    generation=0
    while True:
        try:
            label,started,value=events.get(timeout=1)
            if label=='exit': return
            if label=='refresh':
                generation=value
                boundary=started
                latest.pop("status",None)
                latest.pop("telemetry",None)
                continue
            if started<boundary: continue
            latest[label]=(started,value)
        except Empty: pass
        now=time.monotonic()
        def recent(key,ttl=3.5):
            stamp,value=latest.get(key,(0,None))
            return value if now-stamp<ttl else None
        if len(latest.keys() & {'status','telemetry'})<2 and now-boundary<2: continue
        status=recent('status')
        telemetry=recent('telemetry')
        progress=recent('progress')
        if (isinstance(progress,dict) and progress.get('state') in RESIDENCY_STATES
                and (not telemetry or latest['progress'][0]>=latest['telemetry'][0])):
            telemetry={**(telemetry or {}),'Native residency':progress}
        result=present(status,telemetry)
        residency=result.get('residency')
        if residency and residency['state']=='failed' and residency['can_change'] and not residency.get('rp_selection'):
            resident=telemetry.get('_large_loaded')
            residency['action']=None if resident is None else 'unload' if resident else 'load'
        result['localLease']=store.status()
        result['details']['PocketRisu']=recent('service',10) or 'Checking…'
        result['generation']=generation
        result['verified']=status is not None and telemetry is not None and result['state'] not in ('Disconnected','Reconnecting')
        print(json.dumps(result),flush=True)

def main():
    sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent))
    from win_pipe import client
    store=LeaseStore(pathlib.Path(os.environ['LOCALAPPDATA'])/'AWAC'/'NativeControl')
    if sys.argv[1:]==['stream']:
        stream(client,store);return
    if sys.argv[1:]==['observe']:
        result=observe_ui(client);result['localLease']=store.status();print(json.dumps(result));return
    if len(sys.argv)==3 and sys.argv[1]=='command':
        try: print(json.dumps(command(client,store,sys.argv[2])))
        except Exception:print(json.dumps({'ok':False,'message':'Request not confirmed. Inspect live state; do not automatically retry.'}));sys.exit(1)
    else:sys.exit(2)
if __name__=='__main__':main()
