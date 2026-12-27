"""Hiển thị bản ghi kiểm thử đã lưu để chụp và đối chiếu."""
from http.server import BaseHTTPRequestHandler,HTTPServer
from urllib.parse import urlparse,parse_qs
from pathlib import Path
import html,json
root=Path(__file__).resolve().parent
out=root/"ketqua"
groups={
 "B5":["B5-connections.json"],
 "PT2a":["PT2a-queue.json","E4-E5-worker.log"],
 "PT2b":["PT2b-notification.log"],
 "PT3":["PT3-wrong-routing.log","PT3-client-timeout.log"],
 "PT4a":["PT4a-duplicate.log","B2-order.log"],
 "PT4b":["PT4b-publisher.log","PT4b-no-dedup.log"],
}
notes={
 "B5":"Ảnh chụp bản ghi Connections từ RabbitMQ Management API trong lúc chạy.",
 "PT2a":"Notification.Api đã dừng. Số liệu hàng đợi được đọc từ RabbitMQ.",
 "PT2b":"Notification.Api khởi động lại và nhận các sự kiện đang chờ.",
 "PT3":"Biến Demo__RoutingKey được đặt thành submission.grade trong lượt thử.",
 "PT4a":"Subscriber bật chống trùng.",
 "PT4b":"Subscriber đặt Demo__DisableDedup=true trong lượt thử.",
}
class Handler(BaseHTTPRequestHandler):
 def do_GET(self):
  key=parse_qs(urlparse(self.path).query).get("name",["B5"])[0]
  if key not in groups: key="B5"
  cards=[]
  for file in groups[key]:
   content=(out/file).read_text(encoding="utf-8",errors="replace")
   if file=="B5-connections.json":
    content="\n".join(x["client_properties"].get("connection_name","") for x in json.loads(content))+"\nrabbit@rmq-dtc245200711"
   if key=="PT4a" and file=="B2-order.log":
    content="\n".join(x for x in content.splitlines() if "Bo qua trung lap" in x or "Thanh toan don hang" in x)
   cards.append("<article><h2>"+html.escape(file)+"</h2><pre>"+html.escape(content[-2800:])+"</pre></article>")
  if key=="PT3":
   cards.insert(0,"<article><h2>Program.cs</h2><pre>"+html.escape('var routingKey = Environment.GetEnvironmentVariable("Demo__RoutingKey") ?? MessagingNames.SubmissionGradedRoutingKey;\n// PT3: Demo__RoutingKey=submission.grade')+"</pre></article>")
  links=" · ".join('<a href="/?name='+k+'">'+k+'</a>' for k in groups)
  doc="""<!doctype html><meta charset=utf-8><title>Bản ghi kiểm thử Bài 7</title>
  <style>body{font:16px Segoe UI,sans-serif;color:#183044;background:#edf2f7;margin:28px}h1{margin-bottom:4px}main{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:16px;margin-top:20px}article{background:#152637;color:#e7f2ff;border-radius:10px;padding:18px;overflow-wrap:anywhere}h2{font-size:17px;color:#83e3c6;margin-top:0}pre{white-space:pre-wrap;font:15px Consolas,monospace}a{color:#15588b}</style>
  <h1>Bài 7 · Thào A Chả · DTC245200711 · KEY</h1><p>NOTE</p>LINKS<main>CARDS</main>"""
  b=doc.replace("KEY",key).replace("NOTE",notes[key]).replace("LINKS",links).replace("CARDS","".join(cards)).encode("utf-8")
  self.send_response(200);self.send_header("Content-Type","text/html; charset=utf-8");self.end_headers();self.wfile.write(b)
HTTPServer(("127.0.0.1",8766),Handler).serve_forever()

