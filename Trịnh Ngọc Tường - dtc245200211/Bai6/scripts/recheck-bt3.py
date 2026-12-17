from pathlib import Path
p=Path("Bai6/scripts/run-practice.py")
s=p.read_text(encoding="utf-8-sig").replace("time.sleep(6);snapshot","time.sleep(15);snapshot")
p.write_text(s,encoding="utf-8")
exec(s.split("try:\n launch")[0])
try:
 launch("Submission.Api","BT3-api")
 w=launch("Grading.Worker","BT3-W1",30)
 send(1);time.sleep(6);snapshot("BT3-before")
 stop(w);time.sleep(15);snapshot("BT3-after")
 w=launch("Grading.Worker","BT3-W2");time.sleep(6);stop(w)
finally:
 for p,f in procs:
  if p.poll() is None:stop(p)
  f.close()
