"""Chạy PT3 với routing key sai và lưu bản ghi thực tế."""
import os, subprocess, time, urllib.request
from pathlib import Path
root=Path(__file__).resolve().parent
out=root/"ketqua"
base=root/"EventDrivenNotificationSystem"/"src"
children=[]
def start(name,label,extra=None):
    f=(out/(label+".log")).open("w",encoding="utf-8")
    p=subprocess.Popen(["dotnet",str(base/name/"bin"/"Debug"/"net10.0"/(name+".dll"))],
        cwd=base/name,stdout=f,stderr=subprocess.STDOUT,
        env={**os.environ,**(extra or {})},creationflags=getattr(subprocess,"CREATE_NO_WINDOW",0))
    children.append((p,f))
    return p
try:
    start("Submission.Api","PT3-submission-api",{"ASPNETCORE_URLS":"http://localhost:5200"})
    start("Notification.Api","PT3-notification",{"ASPNETCORE_URLS":"http://localhost:5300"})
    start("Grading.Worker","PT3-wrong-routing",{"Demo__RoutingKey":"submission.grade"})
    time.sleep(4)
    p=start("Submission.RealtimeClient","PT3-client-timeout")
    p.wait(timeout=30)
    print("PT3 client exit",p.returncode)
finally:
    for p,f in reversed(children):
        if p.poll() is None: p.terminate()
        try: p.wait(timeout=5)
        except subprocess.TimeoutExpired: p.kill(); p.wait()
        f.close()

