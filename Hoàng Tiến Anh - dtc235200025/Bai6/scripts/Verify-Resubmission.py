"""Run real lab processes; capture the actual console and live RabbitMQ UI."""
import base64
import ctypes
import json
import http.client
import os
from pathlib import Path
import subprocess
import sys
import time
import urllib.request
import urllib.error

ctypes.windll.user32.SetProcessDPIAware()

from playwright.sync_api import sync_playwright
from PIL import ImageGrab

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'evidence/resubmission'
OUT.mkdir(parents=True, exist_ok=True)
IMAGES = ROOT / 'anh'
IMAGES.mkdir(exist_ok=True)
os.chdir(ROOT)
sys.stdout.reconfigure(encoding='utf-8')
Q = 'edusubmit.grading.jobs'
DOCKER = str(Path(os.environ['LOCALAPPDATA']) / 'Programs/DockerDesktop/resources/bin/docker.exe')
AUTH = 'Basic ' + base64.b64encode(b'guest:guest').decode()
processes = []
results = {'started': time.strftime('%Y-%m-%d %H:%M:%S'), 'captures': [], 'http': []}
SHA = subprocess.check_output(['git','rev-parse','--short','HEAD'], text=True).strip()
results['commit'] = SHA
CAPTURE = os.environ.get('LAB_CAPTURE', '1') == '1'

def wait(fn, timeout=80):
    end = time.monotonic() + timeout
    while time.monotonic() < end:
        try:
            if fn(): return
        except (OSError, http.client.HTTPException):
            pass
        time.sleep(.3)
    raise AssertionError('Timeout waiting for lab condition')

def call(path, data=None, management=False):
    headers={'Content-Type':'application/json'}
    if management: headers['Authorization']=AUTH
    raw=None if data is None else (data if isinstance(data,str) else json.dumps(data)).encode()
    req=urllib.request.Request(('http://localhost:15672/api' if management else 'http://localhost:5000')+path,raw,headers)
    try:
        with urllib.request.urlopen(req, timeout=25) as r:
            code=r.status; body=r.read().decode()
    except urllib.error.HTTPError as r:
        code=r.code; body=r.read().decode()
    try: body=json.loads(body)
    except ValueError: pass
    return code,body

def state(queue=Q):
    code,body=call('/queues/%2F/'+queue,management=True)
    if code==404: return {'messages_ready':0,'messages_unacknowledged':0,'consumers':0}
    assert code==200,(code,body)
    return {k:body.get(k,0) for k in ['messages_ready','messages_unacknowledged','consumers']}

def queue_is(ready,unacked,consumers,queue=Q):
    return state(queue)==dict(messages_ready=ready,messages_unacknowledged=unacked,consumers=consumers)

def command(args, check=True):
    print('PS> '+' '.join(map(str,args)),flush=True)
    p=subprocess.run(args,capture_output=True,text=True,encoding='utf-8',errors='replace')
    print('\n'.join(line for line in (p.stdout+p.stderr).splitlines() if line.strip()),flush=True)
    if check: assert p.returncode==0
    return p

def start(name, project, faults=False, delay=2):
    folder='TaskQueueDemo' if project=='TaskProcessor' else 'AsyncQueueSubmissionSystem'
    dll=ROOT/folder/'src'/project/'bin/Debug/net10.0'/(project+'.dll')
    args=['dotnet',str(dll.relative_to(ROOT))]
    if project=='Submission.Api': args+=['--urls','http://localhost:5000']
    print(f'PS> $env:Lab__SlideFaults={faults}; $env:GRADING_DELAY_SECONDS={delay}; '+ ' '.join(args),flush=True)
    env=dict(os.environ,Lab__SlideFaults=str(faults),WORKER_NAME=name,GRADING_DELAY_SECONDS=str(delay),ASPNETCORE_ENVIRONMENT='Development')
    log=OUT/(name+'.log'); stream=log.open('w',encoding='utf-8')
    proc=subprocess.Popen(args,stdout=stream,stderr=subprocess.STDOUT,env=env,creationflags=subprocess.CREATE_NO_WINDOW)
    item=(proc,stream,log); processes.append(item)
    wait(lambda: ('Now listening' if project=='Submission.Api' else 'Dang lang nghe') in log.read_text(encoding='utf-8',errors='replace'))
    return item

def stop(item):
    proc,stream,log=item
    if proc.poll() is None:
        print(f'PS> Stop-Process -Id {proc.pid} # {log.stem}',flush=True)
        proc.kill();proc.wait(timeout=15)
    stream.close()

def logs(item, needle=None):
    lines=item[2].read_text(encoding='utf-8',errors='replace').splitlines()
    if needle: lines=[line.strip() for line in lines if any(n in line for n in needle)]
    print('\n'.join(lines[-12:]),flush=True)

def post(data=None, expected=202):
    if data is None: data=dict(assignmentId=6,studentId='dtc235200025',answerText='Hoang Tien Anh - RabbitMQ va Worker Service.',priority=3)
    print('PS> POST http://localhost:5000/api/submissions',flush=True)
    print(json.dumps(data,ensure_ascii=False),flush=True)
    code,body=call('/api/submissions',data)
    results['http'].append(dict(request=data,status=code,body=body))
    print('HTTP '+str(code),flush=True)
    print((json.dumps(body,ensure_ascii=False) if not isinstance(body,str) else body)[:1100],flush=True)
    assert code==expected,(code,body)
    return body

def banner(label):
    if CAPTURE:
        kernel=ctypes.windll.kernel32
        handle=kernel.GetStdHandle(-11)
        class Rect(ctypes.Structure):
            _fields_=[('Left',ctypes.c_short),('Top',ctypes.c_short),('Right',ctypes.c_short),('Bottom',ctypes.c_short)]
        class Coord(ctypes.Structure):
            _fields_=[('X',ctypes.c_short),('Y',ctypes.c_short)]
        rect=Rect(0,0,103,45)
        kernel.SetConsoleWindowInfo(handle,True,ctypes.byref(rect))
        kernel.SetConsoleScreenBufferSize(handle,Coord(104,9000))
        arrange()
    if CAPTURE: os.system('cls')
    print('BAI 6 | HOANG TIEN ANH | dtc235200025 | '+label)
    print('PS> Get-Location\n'+str(ROOT))
    print('PS> git rev-parse --short HEAD\n'+SHA)
    print('-'*95,flush=True)

def counters(queue=Q):
    print('PS> docker exec edusubmit-rabbitmq rabbitmqctl list_queues name messages_ready messages_unacknowledged consumers',flush=True)
    p=subprocess.run([DOCKER,'exec','edusubmit-rabbitmq','rabbitmqctl','list_queues','name','messages_ready','messages_unacknowledged','consumers'],capture_output=True,text=True)
    print(p.stdout,flush=True)
    assert p.returncode==0,p.stderr
    return state(queue)

def square_window(hwnd):
    preference=ctypes.c_int(1)
    ctypes.windll.dwmapi.DwmSetWindowAttribute(ctypes.c_void_p(hwnd),33,ctypes.byref(preference),4)

def arrange():
    enum=ctypes.WINFUNCTYPE(ctypes.c_bool,ctypes.c_void_p,ctypes.c_void_p)
    def visit(hwnd,lparam):
        buf=ctypes.create_unicode_buffer(512)
        ctypes.windll.user32.GetWindowTextW(ctypes.c_void_p(hwnd),buf,512)
        if 'Bai6 dtc235200025' in buf.value or 'RabbitMQ Management' in buf.value:
            chrome='RabbitMQ Management' in buf.value
            ctypes.windll.user32.ShowWindow(ctypes.c_void_p(hwnd),9)
            ctypes.windll.user32.MoveWindow(ctypes.c_void_p(hwnd),1100 if chrome else 0,0,820 if chrome else 1100,1020,True)
            square_window(hwnd)
        return True
    ctypes.windll.user32.EnumWindows(enum(visit),0)

try:
    for queue in [Q,'demo.task.queue']:
        assert queue_is(0,0,0,queue),'Lab queues must be empty with no consumers; no automatic purge.'
    with sync_playwright() as pw:
        browser = page = None
        if CAPTURE:
            browser=pw.chromium.launch(executable_path='C:/Program Files/Google/Chrome/Application/chrome.exe',headless=False,args=['--disable-gpu','--disable-software-rasterizer','--window-position=1100,0','--window-size=820,1030','--force-device-scale-factor=1'])
            page=browser.new_page(no_viewport=True)
            page.goto('http://localhost:15672')
            page.locator('input[name=username]').fill('guest');page.locator('input[name=password]').fill('guest')
            page.locator('input[type=submit]').click();page.wait_for_selector('#logout')
            page.goto('http://localhost:15672/#/queues')
            page.wait_for_timeout(1500)
        def capture(name, queue=Q, offline=False):
            if CAPTURE and not offline:
                page.goto('http://localhost:15672/#/queues')
                expected=state(queue)
                end=time.monotonic()+30
                while True:
                    row=page.locator('tr').filter(has_text=queue).last
                    cells=row.locator('td').all_text_contents()
                    if len(cells)>6 and cells[5].strip()==str(expected['messages_ready']) and cells[6].strip()==str(expected['messages_unacknowledged']):
                        break
                    assert time.monotonic()<end, ('RabbitMQ UI has not caught up',cells,expected)
                    page.wait_for_timeout(1000)
            if CAPTURE:
                arrange();time.sleep(1)
                shot=ImageGrab.grab()
                assert any(hi-lo>10 for lo,hi in shot.getextrema()), 'Black screenshot; desktop unavailable'
                shot.save(IMAGES/(name+'.png'),optimize=True)
                assert (IMAGES/(name+'.png')).stat().st_size <= 1_000_000
            results['captures'].append(dict(name=name,commit=SHA,screenshotCaptured=CAPTURE,queue=None if offline else state(queue)))
            (OUT/'results.json').write_text(json.dumps(results,ensure_ascii=False,indent=2),encoding='utf-8')

        banner('CD1 - BUILD / MESSAGESENDER / TASKPROCESSOR')
        for solution in ['TaskQueueDemo','AsyncQueueSubmissionSystem']:
            command(['dotnet','build',solution+'/'+solution+'.slnx','--no-restore','--nologo','-v:q'])
        demo=start('Demo-W1','TaskProcessor')
        command(['dotnet','TaskQueueDemo/src/MessageSender/bin/Debug/net10.0/MessageSender.dll','2'])
        wait(lambda: demo[2].read_text(encoding='utf-8',errors='replace').count('-> ack')==2)
        logs(demo,['Nhan','Xong']);wait(lambda: queue_is(0,0,1,'demo.task.queue'))
        counters('demo.task.queue');capture('CD1','demo.task.queue');stop(demo)

        banner('CD2 - API 202 / GRADING / ACK')
        api=start('API-normal','Submission.Api')
        grader=start('CD2-W1','Grading.Worker')
        post();wait(lambda: 'Da cham' in grader[2].read_text(encoding='utf-8',errors='replace'))
        logs(api,['Now listening','Request finished']);logs(grader,['Nhan','Da cham'])
        wait(lambda: queue_is(0,0,1));counters();capture('CD2');stop(grader);stop(api)
        wait(lambda: queue_is(0,0,0))

        banner('PT1 - THIEU answerText / LAB SLIDE FAULTS')
        api=start('API-slide','Submission.Api',faults=True)
        grader=start('PT1-W1','Grading.Worker',faults=True)
        post(dict(assignmentId=6,studentId='dtc235200025'))
        wait(lambda:'PT1 Lab:' in grader[2].read_text(encoding='utf-8',errors='replace'))
        logs(grader,['PT1 Lab:','FormatException']);wait(lambda: queue_is(0,1,1))
        counters();capture('PT1');stop(grader)
        # Release/reject only the single poison delivery created by this experiment.
        wait(lambda: queue_is(1,0,0))
        cleaner=start('PT1-cleanup','Grading.Worker')
        wait(lambda:queue_is(0,0,1));stop(cleaner);wait(lambda:queue_is(0,0,0))

        banner('PT2 - STOP RABBITMQ / POST / HTTP 500')
        command([DOCKER,'compose','stop','rabbitmq'])
        try:
            post(expected=500)
            logs(api,['BrokerUnreachableException','Khong xac nhan'])
            capture('PT2',offline=True)
        finally:
            command([DOCKER,'compose','start','rabbitmq'])
            wait(lambda:call('/overview',management=True)[0]==200)
        stop(api)

        banner('PT3a - WORKER DANG CHAM / UNACKED 1')
        api=start('API-normal-2','Submission.Api')
        victim=start('PT3-W1','Grading.Worker',delay=120)
        replay=post()['submissionId']
        wait(lambda:queue_is(0,1,1));logs(victim,['Nhan']);counters();capture('PT3a')
        banner('PT3b - KILL W1 / READY 1 / W2 GIAO LAI VA ACK')
        stop(victim);wait(lambda:queue_is(1,0,0));counters()
        successor=start('PT3-W2','Grading.Worker')
        wait(lambda:'Da cham' in successor[2].read_text(encoding='utf-8',errors='replace'))
        assert 'GIAO LAI' in successor[2].read_text(encoding='utf-8',errors='replace')
        logs(successor,['Nhan','Da cham']);wait(lambda:queue_is(0,0,1));counters();capture('PT3b')
        results['redeliveredSubmissionId']=replay
        stop(successor);wait(lambda:queue_is(0,0,0))

        banner('PT4a - TAT WORKER / NOP 3 BAI / READY 3')
        backlog=[post()['submissionId'] for _ in range(3)]
        wait(lambda:queue_is(3,0,0));counters();capture('PT4a')
        banner('PT4b - BAT WORKER / CHAM DU 3 BAI / READY 0')
        worker=start('PT4-W1','Grading.Worker')
        wait(lambda:worker[2].read_text(encoding='utf-8',errors='replace').count('Da cham')==3)
        logs(worker,['Nhan','Da cham']);wait(lambda:queue_is(0,0,1));counters();capture('PT4b')
        results['backlogIds']=backlog
        stop(worker);wait(lambda:queue_is(0,0,0))
        # Also verify the protected default profile rather than silently changing it.
        banner('VERIFY DEFAULT GUARDS / REQUESTS.HTTP')
        post(dict(assignmentId=6,studentId='dtc235200025'),expected=400)
        post(dict(assignmentId=6,studentId='dtc235200025',answerText='test',priority=9),expected=400)
        post('{ abc',expected=400)
        results['passed']=True
        if browser: browser.close()
finally:
    for item in reversed(processes): stop(item)
    (OUT/'results.json').write_text(json.dumps(results,ensure_ascii=False,indent=2),encoding='utf-8')
    print('RESULTS: '+str(OUT/'results.json'),flush=True)
