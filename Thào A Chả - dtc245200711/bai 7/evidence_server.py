"""Trang xem bản ghi kiểm thử và lưu ảnh chụp trình duyệt trên máy cục bộ."""
from http.server import BaseHTTPRequestHandler, HTTPServer
from urllib.parse import urlparse, parse_qs
from pathlib import Path
import html, json, io
from PIL import Image

ROOT = Path(__file__).resolve().parent
GROUPS = {
 "B2": ["B2-publisher", "B2-order", "B2-user", "B2-hash"],
 "B4": ["E3-submission-api", "E6-E7-notification", "E4-E5-worker", "B4-realtime-client"],
 "B6": [], "B7": ["B7-analytics"], "PT1": ["PT1-publisher", "PT1-order-hash"],
 "PT2a": ["PT2a-queue", "E4-E5-worker"], "PT2b": ["PT2b-notification"],
 "PT3": ["PT3-wrong-routing", "PT3-client-timeout"],
 "PT4a": ["PT4a-duplicate", "B2-order"], "PT4b": ["PT4b-publisher", "PT4b-no-dedup"]
}
class Handler(BaseHTTPRequestHandler):
 def do_GET(self):
  u = urlparse(self.path)
  key = parse_qs(u.query).get("name", ["B2"])[0]
  if u.path == "/capture" and key in {"B1","B2","B3","B4","B5","B6","B7","PT1","PT2a","PT2b","PT3","PT4a","PT4b"}:
   body = """<!doctype html><meta charset=utf-8><title>Lưu ảnh minh chứng</title>
   <h1>Dán ảnh chụp vào đây</h1><p id=msg>Nhấn Ctrl+V.</p><script>
   document.addEventListener('paste', async e => {
     let file = [...e.clipboardData.items].find(i => i.type === 'image/png' || i.type === 'image/jpeg')?.getAsFile();
     if (!file) {
       const text = e.clipboardData.getData('text/plain');
       if (text) { e.preventDefault(); const bytes = Uint8Array.from(atob(text), c=>c.charCodeAt(0)); file = new Blob([bytes], {type:'image/jpeg'}); }
     }
     if (!file) {document.getElementById('msg').textContent='Không có ảnh';return;}
     const r = await fetch('/save?name=KEY', {method:'POST',body:file});
     document.getElementById('msg').textContent = await r.text();
   });</script>""".replace("KEY", key)
  else:
   if key not in GROUPS: key = "B2"
   cards = []
   for label in GROUPS[key]:
    p = ROOT / "ketqua" / (label + ".log")
    if not p.exists(): p = ROOT / "ketqua" / (label + ".json")
    content = p.read_text(encoding="utf-8", errors="replace") if p.exists() else "Chưa có bản ghi"
    cards.append("<section><h2>"+html.escape(label)+"</h2><pre>"+html.escape(content[-3500:])+"</pre></section>")
   if key == "B6":
    data = json.loads((ROOT/"ketqua"/"ket-qua.json").read_text(encoding="utf-8"))
    cards = ["<section><h2>"+html.escape(str(r["ca"]))+"</h2><pre>"+html.escape(json.dumps(r["thuc_te"],ensure_ascii=False,indent=2))+"</pre></section>" for r in data if str(r["ca"]).startswith(("HTTP-","E6-3","E3-1"))]
   body = """<!doctype html><meta charset=utf-8><title>Bài 7 - Bản ghi kiểm thử</title>
   <style>body{background:#edf2f7;color:#15283d;font:16px Segoe UI,sans-serif;margin:24px}header{margin-bottom:20px}main{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:14px}section{background:#142333;color:#e6f2ff;border-radius:10px;padding:16px;min-height:130px;overflow-wrap:anywhere}h2{font-size:17px;color:#8fe2cb;margin:0 0 12px}pre{white-space:pre-wrap;font:14px Consolas,monospace;margin:0}a{color:#175c91;margin-right:10px}</style>
   <header><h1>Bài 7 · Thào A Chả · DTC245200711</h1><p>Bản ghi từ các tiến trình kiểm thử thực tế</p>LINKS</header><main>CARDS</main>"""
   links = " ".join('<a href="/?name='+k+'">'+k+'</a>' for k in GROUPS)
   body = body.replace("LINKS", links).replace("CARDS", "".join(cards))
  b=body.encode("utf-8")
  self.send_response(200); self.send_header("Content-Type","text/html; charset=utf-8"); self.end_headers(); self.wfile.write(b)
 def do_POST(self):
  u=urlparse(self.path); key=parse_qs(u.query).get("name",[""])[0]
  n=int(self.headers.get("Content-Length","0"))
  if u.path != "/save" or key not in {"B1","B2","B3","B4","B5","B6","B7","PT1","PT2a","PT2b","PT3","PT4a","PT4b"} or not 0<n<10000000:
   self.send_error(400); return
  data=self.rfile.read(n)
  if not data.startswith((b"\x89PNG\r\n\x1a\n",b"\xff\xd8\xff")):
   self.send_error(400); return
  ext=".png" if data.startswith(b"\x89PNG") else ".jpg"
  Image.open(io.BytesIO(data)).save(ROOT/"anh"/(key+".png"))
  ext=".png"
  self.send_response(200); self.end_headers(); self.wfile.write(("Đã lưu "+key+ext).encode("utf-8"))
HTTPServer(("127.0.0.1",8765),Handler).serve_forever()

