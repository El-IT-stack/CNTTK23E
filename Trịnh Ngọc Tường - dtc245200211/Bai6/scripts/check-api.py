from pathlib import Path
p=Path('Bai6/scripts/run-practice.py')
exec(p.read_text(encoding='utf-8-sig').split('try:\n launch')[0])
import urllib.error
try:
 launch('Submission.Api','validation-api')
 rows=[]
 for label,path,body in [('GET root','/',None),('404','/api/submissions/999999',None),('Missing answer','/api/submissions',dict(assignmentId=1,studentId='SV')),('Priority 9','/api/submissions',dict(assignmentId=1,studentId='SV',answerText='Bai lam',priority=9))]:
  try:req(path,body);status=200
  except urllib.error.HTTPError as e:status=e.code
  rows.append(dict(test=label,status=status))
 (out/'validation.json').write_text(json.dumps(rows,indent=2),encoding='utf-8')
finally:
 for p,f in procs:
  if p.poll() is None:stop(p)
  f.close()
