from pathlib import Path
import subprocess,time,socket,json,urllib.request,urllib.error
r=Path(__file__).parent;e=r/'evidence';e.mkdir(exist_ok=True)
pred=[['GET /',200],['answer 40',200],['short answer',200],['missing answerText',400],['malformed JSON',400],['missing Content-Type',415],['GET submissions',405],['grading stopped',503]]
(e/'predictions.json').write_text(json.dumps(pred,indent=2))
processes=[];logs=[];results=[]
def start(folder,name,port):
 with socket.socket() as s:assert s.connect_ex(('127.0.0.1',port))!=0,f'Port {port} in use'
 log=open(e/(name+'.txt'),'w');logs.append(log)
 p=subprocess.Popen(['dotnet',str(r/folder/'src'/name/'bin/Debug/net10.0'/f'{name}.dll'),'--urls',f'http://localhost:{port}'],cwd=r/folder/'src'/name,stdout=log,stderr=log);processes.append(p)
 for _ in range(100):
  with socket.socket() as s:
   if s.connect_ex(('127.0.0.1',port))==0:return p
  time.sleep(.1)
 raise RuntimeError('Server startup failed')
def http(label,method,path,body=None,ctype='application/json',expected=200):
 import http.client
 c=http.client.HTTPConnection('localhost',5000,timeout=8);headers={} if ctype is None else {'Content-Type':ctype}
 c.request(method,path,body=body,headers=headers);v=c.getresponse();raw=v.read().decode();status=v.status;c.close()
 results.append({'case':label,'status':status,'body':raw});assert status==expected,(label,status,raw)
 return json.loads(raw) if raw else None
try:
 start(Path('CalcGrpc'),'CalcGrpcService',5200)
 grading=start(Path('EduSubmit/GrpcSubmissionSystem'),'Grading.GrpcService',5101)
 start(Path('EduSubmit/GrpcSubmissionSystem'),'Submission.GrpcApi',5000)
 for folder,name,port in [('CalcGrpc','CalcGrpcClient',5200),('EduSubmit/GrpcSubmissionSystem','Submission.GrpcClient',5101)]:
  v=subprocess.run(['dotnet',str(r/folder/'src'/name/'bin/Debug/net10.0'/f'{name}.dll'),f'http://localhost:{port}'],capture_output=True,text=True,timeout=35)
  (e/(name+'.txt')).write_text(v.stdout+v.stderr,encoding='utf-8');assert v.returncode==0,(name,v.stdout,v.stderr)
 http('GET /','GET','/')
 for label,answer,score in [('answer 40','a'*40,8),('short answer','ok',3)]:
  result=http(label,'POST','/api/submissions',json.dumps({'assignmentId':1,'studentId':'REST001','answerText':answer}));assert result['score']==score and result['grader']=='Grading.GrpcService'
 http('missing answerText','POST','/api/submissions','{"assignmentId":1,"studentId":"REST001"}',expected=400)
 http('malformed JSON','POST','/api/submissions','{broken',expected=400)
 http('missing Content-Type','POST','/api/submissions','{}',None,415)
 http('GET submissions','GET','/api/submissions',expected=405)
 grading.terminate();grading.wait(timeout=10)
 http('grading stopped','POST','/api/submissions','{"assignmentId":1,"studentId":"REST001","answerText":"ok"}',expected=503)
 print('PASS: both gRPC clients, history, streaming, errors, 8 REST cases')
finally:
 for p in processes:
  if p.poll() is None:p.terminate();p.wait(timeout=10)
 for f in logs:f.close()
 (e/'rest-results.json').write_text(json.dumps(results,ensure_ascii=False,indent=2),encoding='utf-8')
