"""Explicit broker interruption experiment. Only stops bai6-rabbitmq created by compose.yaml."""
from pathlib import Path
import json, subprocess, time

root=Path(__file__).resolve().parent
# Load shared helper definitions without executing the main integration suite.
exec((root/'verify.py').read_text(encoding='utf-8').split("DEMO='demo.task.queue'")[0])
checks=[]
CHECK_FILE=E/'broker-checks.json'
try:
 check('precondition queue empty',empty('edusubmit.grading.jobs'))
 api,log=start('AsyncQueueSubmissionSystem','Submission.Api','api-broker',args=('--urls','http://localhost:5000',))
 wait(lambda:http('/')['status']==200)
 accepted=posted()
 wait(lambda:queue('edusubmit.grading.jobs').get('messages_ready')==1)
 snapshot('broker-before-stop','edusubmit.grading.jobs')
 subprocess.run(['docker','stop','bai6-rabbitmq'],check=True,timeout=60,capture_output=True)
 r=http('/api/submissions',{'assignmentId':1,'studentId':'SV001','answerText':'Broker offline test.'})
 check('broker offline returns 503 within 8s',r['status']==503 and r['elapsedMs']<8000,r)
 subprocess.run(['docker','start','bai6-rabbitmq'],check=True,timeout=60,capture_output=True)
 wait(lambda:http('/api/overview',management=True)['status']==200,timeout=60)
 wait(lambda:queue('edusubmit.grading.jobs').get('messages_ready')==1)
 check('durable persistent job survives broker restart',True,snapshot('broker-after-start','edusubmit.grading.jobs'))
 w,l=start('AsyncQueueSubmissionSystem','Grading.Worker','grading-persistence',{'WORKER_NAME':'Persistence'})
 jobid=accepted['body']['submissionId']
 wait(lambda:f'Da cham submission {jobid}:' in read(l))
 wait(lambda:empty('edusubmit.grading.jobs'))
 check('persisted job graded after restart',True,read(l))
 (E/'broker-checks.json').write_text(json.dumps(checks,ensure_ascii=False,indent=2),encoding='utf-8')
 print('BROKER CHECKS PASSED')
finally:
 subprocess.run(['docker','start','bai6-rabbitmq'],timeout=60,capture_output=True)
 for proc,stream in reversed(processes):stop(proc);stream.close()
