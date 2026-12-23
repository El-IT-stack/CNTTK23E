from pathlib import Path
from PIL import Image,ImageDraw,ImageFont
p=Path('Bai6/evidence');font=ImageFont.truetype('C:/Windows/Fonts/consola.ttf',20)
for name,files in [('BT2',['BT2-W1.log','BT2-W2.log','BT2-W3.log','BT2-finished.json']),('BT3',['BT3-before.json','BT3-after.json','BT3-W1.log','BT3-W2.log']),('BT4',['BT4-Grading.log','BT4-Notification.log','BT4-finished.json'])]:
 lines=[name+' - ANH KET XUAT TU LOG THUC NGHIEM','']
 for f in files:lines += [f]+(p/f).read_text(encoding='utf-8').splitlines()+['']
 im=Image.new('RGB',(1400,len(lines)*27+40),'#101820');d=ImageDraw.Draw(im)
 for i,line in enumerate(lines):d.text((20,20+i*27),line,font=font,fill='#e1edf5')
 im.save(p/(name+'.png'))
