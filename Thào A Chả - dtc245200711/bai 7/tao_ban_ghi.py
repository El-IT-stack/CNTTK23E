"""Tạo ảnh bản ghi từ dữ liệu kiểm thử đã lưu. Các ảnh này được ghi nhãn rõ nguồn."""
from PIL import Image, ImageDraw, ImageFont
from pathlib import Path
import json, textwrap
root=Path(__file__).resolve().parent
out=root/"ketqua"
fonts=Path("C:/Windows/Fonts")
title=ImageFont.truetype(str(fonts/"segoeuib.ttf"),32)
sub=ImageFont.truetype(str(fonts/"segoeui.ttf"),20)
mono=ImageFont.truetype(str(fonts/"consola.ttf"),19)
head=ImageFont.truetype(str(fonts/"segoeuib.ttf"),21)
def read(name): return (out/name).read_text(encoding="utf-8",errors="replace")
def selected(name, terms):
    return "\n".join(x for x in read(name).splitlines() if any(t in x for t in terms))
connections=json.loads(read("B5-connections.json"))
groups={
 "B5":("Connections RabbitMQ", [("Tên kết nối trong bản ghi Management API",
   "\n".join(x["client_properties"].get("connection_name","") for x in connections) +
   "\n"+json.loads(read("P0-overview.json"))["node"])]),
 "PT2a":("Hàng đợi khi Notification.Api dừng", [("RabbitMQ Management API",read("PT2a-queue.json")),
   ("Grading.Worker",selected("E4-E5-worker.log",["71104","71105"]))]),
 "PT2b":("Notification.Api khởi động lại", [("Bản ghi nhận sự kiện",read("PT2b-notification.log"))]),
 "PT3":("Routing key sai", [("Grading.Worker · Demo__RoutingKey=submission.grade",read("PT3-wrong-routing.log")),
    ("Submission.RealtimeClient",read("PT3-client-timeout.log"))]),
 "PT4a":("Chống trùng bật", [("Publisher",read("PT4a-duplicate.log")),
    ("Subscriber order.*",selected("B2-order.log",["Thanh toan don hang","Bo qua trung lap"]))]),
 "PT4b":("Chống trùng tắt", [("Publisher",read("PT4b-publisher.log")),
    ("Subscriber · Demo__DisableDedup=true",read("PT4b-no-dedup.log"))])
}
for key,(label,cards) in groups.items():
    width=1500
    cols=2 if len(cards)>1 else 1
    margin=38; gap=20
    cw=(width-2*margin-gap*(cols-1))//cols
    temp=Image.new("RGB",(width,1800),"#edf2f7")
    d=ImageDraw.Draw(temp)
    d.text((margin,25),"Bài 7 · Thào A Chả · DTC245200711",font=title,fill="#152c40")
    d.text((margin,73),key+" · "+label,font=head,fill="#245c82")
    d.text((margin,104),"Bản ghi kiểm thử thực tế · Trích từ kết quả đã lưu trong ketqua",font=sub,fill="#476379")
    y=150; maxy=y
    for i,(label,content) in enumerate(cards):
        x=margin+(i%cols)*(cw+gap)
        lines=[]
        for line in content.strip().splitlines():
            lines.extend(textwrap.wrap(line,width=max(25,int((cw-38)/11.5)),replace_whitespace=False) or [""])
        lines=lines[:55]
        height=64+len(lines)*25+18
        d.rounded_rectangle((x,y,x+cw,y+height),radius=12,fill="#152637")
        d.text((x+18,y+14),label,font=head,fill="#8ce5c8")
        for n,line in enumerate(lines):
            d.text((x+18,y+49+n*25),line,font=mono,fill="#e2eefb")
        maxy=max(maxy,y+height)
    temp.crop((0,0,width,maxy+35)).save(root/"anh"/(key+".png"))

