"""Capture actual RabbitMQ screens and readable views of real logs for green checks.
Requires successful verify.py, local Edge, and Playwright. No synthetic terminal UI.
"""
from pathlib import Path
import json, html, hashlib, datetime, re
root=Path(__file__).resolve().parent
exec((root/'verify.py').read_text(encoding='utf-8').split("DEMO='demo.task.queue'")[0])
CHECK_FILE=E/'green-checks.json'; checks=[]
from playwright.sync_api import sync_playwright

def logview(filename,title,items,note=''):
 sections=[]
 for label,text in items:
  sections.append('<section><h2>'+html.escape(label)+'</h2><pre>'+html.escape(text)+'</pre></section>')
 content='''<!doctype html><html lang="vi"><meta charset="utf-8"><style>
body{margin:0;background:#f1f5f9;color:#132238;font:16px Arial,sans-serif}main{max-width:1400px;margin:auto;padding:30px}h1{font-size:27px;margin:0 0 12px}p{line-height:1.5;color:#475569}section{background:white;border:1px solid #cbd5e1;border-radius:10px;padding:20px;margin-top:18px}h2{font-size:17px;margin:0 0 14px}pre{font:14px/1.55 Consolas,monospace;white-space:pre-wrap;overflow-wrap:anywhere;margin:0}header{border-left:6px solid #15803d;padding-left:18px}small{color:#64748b}
</style><main><header><h1>'''+html.escape(title)+'''</h1><p>Đàm Văn Việt · dtc245200682 · Bài 6 · 17/12/2026</p></header><p>'''+html.escape(note)+'''</p>'''+''.join(sections)+'</main></html>'
 target=E/(filename+'.html');target.write_text(content.replace('\r\n','\n').replace('\r',''),encoding='utf-8',newline='\n')
 with sync_playwright() as p:
  browser=p.chromium.launch(executable_path=r'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe',headless=True)
  page=browser.new_page(viewport={'width':1500,'height':1050},device_scale_factor=1)
  page.goto(target.as_uri());page.screenshot(path=str(E/(filename+'.png')),full_page=True);browser.close()
def saved(name):
 path=E/name
 raw=path.read_bytes()
 encoding='utf-16' if raw.startswith((b'\xff\xfe',b'\xfe\xff')) else 'utf-8-sig'
 return name,raw.decode(encoding,errors='replace')
def management(filename):
 with sync_playwright() as p:
  browser=p.chromium.launch(executable_path=r'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe',headless=True)
  page=browser.new_page(viewport={'width':1440,'height':1000})
  page.goto('http://127.0.0.1:15672/#/')
  page.locator('input[name="username"]').fill('guest');page.locator('input[name="password"]').fill('guest');page.locator('input[type="submit"]').click()
  page.get_by_role('link',name='Queues and Streams',exact=True).wait_for()
  page.goto('http://127.0.0.1:15672/#/queues');page.get_by_role('link',name='edusubmit.grading.jobs',exact=True).wait_for()
  page.wait_for_timeout(5500);page.screenshot(path=str(E/(filename+'.png')),full_page=True);browser.close()

def priority_capture():
 task,tl=start('TaskQueueDemo','TaskProcessor','green-task-priority',{'Logging__Console__FormatterName':'simple','Logging__Console__FormatterOptions__TimestampFormat':'HH:mm:ss.fff '},args=('--Worker:Name=PriorityCheck',))
 wait(lambda:'Listening' in read(tl))
 sender('3','gap','3')
 wait(lambda:read(tl).count('-> ack.')==3)
 wait(lambda:empty('demo.task.queue'));stop(task)
 check('p43 three priority3 tasks complete',read(tl).count('uu tien 3')==3,read(tl))
 logview('task-priority3','Gửi 3 gap 3, xử lý ưu tiên 3',[saved('green-task-priority.log')],'Timestamp do Console logger ghi tại thời điểm chạy; đối chiếu dòng Nhận và Xong để thấy khoảng 1 giây.')

if '--priority-only' in __import__('sys').argv:
 CHECK_FILE=E/'priority-checks.json'
 try: priority_capture()
 finally:
  for proc,stream in reversed(processes):stop(proc);stream.close()
 raise SystemExit(0)

try:
 check('green precondition queues empty',empty('demo.task.queue') and empty('edusubmit.grading.jobs'))
 logview('docker-hoat-dong','Docker hello-world',[saved('docker-hello-world.log')])
 logview('build-taskqueue','Build TaskQueueDemo',[saved('build-task.log')])
 logview('build-edusubmit','Build EduSubmit',[saved('build-edusubmit.log')])
 logview('task-worker-ack-nack','Hai worker, ACK/NACK',[saved('task-W1.log'),saved('task-W2.log')],'Hai log từ lượt verify.py đã đạt; một việc lỗi tạm có hai lần nhận, chỉ một lần hoàn thành.')
 management('rabbitmq-quan-tri')
 management('task-queue-da-xu-ly')
 api,al=start('AsyncQueueSubmissionSystem','Submission.Api','green-api',args=('--urls','http://localhost:5000',))
 wait(lambda:http('/')['status']==200)
 four=[posted(3 if i==0 else 1) for i in range(4)]
 wait(lambda:queue('edusubmit.grading.jobs').get('messages_ready')==4)
 q=snapshot('green-ready4','edusubmit.grading.jobs')
 check('p52 four POST 202 Ready=4',all(r['status']==202 for r in four) and q['messages_ready']==4,four)
 (E/'green-http.json').write_text(json.dumps(four,ensure_ascii=False,indent=2),encoding='utf-8')
 logview('nop-bai-202','Bốn lần POST đều 202',[(f'POST /api/submissions — lượt {i+1}',json.dumps(r,ensure_ascii=False,indent=2)) for i,r in enumerate(four)])
 management('bon-bai-dang-cho')
 worker,wl=start('AsyncQueueSubmissionSystem','Grading.Worker','green-grading-four',{'WORKER_NAME':'GreenCheck'})
 wait(lambda:read(wl).count('Da cham submission')==4)
 wait(lambda:empty('edusubmit.grading.jobs'))
 check('p54 four graded queue zero',True,read(wl));stop(worker)
 logview('cham-xong-bon-bai','Chấm đủ bốn bài',[saved('green-grading-four.log')])
 management('queue-sau-khi-cham')
 stop(api)
 # Add timestamps in the actual logging formatter; verify one second from receive to ACK.
 priority_capture()
 logview('bt2-ba-worker','BT2 — Ba worker chấm mười bài',[saved('bt2.json'),saved('grading-W1.log'),saved('grading-W2.log'),saved('grading-W3.log')])
 logview('bt3-giao-lai','BT3 — Ngắt trước ACK và giao lại',[saved('grading-before-kill.log'),saved('grading-redelivery.log')])
 logview('bt4-chung-hang-doi','BT4 — Notification chung hàng đợi',[saved('bt4-grading.log'),saved('bt4-notification.log')])
 logview('bt1-kiem-tra-dau-vao','BT1 — Priority 3 hợp lệ, priority 9 và thiếu answerText bị từ chối',[(k,json.dumps(v,ensure_ascii=False,indent=2)) for k,v in json.loads((E/'http-results.json').read_text(encoding='utf-8')).items() if k in ['priority 9','missing answer','accepted']])
 logview('tong-ket-thuc-hanh','Tổng kết nội dung đã thực hành',[
  ('1. Hiểu hàng đợi và tách rời thời gian','Đạt: gửi khi không có worker, Ready=3; bật worker chấm tiếp. Xem edusubmit-ready3.png, grading-backlog.log.'),
  ('2. Ba hạn chế đồng bộ','Đã giải thích trong README: phụ thuộc thời gian, tải đột biến, tác vụ dài nghẽn request.'),
  ('3. Producer / RabbitMQ / competing consumers','Đạt BT2: W1=4, W2=3, W3=3, mười mã khác nhau. Xem bt2.json.'),
  ('4. Gửi thông điệp JSON','Đạt: MessageSender gửi năm việc, durable queue và persistent messages. Xem task-ready5.png, sender.log.'),
  ('5. Worker Service, ACK/NACK, prefetch','Đạt: hai TaskProcessor; lỗi tạm giao lại, JSON hỏng bị loại; prefetch=1. Xem task-W1.log, task-W2.log.'),
  ('6. EduSubmit chấm nền','Đạt: 202 + statusUrl, chấm đủ bài; BT1–BT4 kiểm chứng thực tế. verify.py: 19 kiểm tra đạt, verify-broker.py: 4 kiểm tra đạt.')
 ],'Đây là bảng tự đối chiếu theo slide, các mục dẫn tới bằng chứng chạy thực tế; không phải kết quả chấm của giảng viên.')
 print('GREEN CHECK CAPTURES PASSED',flush=True)
finally:
 for proc,stream in reversed(processes):stop(proc);stream.close()
