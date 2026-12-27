"""Integration checks against a REAL local RabbitMQ. No mock broker.
Run from Bai6 after docker compose up -d --wait and building both solutions.
Only uses stdlib; does not purge queues: requires them empty before starting.
"""
from pathlib import Path
import base64, json, os, re, subprocess, time, urllib.request, urllib.error

ROOT=Path(__file__).resolve().parent
E=ROOT/'evidence'; E.mkdir(exist_ok=True)
CHECK_FILE=E/'checks.json'
processes=[]; checks=[]
def http(path, data=None, method=None, management=False, raw=False):
 url=('http://127.0.0.1:15672' if management else 'http://127.0.0.1:5000')+path
 headers={}
 if management: headers['Authorization']='Basic '+base64.b64encode(b'guest:guest').decode()
 if data is not None:
  headers['Content-Type']='application/json'
  body=data.encode() if raw else json.dumps(data).encode()
 else: body=None
 req=urllib.request.Request(url,body,headers,method=method)
 start=time.perf_counter()
 try:
  with urllib.request.urlopen(req,timeout=12) as r: status=r.status; content=r.read().decode(); location=r.headers.get('Location')
 except urllib.error.HTTPError as r: status=r.code; content=r.read().decode(); location=r.headers.get('Location')
 try: content=json.loads(content)
 except ValueError: pass
 return {'request': {'method': method or ('POST' if data is not None else 'GET'), 'url': url, 'data': data}, 'status':status,'body':content,'location':location,'elapsedMs':round((time.perf_counter()-start)*1000,2)}
def check(name,condition,details=None):
 checks.append({'name':name,'passed':bool(condition),'details':details})
 CHECK_FILE.write_text(json.dumps(checks,ensure_ascii=False,indent=2),encoding='utf-8')
 print(('PASS ' if condition else 'FAIL ')+name,flush=True)
 assert condition,name
def wait(fn,timeout=60):
 end=time.monotonic()+timeout
 while time.monotonic()<end:
  try:
   result=fn()
   if result: return result
  except (OSError,urllib.error.URLError): pass
  time.sleep(.2)
 raise TimeoutError('Condition not reached')
def start(sol,project,label,env=None,args=()):
 log=E/(label+'.log'); stream=log.open('w',encoding='utf-8')
 stream.write('cwd: '+str(ROOT/sol/'src'/project)+'\ncommand: dotnet '+project+'.dll '+' '.join(args)+'\nenvironment: '+json.dumps(env or {})+'\n')
 stream.flush()
 proc=subprocess.Popen(['dotnet',str(ROOT/sol/'src'/project/'bin/Debug/net10.0'/(project+'.dll')),*args],cwd=ROOT/sol/'src'/project,env={**os.environ,**(env or {})},stdout=stream,stderr=subprocess.STDOUT)
 processes.append((proc,stream)); return proc,log
def stop(proc):
 if proc.poll() is None: proc.kill(); proc.wait(timeout=10)
def read(log): return log.read_text(encoding='utf-8',errors='replace')
def sender(*args):
 r=subprocess.run(['dotnet',str(ROOT/'TaskQueueDemo/src/MessageSender/bin/Debug/net10.0/MessageSender.dll'),*args],capture_output=True,text=True,encoding='utf-8',timeout=60)
 with (E/'sender.log').open('a',encoding='utf-8') as f:f.write('dotnet MessageSender.dll '+' '.join(args)+'\n'+r.stdout+r.stderr)
 assert r.returncode==0,r.stderr
def queue(name):
 r=http('/api/queues/%2F/'+name,management=True)
 if r['status']==404:return {'messages_ready':0,'messages_unacknowledged':0,'consumers':0,'messages':0}
 assert r['status']==200,r
 return r['body']
def snapshot(label,name):
 q=queue(name); (E/(label+'.json')).write_text(json.dumps(q,indent=2),encoding='utf-8'); return q
def empty(name):
 q=queue(name); return q.get('messages',-1)==0 and q.get('messages_unacknowledged',-1)==0
def posted(priority=1):
 r=http('/api/submissions',{'assignmentId':1,'studentId':'dtc245200682','answerText':'Hang doi giup tach roi producer va consumer ve thoi gian.','priority':priority})
 assert r['status']==202,r
 return r
def screenshot(label):
 # Optional real browser capture, never generate synthetic screenshots.
 try:
  from playwright.sync_api import sync_playwright
 except ImportError:return
 with sync_playwright() as p:
  browser=p.chromium.launch(executable_path=r'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe',headless=True)
  page=browser.new_page(viewport={'width':1440,'height':1000})
  page.goto('http://localhost:15672/#/')
  page.locator('input[name="username"]').fill('guest')
  page.locator('input[name="password"]').fill('guest')
  page.locator('input[type="submit"]').click()
  page.wait_for_url('**/#/')
  page.goto('http://localhost:15672/#/queues')
  page.get_by_role('link',name='demo.task.queue' if label=='task-ready5' else 'edusubmit.grading.jobs',exact=True).wait_for()
  page.wait_for_timeout(1500)
  page.screenshot(path=str(E/(label+'.png')),full_page=True)
  browser.close()

DEMO='demo.task.queue'; JOBS='edusubmit.grading.jobs'
try:
 check('broker management ready',http('/api/overview',management=True)['status']==200)
 for name in [DEMO,JOBS]:
  q=queue(name); check('initial queue empty '+name,q.get('messages',0)==0 and q.get('consumers',0)==0,q)
 sender('5')
 wait(lambda:queue(DEMO).get('messages_ready')==5)
 check('sender stores five tasks with no consumer',True,snapshot('task-ready5',DEMO))
 screenshot('task-ready5')
 p1,l1=start('TaskQueueDemo','TaskProcessor','task-W1',args=('--Worker:Name=W1',))
 p2,l2=start('TaskQueueDemo','TaskProcessor','task-W2',args=('--Worker:Name=W2',))
 wait(lambda:read(l1).count('-> ack.')+read(l2).count('-> ack.')==5)
 check('two TaskProcessor workers share five',all('-> ack.' in read(l) for l in [l1,l2]),{'W1':read(l1),'W2':read(l2)})
 sender('1','tam-thoi'); sender('hong'); sender('3','gap','3')
 wait(lambda:'requeue=true' in read(l1)+read(l2) and 'requeue=false' in read(l1)+read(l2) and read(l1).count('-> ack.')+read(l2).count('-> ack.')==9)
 wait(lambda:empty(DEMO))
 check('temporary NACK redelivered; malformed rejected; priority 3 processed','GIAO LAI' in read(l1)+read(l2) and 'uu tien 3' in read(l1)+read(l2))
 stop(p1);stop(p2)
 api,apilog=start('AsyncQueueSubmissionSystem','Submission.Api','api',args=('--urls','http://localhost:5000',))
 wait(lambda:http('/')['status']==200)
 responses={'root':http('/'),'unknown':http('/api/submissions/999999999')}
 cases=[('missing answer',{'assignmentId':1,'studentId':'SV001'}),('priority 9',{'assignmentId':1,'studentId':'SV001','answerText':'Valid answer','priority':9}),('blank student',{'assignmentId':1,'studentId':' ','answerText':'Valid answer'}),('assignment zero',{'assignmentId':0,'studentId':'SV001','answerText':'Valid answer'})]
 for label,body in cases:
  r=http('/api/submissions',body);responses[label]=r;check(label+' -> 400',r['status']==400,r)
 r=http('/api/submissions','{ abc',raw=True);responses['bad json']=r;check('malformed JSON -> 400',r['status']==400,r)
 check('GET missing -> 404',responses['unknown']['status']==404)
 check('invalid input never queued',empty(JOBS))
 first=[posted(3),posted(),posted()];responses['accepted']=first
 wait(lambda:queue(JOBS).get('messages_ready')==3)
 check('worker offline three POST -> 202 Ready=3',True,snapshot('edusubmit-ready3',JOBS))
 screenshot('edusubmit-ready3')
 r=http(first[0]['body']['statusUrl']);responses['poll']=r;check('poll Processing',r['status']==200 and r['body']['status']=='Processing',r)
 w,l=start('AsyncQueueSubmissionSystem','Grading.Worker','grading-backlog',{'WORKER_NAME':'Backlog'})
 wait(lambda:read(l).count('Da cham submission')==3)
 wait(lambda:empty(JOBS));stop(w)
 check('backlog three graded with priority','priority=3' in read(l),read(l))
 workers=[start('AsyncQueueSubmissionSystem','Grading.Worker','grading-W'+str(i),{'WORKER_NAME':'W'+str(i)}) for i in range(1,4)]
 wait(lambda:queue(JOBS).get('consumers')==3)
 batch=[posted() for _ in range(10)]; ids=[r['body']['submissionId'] for r in batch]
 wait(lambda:sum(read(l).count('Da cham submission') for _,l in workers)==10)
 distribution={f'W{i+1}':[int(x) for x in re.findall(r'Da cham submission (\d+)',read(l))] for i,(_,l) in enumerate(workers)}
 flattened=sum(distribution.values(),[])
 check('BT2 three workers ten unique submissions',sorted(flattened)==sorted(ids) and all(distribution.values()),distribution)
 (E/'bt2.json').write_text(json.dumps(distribution,indent=2),encoding='utf-8')
 wait(lambda:empty(JOBS))
 for p,_ in workers:stop(p)
 wait(lambda:queue(JOBS).get('consumers')==0)
 doomed,dl=start('AsyncQueueSubmissionSystem','Grading.Worker','grading-before-kill',{'WORKER_NAME':'Victim','GRADING_DELAY_SECONDS':'300'})
 wait(lambda:'Listening' in read(dl))
 victim=posted()['body']['submissionId']
 wait(lambda:queue(JOBS).get('messages_unacknowledged')==1)
 snapshot('bt3-before-kill',JOBS);screenshot('bt3-before-kill')
 stop(doomed)
 wait(lambda:queue(JOBS).get('messages_ready')==1 and queue(JOBS).get('messages_unacknowledged')==0)
 snapshot('bt3-after-kill',JOBS);screenshot('bt3-after-kill')
 replacement,rl=start('AsyncQueueSubmissionSystem','Grading.Worker','grading-redelivery',{'WORKER_NAME':'Replacement'})
 wait(lambda:f'Da cham submission {victim}:' in read(rl))
 check('BT3 killed before ACK -> redelivered', 'GIAO LAI' in read(rl),read(rl))
 wait(lambda:empty(JOBS));stop(replacement)
 wait(lambda:queue(JOBS).get('consumers')==0)
 gr,gl=start('AsyncQueueSubmissionSystem','Grading.Worker','bt4-grading',{'WORKER_NAME':'Grading'})
 nt,nl=start('AsyncQueueSubmissionSystem','Notification.Worker','bt4-notification',{'WORKER_NAME':'Notification'})
 wait(lambda:queue(JOBS).get('consumers')==2)
 bt4=[posted()['body']['submissionId'] for _ in range(4)]
 wait(lambda:read(gl).count('Da cham submission')+read(nl).count('Ghi nhat ky submission')==4)
 graded=[int(x) for x in re.findall(r'Da cham submission (\d+)',read(gl))]
 notified=[int(x) for x in re.findall(r'Ghi nhat ky submission (\d+)',read(nl))]
 check('BT4 one queue splits work, does not broadcast',bool(graded) and bool(notified) and not set(graded)&set(notified) and sorted(graded+notified)==sorted(bt4),{'graded':graded,'notified':notified})
 wait(lambda:empty(JOBS));stop(gr);stop(nt)
 (E/'http-results.json').write_text(json.dumps(responses,ensure_ascii=False,indent=2),encoding='utf-8')
 print('ALL INTEGRATION CHECKS PASSED',flush=True)
finally:
 for proc,stream in reversed(processes):stop(proc);stream.close()
