import os, subprocess, time, json, urllib.request, base64
from pathlib import Path
root=Path(__file__).resolve().parents[1]; src=root/"AsyncQueueSubmissionSystem/src"; out=root/"evidence"
env=dict(os.environ,RabbitMq__QueueName="edusubmit.bai6.evidence")
procs=[]
def launch(project,name,delay=2):
 f=open(out/(name+".log"),"w",encoding="utf-8")
 p=subprocess.Popen(["dotnet",str(src/project/"bin/Practice/Debug/net10.0"/(project+".dll"))]+(["--urls","http://localhost:5016"] if project=="Submission.Api" else []),env=dict(env,WORKER_NAME=name,GRADING_DELAY_SECONDS=str(delay)),stdout=f,stderr=subprocess.STDOUT)
 procs.append((p,f));time.sleep(2);return p
def req(path,body=None):
 data=None if body is None else json.dumps(body).encode()
 return json.load(urllib.request.urlopen(urllib.request.Request("http://localhost:5016"+path,data=data,headers={"Content-Type":"application/json"})))
def send(n):
 return [req("/api/submissions",dict(assignmentId=1,studentId="BT"+str(i),answerText="Bai thuc hanh RabbitMQ voi nhieu worker va ACK.",priority=1))["submissionId"] for i in range(n)]
def snapshot(name):
 url="http://localhost:15672/api/queues/%2F/edusubmit.bai6.evidence"
 r=urllib.request.Request(url,headers={"Authorization":"Basic "+base64.b64encode(b"guest:guest").decode()})
 d=json.load(urllib.request.urlopen(r))
 (out/(name+".json")).write_text(json.dumps({k:d.get(k) for k in ["name","messages_ready","messages_unacknowledged","consumers"]},indent=2),encoding="utf-8")
def stop(p):
 p.terminate();p.wait(timeout=10)
try:
 launch("Submission.Api","api")
 ws=[launch("Grading.Worker","BT2-W"+str(i)) for i in range(1,4)]
 ids=send(10);time.sleep(12);snapshot("BT2-finished")
 for p in ws:stop(p)
 w=launch("Grading.Worker","BT3-W1",20)
 send(1);time.sleep(5);snapshot("BT3-before")
 stop(w);time.sleep(15);snapshot("BT3-after")
 w=launch("Grading.Worker","BT3-W2");time.sleep(5);stop(w)
 w=launch("Grading.Worker","BT4-Grading")
 n=launch("Notification.Worker","BT4-Notification")
 send(8);time.sleep(12);snapshot("BT4-finished");stop(w);stop(n)
 (out/"BT2-submissions.json").write_text(json.dumps(ids),encoding="utf-8")
finally:
 for p,f in procs:
  if p.poll() is None:stop(p)
  f.close()
