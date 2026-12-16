from pathlib import Path
from PIL import Image,ImageDraw
import math,statistics,json
ROOT=Path(__file__).resolve().parents[2];A=ROOT/'client/apps/resources/Fonts/HandPainted'
im=Image.open(A/'approved-d6a.png').convert('RGB')
words=[('Connect',(260,332,600,439)),('View',(917,332,1098,438)),('Credits',(1104,331,1368,438)),('Create',(177,542,410,642)),('Account',(418,540,680,641)),('Forgot',(897,541,1099,641)),('Password',(1106,538,1401,641)),('Character',(401,752,696,847)),('Loadouts',(973,749,1325,850))]
prior=dict(C=.70,V=.7,A=.7,F=.6,P=.6,L=.5,a=.48,c=.44,d=.5,e=.45,g=.50,h=.52,i=.22,n=.52,o=.5,r=.35,s=.4,t=.4,u=.52,w=.68)
samples={};debug=Image.new('RGB',(1600,1200),'white');draw=ImageDraw.Draw(debug)
for wi,(word,box) in enumerate(words):
 tile=im.crop(box);mask=Image.new('L',tile.size)
 for y in range(tile.height):
  for x in range(tile.width):
   r,g,b=tile.getpixel((x,y))
   if r>175 and g>165 and b>110 and g-b>30 and r-g<45:mask.putpixel((x,y),255)
 mask=mask.crop(mask.getbbox());W,H=mask.size;hist=[sum(mask.getpixel((x,y))>0 for y in range(H)) for x in range(W)]
 weights=[prior[c] for c in word];weights=[x*W/sum(weights) for x in weights]
 dp={0:(0,[])}
 for ci,char in enumerate(word):
  nxt={};expected=weights[ci]
  for start,(cost,path) in dp.items():
   for end in range(start+max(3,round(expected*.45)),min(W,start+round(expected*1.8))+1):
    if ci==len(word)-1 and end!=W:continue
    if ci<len(word)-1 and end>=W:continue
    cut=0 if end==W else (hist[end]+hist[end-1])/H*12
    value=cost+((end-start-expected)/expected)**2*50+cut
    if end not in nxt or value<nxt[end][0]:nxt[end]=(value,path+[end])
  dp=nxt
 if W not in dp:raise ValueError(word)
 cuts=[0]+dp[W][1];segments=[]
 for c,l,r in zip(word,cuts,cuts[1:]):
  part=mask.crop((l,0,r,H));bounds=part.getbbox();segments.append((c,part.crop(bounds),bounds))
 base=statistics.median(b[3] for c,p,b in segments if c not in 'gjpqy')
 captop=min(b[1] for c,p,b in segments if c.isupper());scale=48/(base-captop)
 draw.text((8,wi*125+5),word,fill='black')
 for j,(c,part,b) in enumerate(segments):
  width=max(2,round(part.width*scale));height=max(2,round(part.height*scale));baseline=round((base-b[1])*scale)
  glyph=part.resize((width,height),Image.Resampling.LANCZOS).point(lambda p:255 if p>=128 else 0)
  remaining={(x,y) for y in range(glyph.height) for x in range(glyph.width) if glyph.getpixel((x,y))}
  components=[]
  while remaining:
   seed=remaining.pop();queue=[seed]
   for xx,yy in queue:
    for dx,dy in ((1,0),(-1,0),(0,1),(0,-1),(1,1),(-1,-1),(1,-1),(-1,1)):
     point=(xx+dx,yy+dy)
     if point in remaining:remaining.remove(point);queue.append(point)
   components.append(queue)
  components.sort(key=len,reverse=True);main=components[0];keep=list(main)
  if c in 'ij':
   center=sum(x for x,y in main)/len(main)
   for comp in components[1:]:
    if max(y for x,y in comp)<min(y for x,y in main) and abs(sum(x for x,y in comp)/len(comp)-center)<=4:keep+=comp
  clean=Image.new('L',glyph.size)
  for point in keep:clean.putpixel(point,255)
  bb=clean.getbbox();glyph=clean.crop(bb);baseline-=bb[1]

  samples.setdefault(c,[]).append((glyph,baseline))
  pos=(150+j*90,wi*125+5);d=Image.new('RGB',(80,105),'white');dd=ImageDraw.Draw(d);dd.text((2,0),c,fill='black')
  g=Image.new('RGB',glyph.size,'white');g.paste('black',(0,0,glyph.width,glyph.height),glyph)
  g=g.resize((glyph.width*2,glyph.height*2),Image.Resampling.NEAREST);d.paste(g,(2,22));debug.paste(d,pos)
(A/'approved-glyphs').mkdir(exist_ok=True);meta={}
for char,values in samples.items():
 # Keep actual repeated hand-painted forms as alternates, with equal metrics.
 median_width=statistics.median(x[0].width for x in values)
 values.sort(key=lambda v:abs(v[0].width-median_width))
 base,baseline=values[0];meta[char]={'baseline':baseline,'grid':48,'files':[]}
 for i,(image,_) in enumerate(values[:3]):
  image=image.resize(base.size,Image.Resampling.NEAREST);file=f'{ord(char):04x}-{i}.png';image.save(A/'approved-glyphs'/file);meta[char]['files'].append(file)
(A/'approved-glyphs.json').write_text(json.dumps(meta,indent=2))
debug.save('/tmp/approved-glyph-segmentation.png');print('Derived', ''.join(sorted(samples)))
