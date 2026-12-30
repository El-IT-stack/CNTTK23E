from pathlib import Path
import subprocess,time,json,threading,urllib.request,urllib.error,base64,os,sys

ROOT=Path(__file__).resolve().parents[1]
ART=ROOT/'kiem-thu';ART.mkdir(exist_ok=True)
LOG=ART/'logs';LOG.mkdir(exist_ok=True)
AUTH=base64.b64encode(b'guest:guest').decode()
active=[];results=[]
def wait(f,timeout=25):
 end=time.time()+timeout
 while time.time()<end:
  try:
   v=f()
   if v:return v
  except (OSError,ValueError,urllib.error.URLError):pass
  time.sleep(.2)
 raise AssertionError('Timeout: '+str(f))
def request(path,data=None,method=None,port=15674):
 headers={'Authorization':'Basic '+AUTH} if port==15674 else {}
 if data is not None:headers['Content-Type']='application/json'
 raw=data if isinstance(data,bytes) else json.dumps(data).encode() if data is not None else None
 req=urllib.request.Request(f'http://localhost:{port}{path}',raw,headers,method=method)
 try:
  with urllib.request.urlopen(req,timeout=15) as response:return response.status,response.read().decode('utf-8-sig')
 except urllib.error.HTTPError as ex:return ex.code,ex.read().decode('utf-8-sig')
def mg(path,data=None,method=None):
 status,text=request('/api/'+path,data,method)
 assert status<300,(status,text)
 return json.loads(text) if text else None
def queue(name):return mg('queues/%2F/'+name)
def record(name,detail):
 results.append({'case':name,'result':'PASS','observed':detail});print('PASS',name,detail,flush=True)
class App:
 def __init__(self,name,project,args=(),env=None):
  self.name=name;self.lines=[];self.file=LOG/(name+'.txt')
  sol='PubSubDemo' if project.startswith('Event') else 'EventDrivenNotificationSystem'
  dll=ROOT/sol/'src'/project/'bin/Debug/net10.0'/(project+'.dll')
  cmd=['dotnet',str(dll),*args]
  self.file.write_text(f'PS {ROOT}> git rev-parse --short HEAD\n'+subprocess.check_output(['git','rev-parse','--short','HEAD'],cwd=ROOT,text=True)+
      f'PS {ROOT}> '+subprocess.list2cmdline(cmd)+'\n',encoding='utf-8')
  self.p=subprocess.Popen(cmd,cwd=dll.parent,env={**os.environ,**(env or {})},stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True,encoding='utf-8',errors='replace')
  active.append(self)
  def reader():
   with self.file.open('a',encoding='utf-8') as f:
    for line in self.p.stdout:
     self.lines.append(line.rstrip());f.write(line);f.flush()
  self.thread=threading.Thread(target=reader,daemon=True);self.thread.start()
 def seen(self,text):return any(text in line for line in self.lines)
 def ready(self,text):wait(lambda:self.seen(text));return self
 def stop(self):
  if self.p.poll() is None:subprocess.run(['taskkill','/PID',str(self.p.pid),'/T','/F'],capture_output=True)
  self.thread.join(timeout=3)
 def finish(self):
  self.p.wait(timeout=30);self.thread.join(3);return self.p.returncode
def submit(text='Su kien la mot su that da xay ra, publisher khong biet ai nhan.'):
 status,body=request('/api/submissions',{'assignmentId':1,'studentId':'dtc245200851','answerText':text},port=5200)
 assert status==202,(status,body)
 return json.loads(body)['submissionId']
def start_edu():
 api=App('E-api','Submission.Api',['--urls','http://localhost:5200']).ready('Now listening')
 noti=App('E-notification','Notification.Api',['--urls','http://localhost:5300']).ready('Now listening')
 noti.ready('SAN SANG')
 worker=App('E-worker','Grading.Worker').ready('SAN SANG')
 return api,noti,worker
if __name__=='__main__':
 if '--reset-test-broker' not in sys.argv:
  raise SystemExit('Dung --reset-test-broker de cho phep reset hang doi tren broker BAI7 rieng. Dung cac tien trinh truoc.')
 try:
  wait(lambda:mg('overview'))
  assert mg('overview')['node']=='rabbit@rmq-dtc245200851'
  record('P0','RabbitMQ hostname rabbit@rmq-dtc245200851, ports 5674/15674')
  # Only this dedicated broker is used. Start with no queues/bindings to observe lost events.
  for q in mg('queues/%2F'):
   assert q['consumers']==0,'Do not run verification while user processes are connected'
   mg('queues/%2F/'+urllib.parse.quote(q['name'],safe=''),method='DELETE')
  pub=App('P4-no-bindings','EventPublisher');assert pub.finish()==0
  assert not mg('queues/%2F');record('P4','5 events published before subscribers; no queues, no replay')
  subs=[App('P6-'+label,'EventSubscriber',[pattern]).ready('DANG NGHE') for label,pattern in [('order','order.*'),('user','user.*'),('all','#')]]
  pub=App('P6-publisher','EventPublisher');assert pub.finish()==0
  wait(lambda:sum('Nhan:' in l for l in subs[2].lines)==5)
  counts=[sum('Nhan:' in l for l in s.lines) for s in subs];assert counts==[3,2,5],counts
  record('P6',f'order.*, user.*, # receive {counts}')
  pub=App('P7-dup','EventPublisher',['dup']);pub.finish();wait(lambda:subs[0].seen('Bo qua trung lap'))
  record('P7-dup','same EventId: one effect, one duplicate ACKed')
  pub=App('P7-v2','EventPublisher',['v2']);pub.finish();wait(lambda:subs[0].seen('v2.0'))
  record('P7-v2','old DemoEvent reads v2.0 with extra Priority')
  lock=App('P7-exclusive','EventSubscriber',['order.*']);assert lock.finish()!=0
  assert lock.seen('RESOURCE_LOCKED');record('P7-exclusive','second same-pattern exclusive subscriber rejected')
  more=App('PT1-orderhash','EventSubscriber',['order.#']).ready('DANG NGHE')
  before=sum('Nhan:' in l for l in subs[0].lines)
  pub=App('PT1-publisher','EventPublisher',['order.created.v2']);pub.finish();wait(lambda:more.seen('Nhan:'));time.sleep(1)
  assert sum('Nhan:' in l for l in subs[0].lines)==before
  record('PT1','order.created.v2 received by order.#, not order.*')
  for s in [*subs,more]:s.stop()
  wait(lambda:not mg('queues/%2F'))
  raw=App('PT4-no-dedup','EventSubscriber',['order.*','--no-dedup']).ready('DANG NGHE')
  pub=App('PT4-publisher','EventPublisher',['dup']);pub.finish();wait(lambda:sum('Nhan:' in l for l in raw.lines)==2)
  record('PT4','without dedup same EventId is processed twice');raw.stop()
  api,noti,worker=start_edu()
  analytics=App('BT1-analytics','Analytics.Worker').ready('DANG NGHE')
  client=App('E8-client','Submission.RealtimeClient');assert client.finish()==0,client.lines
  assert client.seen('SignalR: submission 85101'),client.lines
  wait(lambda:analytics.seen('da nhan 1 bai, da cham 1 bai'))
  record('E8 BT1','first ID 85101; score=8 via SignalR; Analytics received=1 graded=1')
  # execute every request in requests.http independently of any VS Code extension
  cases=[('1',5200,'/',None,'GET',200),('2',5300,'/',None,'GET',200)]
  httpresults=[]
  for n,port,path,data,method,expected in cases:
   status,body=request(path,data,method,port);assert status==expected
   httpresults.append({'case':n,'request':f'{method} http://localhost:{port}{path}','status':status,'body':body})
  id=submit();httpresults.append({'case':'3','request':'POST /api/submissions','status':202,'body':json.dumps({'submissionId':id,'status':'Processing'})})
  wait(lambda:request(f'/api/submissions/{id}/notifications',port=5300)[0]==200)
  for n,port,path,data,method,expected in [('4',5200,f'/api/submissions/{id}',None,'GET',200),('5',5300,f'/api/submissions/{id}/notifications',None,'GET',200),
   ('6',5300,'/api/submissions/99999/notifications',None,'GET',404),('7',5200,'/api/submissions/99999',None,'GET',404),
   ('8',5200,'/api/submissions',b'{ "assignmentId":1, "studentId":','POST',400),
   ('9',5300,'/hubs/submissions/negotiate?negotiateVersion=1',b'','POST',200),('10',5300,'/hubs/submissions',None,'GET',400),
   ('11',5200,'/api/submissions',{'assignmentId':1,'studentId':'dtc245200851'},'POST',400)]:
   status,body=request(path,data,method,port);assert status==expected,(n,status,body)
   if n=='4':assert json.loads(body)['status']=='Processing'
   if n=='5':assert json.loads(body)['status']=='Graded' and json.loads(body)['score']==8
   httpresults.append({'case':n,'request':f'{method} http://localhost:{port}{path}','status':status,'body':body})
  (ART/'http-results.json').write_text(json.dumps(httpresults,ensure_ascii=False,indent=2),encoding='utf-8')
  record('E9','11 HTTP cases correct: 200,202,200,200,404,404,400,200,400,400')
  noti.stop();wait(lambda:queue('edusubmit.notifications.submission-graded')['consumers']==0)
  ids=[submit(),submit()]
  wait(lambda:queue('edusubmit.notifications.submission-graded')['messages_ready']==2)
  record('PT2a',f'Notification stopped; events {ids} Ready=2 Consumers=0, worker continues')
  noti=App('PT2b-notification','Notification.Api',['--urls','http://localhost:5300']).ready('SAN SANG')
  wait(lambda:all(noti.seen(f'submission {i} score=') for i in ids))
  wait(lambda:queue('edusubmit.notifications.submission-graded')['messages_ready']==0)
  record('PT2b','restart consumes two buffered events; Ready=0')
  worker.stop();worker=App('PT3-worker-wrong-key','Grading.Worker',env={'GRADING_ROUTING_KEY':'submission.grade'}).ready('SAN SANG')
  client=App('PT3-client','Submission.RealtimeClient');assert client.finish()==2
  assert client.seen('15 giay') and worker.seen('Da phat event submission.grade.')
  record('PT3','worker publishes submission.grade successfully; client times out after 15 seconds')
  worker.stop();worker=App('RESTORED-worker','Grading.Worker').ready('SAN SANG')
  client=App('RESTORED-client','Submission.RealtimeClient');assert client.finish()==0
  record('RESTORED','correct submission.graded restored; SignalR receives again')
  logpath=ROOT/'EventDrivenNotificationSystem/src/Notification.Api/bin/Debug/net10.0/notifications.jsonl'
  lines=[json.loads(l) for l in logpath.read_text(encoding='utf-8-sig').splitlines() if l.strip()]
  assert any(l['SubmissionId']==85101 for l in lines)
  record('BT3 JSONL',f'{len(lines)} valid JSONL lines; first submission logged')
  noti.stop();noti=App('BT3-file-error','Notification.Api',['--urls','http://localhost:5300'],{'Notifications__LogPath':str(ROOT/'missing-directory'/'notifications.jsonl')}).ready('SAN SANG')
  badid=submit();wait(lambda:noti.seen('NACK requeue=false'))
  wait(lambda:queue('edusubmit.notifications.submission-graded')['messages']==0)
  assert request(f'/api/submissions/{badid}/notifications',port=5300)[0]==404
  record('BT3 error','missing JSONL directory -> NACK requeue=false, queue drains, no saved notification')
 finally:
  for a in reversed(active):a.stop()
  (ART/'results.json').write_text(json.dumps(results,ensure_ascii=False,indent=2),encoding='utf-8')
  print('Stopped only test processes. Results:',ART,flush=True)
