"""Integration checks, Python 3 stdlib only. No email or external API calls."""
from pathlib import Path
from datetime import datetime, timezone
import json, os, socket, subprocess, time, urllib.request, urllib.error

ROOT = Path(__file__).resolve().parents[1]
BOOK = ROOT / 'BookGraphql'
EDU = ROOT / 'EduSubmit/GraphqlSubmissionSystem'
OUT = ROOT / 'evidence'
OUT.mkdir(exist_ok=True)

# Predictions are written BEFORE sending the experiments.
predictions = {
 'BookGraphql': [
  ['Sai hoa thuong', '{ books { Title } }', 400, 'So sanh truong Ordinal'],
  ['Argument chua ho tro', '{ book(id: 3) { title } }', 400, 'Regex chi hieu books khong tham so'],
  ['Query rong', '', 400, 'Kiem tra string.IsNullOrWhiteSpace'],
  ['GET graphql', None, 405, 'Chi MapPost'],
  ['Thieu Content-Type', None, 415, 'Model binding can JSON'],
 ],
 'EduSubmit': [
  ['Sai hoa thuong', '{ assignments { Title } }', 400, 'So sanh truong Ordinal'],
  ['Truy van long', '{ assignments { title submissions { status } } }', 400, 'Regex khong hieu selection long'],
  ['Argument chua ho tro', '{ assignment(id: 1) { title } }', 400, 'Khong co resolver assignment(id)'],
  ['Truong trung', '{ assignments { id id title } }', 200, 'Distinct loai trung'],
  ['Truong goc banana', 'query { banana { id } assignments { id } }', 200, 'Regex chi tim assignments va bo qua goc khac; gioi han ban hoc tap'],
  ['Thieu Content-Type', None, 415, 'Model binding can JSON'],
  ['GET graphql', None, 405, 'Chi MapPost'],
  ['Sai khoa q', None, 400, 'Query null khi khong co khoa query'],
 ]
}
(OUT/'predictions.json').write_text(json.dumps({'recordedAt':datetime.now(timezone.utc).isoformat(),'cases':predictions},ensure_ascii=False,indent=2),encoding='utf-8')

results=[]
def request(base, method='POST', path='/graphql', payload=None, content_type='application/json'):
    data=None if method=='GET' else json.dumps(payload).encode()
    headers={} if content_type is None else {'Content-Type':content_type}
    req=urllib.request.Request(base+path,data=data,headers=headers,method=method)
    # urllib supplies form Content-Type automatically; remove it explicitly at transport level.
    if content_type is None:
        import http.client
        u=urllib.parse.urlsplit(base)
        conn=http.client.HTTPConnection(u.hostname,u.port,timeout=5)
        conn.request(method,path,body=data,headers={})
        r=conn.getresponse();raw=r.read();status=r.status;conn.close()
    else:
        try:
            with urllib.request.urlopen(req,timeout=5) as r:status=r.status;raw=r.read()
        except urllib.error.HTTPError as e:status=e.code;raw=e.read()
    try:body=json.loads(raw)
    except json.JSONDecodeError:body=None
    return status,body,raw

def check(name, status, expected, body, raw):
    assert status==expected,(name,status,expected,raw.decode(errors='replace'))
    if body and isinstance(body,dict):assert 'hasErrors' not in body
    results.append({'case':name,'status':status,'body':body,'bytes':len(raw)})

def run_client(folder,name,base,filename,extra=[]):
    dll=folder/f'src/{name}/bin/Debug/net10.0/{name}.dll'
    r=subprocess.run(['dotnet',str(dll),base,*extra],capture_output=True,text=True,encoding='utf-8',timeout=30)
    (OUT/filename).write_text(r.stdout+r.stderr,encoding='utf-8')
    assert r.returncode==0,(filename,r.stdout,r.stderr)
    assert r.stdout.count('HTTP 200')==2 and 'HTTP 400' in r.stdout and 'errors:' in r.stdout
    return r.stdout

servers=[];logs=[]
try:
    for port,folder,name in [(5200,BOOK,'BookGraphql.Api'),(5000,EDU,'Submission.GraphqlApi')]:
        with socket.socket() as probe:
            assert probe.connect_ex(('127.0.0.1',port))!=0,f'Port {port} in use; stop existing server first.'
        log=open(OUT/f'{name}-server.txt','w',encoding='utf-8');logs.append(log)
        env={**os.environ,'Logging__LogLevel__Default':'Warning'}
        proc=subprocess.Popen(['dotnet',str(folder/f'src/{name}/bin/Debug/net10.0/{name}.dll'),'--urls',f'http://127.0.0.1:{port}'],cwd=folder,stdout=log,stderr=log,env=env)
        servers.append(proc)
        for i in range(60):
            try:
                if request(f'http://127.0.0.1:{port}','GET','/')[0]==200:break
            except OSError:time.sleep(.2)
        else:raise RuntimeError(f'Server {name} did not start')

    for name,base,resource,compact,full in [
       ('BookGraphql','http://127.0.0.1:5200','books','id title','id title author year genre'),
       ('EduSubmit','http://127.0.0.1:5000','assignments','id title isOpen','id title dueDate submissionCount')]:
        status,body,raw=request(base,'GET','/');check(name+' service',status,200,body,raw)
        for fields in [compact,full]:
            status,body,raw=request(base,payload={'query':f'query {{ {resource} {{ {fields} }} }}'})
            check(name+' '+fields,status,200,body,raw)
            rows=body['data'][resource]
            assert len(rows)==(5 if name=='BookGraphql' else 3)
            assert all(set(r)==set(fields.split()) for r in rows)
            if 'submissionCount' in fields:assert [r['submissionCount'] for r in rows]==[2,1,0]
        bad='price' if name=='BookGraphql' else 'score'
        status,body,raw=request(base,payload={'query':f'{{ {resource} {{ id {bad} }} }}'})
        check(name+' unknown field',status,400,body,raw);assert body['data'] is None and bad in body['errors'][0]
        for label,query,expected,reason in predictions[name]:
            method='GET' if label=='GET graphql' else 'POST'
            payload={'q':'{ assignments { id } }'} if label=='Sai khoa q' else {'query':query or '{ '+resource+' { id } }'}
            if label=='Query rong':payload={'query':''}
            status,body,raw=request(base,method,payload=payload,content_type=None if label=='Thieu Content-Type' else 'application/json')
            check(name+' '+label,status,expected,body,raw)
            if label=='Truong trung':assert list(body['data']['assignments'][0])==['id','title']
            if label=='Truong goc banana':assert list(body['data'])==['assignments']
        # The regex is not a complete syntax validator. Keep the limitation visible.
        status,body,raw=request(base,payload={'query':f'query {{ {resource} {{ id }}'})
        check(name+' missing outer brace (regex limitation)',status,200,body,raw)
        status,body,raw=request(base,payload={'query':'x'*10001})
        check(name+' length bound',status,400,body,raw)

    base='http://127.0.0.1:5000'
    status,body,raw=request(base,payload={'query':'{ assignments { id title maxPoints } }'})
    check('EduSubmit maxPoints',status,200,body,raw)
    assert [a['maxPoints'] for a in body['data']['assignments']]==[10,10,20]
    run_client(BOOK,'BookGraphql.Client','http://127.0.0.1:5200','book-client.txt')
    run_client(EDU,'Submission.GraphqlClient',base,'edu-client.txt',['--benchmark'])
    rest=request(base,'GET','/api/assignments')[2]
    graphql=request(base,payload={'query':'{ assignments { id title isOpen } }'})[2]
    assert len(graphql)<len(rest)
    measurement={'restBodyBytes':len(rest),'graphqlBodyBytes':len(graphql),'savedPercent':round(100*(1-len(graphql)/len(rest)),2),'scope':'UTF-8 response body only, same local dataset, maxPoints included in REST'}
    (OUT/'bytes.json').write_text(json.dumps(measurement,indent=2),encoding='utf-8')
finally:
    for proc in servers:
        if proc.poll() is None:proc.terminate();proc.wait(timeout=10)
    for log in logs:log.close()

# Independent-process failure: stop OUR servers, then run clients with a closed port.
for folder,name,port in [(BOOK,'BookGraphql.Client',5200),(EDU,'Submission.GraphqlClient',5000)]:
    r=subprocess.run(['dotnet',str(folder/f'src/{name}/bin/Debug/net10.0/{name}.dll'),f'http://127.0.0.1:{port}'],capture_output=True,text=True,encoding='utf-8',timeout=20)
    assert r.returncode==1 and 'Loi ket noi:' in r.stderr and 'Unhandled exception' not in r.stderr
    (OUT/f'{name}-network-error.txt').write_text(r.stdout+r.stderr,encoding='utf-8')
    results.append({'case':name+' server stopped','status':'handled connection error','exitCode':r.returncode})

(OUT/'results.json').write_text(json.dumps({'ranAt':datetime.now(timezone.utc).isoformat(),'results':results},ensure_ascii=False,indent=2),encoding='utf-8')
print(f'PASS: {len(results)} integration cases. Results: evidence/results.json')
print(json.dumps(measurement))
