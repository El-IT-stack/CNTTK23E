"""Build, run real integration checks, then screenshot transparent log views.
Requires Edge + Playwright and the local RabbitMQ container from compose.yaml.
Run: python resubmit-evidence.py. Does not purge queues.
"""
from pathlib import Path
import subprocess, json, html, datetime
from playwright.sync_api import sync_playwright

ROOT=Path(__file__).resolve().parent
E=ROOT/'evidence'
A=ROOT/'anh'
A.mkdir(exist_ok=True)

def run(args, name):
    result=subprocess.run(args,cwd=ROOT,capture_output=True,text=True,encoding='utf-8',errors='replace')
    (E/name).write_text('$ '+' '.join(args)+'\n'+result.stdout+result.stderr,encoding='utf-8')
    print(name, 'exit',result.returncode,flush=True)
    if result.returncode: raise RuntimeError(name+' failed; see evidence log')

def read(name): return (E/name).read_text(encoding='utf-8-sig')
def pretty(value): return json.dumps(value,ensure_ascii=False,indent=2)

if '--capture-only' not in __import__('sys').argv:
    for solution, log in [('TaskQueueDemo','build-task.log'),('AsyncQueueSubmissionSystem','build-edusubmit.log')]:
        run(['dotnet','build',solution+'/'+solution+'.slnx','--no-restore'],log)
    run(['python','verify.py'],'resubmit-integration.log')
    run(['python','verify-broker.py'],'resubmit-broker.log')

git=subprocess.check_output(['git','-c','safe.directory=D:/ptudpt/bai6-resubmit','rev-parse','--short','HEAD'],cwd=ROOT,text=True).strip()
http=json.loads(read('http-results.json'))
bt2=json.loads(read('bt2.json'))
before=json.loads(read('bt3-before-kill.json'))
after=json.loads(read('bt3-after-kill.json'))
def queue_summary(q):
    return pretty({k:q.get(k) for k in ['name','messages_ready','messages_unacknowledged','consumers','messages']})

views=[
 ('CD1','TaskQueueDemo: build, gui va xu ly cong viec',[
  ('Build 0 loi',read('build-task.log')),
  ('MessageSender',read('sender.log')[-2600:]),
  ('TaskProcessor W1/W2',read('task-W1.log')[-1800:]+'\n'+read('task-W2.log')[-1800:])]),
 ('CD2','EduSubmit: build, POST 202 va cham nen',[
  ('Build 0 loi',read('build-edusubmit.log')),
  ('POST priority 3, GET trang thai',pretty(http['accepted'][0])+'\n'+pretty(http['poll'])),
  ('Grading.Worker',read('grading-backlog.log'))]),
 ('PT1','BT1: priority va dau vao khong hop le',[
  ('POST priority 3 -> 202',pretty(http['accepted'][0])),
  ('POST priority 9 -> 400',pretty(http['priority 9'])),
  ('POST thieu answerText -> 400',pretty(http['missing answer'])),
  ('JSON hong -> 400',pretty(http['bad json']))]),
 ('PT2','BT2: ba worker chia muoi bai',[
  ('Lenh: WORKER_NAME=W1/W2/W3 dotnet Grading.Worker.dll; POST 10 bai',pretty(bt2)),
  ('Log cua ba worker','\n'.join(read('grading-W'+str(i)+'.log') for i in range(1,4)))]),
 ('PT3a','BT3: truoc khi ngat worker, chua ACK',[
  ('Khoi dong worker voi delay 300 giay',read('grading-before-kill.log')),
  ('GET RabbitMQ /api/queues/%2F/edusubmit.grading.jobs truoc kill',queue_summary(before))]),
 ('PT3b','BT3: kill worker, giao lai va ACK',[
  ('Thao tac: verify.py stop(doomed) -> proc.kill(); proc.wait()', 'Sau kill, GET RabbitMQ /api/queues/%2F/edusubmit.grading.jobs\n'+queue_summary(after)),
  ('Khoi dong worker Replacement, cung submissionId, GIAO LAI',read('grading-redelivery.log'))]),
 ('PT4a','BT4: Grading va Notification cung queue - phan cham',[
  ('Chay dong thoi hai consumer; POST 4 bai (verify.py BT4)',read('bt4-grading.log')),
  ('Consumer Notification nhan nhung ma khac',read('bt4-notification.log'))]),
 ('PT4b','BT4: Notification lay viec, khong broadcast',[
  ('Notification nghe edusubmit.grading.jobs, chi ghi nhat ky',read('bt4-notification.log')),
  ('Grading chi cham phan viec con lai',read('bt4-grading.log'))]),
 ('HTTP','Ket qua cac ca HTTP va broker',[
  ('Ca HTTP thuc te',pretty({k:v for k,v in http.items() if k!='accepted'})),
  ('Kiem tra tong hop',read('resubmit-integration.log')),
  ('Broker tat 503, bat lai khoi phuc',read('resubmit-broker.log'))]),
]
manifest=[]
with sync_playwright() as p:
    browser=p.chromium.launch(executable_path=r'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe',headless=True)
    page=browser.new_page(viewport={'width':1500,'height':1000},device_scale_factor=1)
    for code,title,sections in views:
        content='''<!doctype html><meta charset="utf-8"><style>
        body {margin:24px;color:#172033;background:#fff;font:17px Arial}
        h1 {font-size:25px} h2 {font-size:19px} pre {white-space:pre-wrap;overflow-wrap:anywhere;font:15px/1.4 Consolas,monospace;padding:12px;background:#f1f5f9}
        header {border-bottom:3px solid #216e39;padding-bottom:12px} p {margin:7px 0}
        </style><header><h1>'''+html.escape(code+' - '+title)+'</h1><p>Đàm Văn Việt — dtc245200682</p><p>'+html.escape(str(ROOT))+'</p><p>$ git rev-parse --short HEAD → '+git+'</p><p>Trang xem log chạy thật, không phải ảnh terminal. Chụp: '+datetime.datetime.now().isoformat(timespec='seconds')+'</p></header>'
        content+=''.join('<h2>'+html.escape(label)+'</h2><pre>'+html.escape(text)+'</pre>' for label,text in sections)
        target=A/(code+'.html');target.write_text(content,encoding='utf-8')
        page.goto(target.as_uri())
        page.screenshot(path=str(A/(code+'.png')),full_page=True)
        size=(A/(code+'.png')).stat().st_size
        assert size<=1000000,(code,size)
        manifest.append({'file':code+'.png','bytes':size,'commit':git,'path':str(ROOT)})
    browser.close()
(A/'manifest.json').write_text(pretty(manifest),encoding='utf-8')
print('Captured',len(manifest),'screenshots; all <= 1 MB',flush=True)
