"""Giữ các tiến trình chạy để quan sát RabbitMQ khi chụp minh chứng."""
import os, subprocess, sys, time
from pathlib import Path
root=Path(__file__).resolve().parent
out=root/"ketqua"/"live"
out.mkdir(parents=True,exist_ok=True)
children=[]
def launch(solution,name,args=(),env=None,label=None):
    base=root/solution/"src"/name
    f=(out/((label or name)+".log")).open("w",encoding="utf-8")
    p=subprocess.Popen(["dotnet",str(base/"bin"/"Debug"/"net10.0"/(name+".dll")),*args],
        cwd=base,env={**os.environ,**(env or {})},stdout=f,stderr=subprocess.STDOUT,
        creationflags=getattr(subprocess,"CREATE_NO_WINDOW",0))
    children.append((p,f))
    return p
try:
    mode=sys.argv[1] if len(sys.argv)>1 else "pub"
    if mode=="pub":
        s="PubSubDemo"
        for pattern,label in [("order.*","order"),("user.*","user"),("#","hash")]:
            launch(s,"EventSubscriber",[pattern],label=label)
        time.sleep(3)
        p=launch(s,"EventPublisher")
        p.wait(timeout=15)
    elif mode=="edu":
        s="EventDrivenNotificationSystem"
        launch(s,"Submission.Api",env={"ASPNETCORE_URLS":"http://localhost:5200"})
        launch(s,"Notification.Api",env={"ASPNETCORE_URLS":"http://localhost:5300"})
        launch(s,"Grading.Worker")
        launch(s,"Analytics.Worker")
        time.sleep(4)
        p=launch(s,"Submission.RealtimeClient")
        p.wait(timeout=25)
    else: raise ValueError("Chọn pub hoặc edu")
    print("Đang chạy",mode,". Bản ghi:",out,flush=True)
    while True: time.sleep(2)
except KeyboardInterrupt: pass
finally:
    for p,f in reversed(children):
        if p.poll() is None: p.terminate()
        try: p.wait(timeout=5)
        except subprocess.TimeoutExpired: p.kill(); p.wait()
        f.close()

