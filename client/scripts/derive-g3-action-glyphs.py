"""Extract reusable cream letter contours directly from approved G3 word artwork.
Connected components preserve slant/curves without cutting diagonal strokes.
Only unambiguous individual-letter components are used; joined groups stay words.
"""
from pathlib import Path
import json,statistics
from PIL import Image,ImageDraw
ROOT=Path(__file__).resolve().parents[2];A=ROOT/'client/apps/resources/Fonts/HandPainted'
im=Image.open(A/'approved-g3.png').convert('RGB')
# Label components in increasing left edge order; None denotes joined glyphs.
words=[('Login',(289,178,566,308),272,['L','o','g',None,None]),
 ('Delete',(991,178,1295,292),282,['D','e',None,None]),
 ('View',(177,380,377,493),480,['V','i',None,'e','w']),
 ('Credits',(378,381,662,493),480,['C','r','e',None,None,'t','s']),
 ('Create',(881,382,1114,487),477,['C','r','e','a','t','e']),
 ('Account',(1120,382,1382,487),475,['A','c','c','o','u','n','t']),
 ('Paperdoll',(210,591,636,713),686,['P','a','p','e','r','d','o',None]),
 ('Loadouts',(943,592,1344,703),688,['L','o','a',None,'s'])]
def cream(tile):
 m=Image.new('L',tile.size)
 for y in range(tile.height):
  for x in range(tile.width):
   r,g,b=tile.getpixel((x,y))
   if r>180 and g>160 and b>100 and g-b>25 and r-g<50:m.putpixel((x,y),255)
 return m

def components(mask):
 remaining={(x,y) for y in range(mask.height) for x in range(mask.width) if mask.getpixel((x,y))};parts=[]
 while remaining:
  seed=remaining.pop();q=[seed]
  for x,y in q:
   for dx,dy in [(1,0),(-1,0),(0,1),(0,-1)]:
    p=x+dx,y+dy
    if p in remaining:remaining.remove(p);q.append(p)
  if len(q)>20:parts.append(q)
 return sorted(parts,key=lambda q:min(x for x,y in q))

samples={};wordmeta={}
for word,box,base,labels in words:
 mask=cream(im.crop(box));parts=components(mask);assert len(parts)==len(labels),(word,len(parts))
 # First component is the capital: its top is the shared cap-height anchor.
 captop=min(y for x,y in parts[0]);cap=base-box[1]-captop;scale=48/cap
 wordmeta[word]={'box':box,'baseline':base,'cap':cap}
 for i,(char,part) in enumerate(zip(labels,parts)):
  if char is None:continue
  if char=='i':part=part+parts[i+1] # dot is separate paint, not another letter
  m=Image.new('L',mask.size)
  for p in part:m.putpixel(p,255)
  bounds=m.getbbox();m=m.crop(bounds)
  size=max(2,round(m.width*scale)),max(2,round(m.height*scale))
  m=m.resize(size,Image.Resampling.LANCZOS).point(lambda p:255 if p>=115 else 0)
  baseline=round((base-box[1]-bounds[1])*scale)
  samples.setdefault(char,[]).append((m,baseline,word))
# Use unjoined exact lowercase l in sample strip. Keep compact approved capital L.
for char,box in [('L',(580,830,659,940)),('l',(727,827,796,940))]:
 m=cream(im.crop(box));m=m.crop(m.getbbox());m=m.resize((round(m.width*48/m.height),48),Image.Resampling.LANCZOS).point(lambda p:255 if p>=115 else 0)
 samples[char]=[(m,48,'sample')]
D=A/'g3-glyphs';D.mkdir(exist_ok=True);meta={}
# Prefer Create/Account for letters shared by login labels: same approved strokes.
priority={'Create':0,'Account':1,'View':2,'Credits':3,'Paperdoll':4,'Delete':5,'Login':6,'Loadouts':7,'sample':-1}
for c,values in samples.items():
 values.sort(key=lambda v:priority[v[2]])
 m,b,word=values[0];meta[c]={'baseline':b,'grid':48,'files':[],'sources':[]}
 for i,(img,baseline,source) in enumerate(values[:3]):
  # Preserve repeated painted contours while aligning their metric box.
  img=img.resize(m.size,Image.Resampling.NEAREST);name=f'{ord(c):04x}-{i}.png';img.save(D/name)
  meta[c]['files'].append(name);meta[c]['sources'].append(source)
(A/'g3-glyphs.json').write_text(json.dumps(meta,indent=2)+'\n')
(A/'g3-words.json').write_text(json.dumps(wordmeta,indent=2)+'\n')
proof=Image.new('RGB',(1200,600),'white');draw=ImageDraw.Draw(proof)
for i,(c,entry) in enumerate(sorted(meta.items())):
 x=20+(i%10)*118;y=20+(i//10)*185
 draw.text((x,y),c,fill='black');m=Image.open(D/entry['files'][0]);tile=Image.new('RGB',m.size,'white');tile.paste('black',mask=m)
 proof.paste(tile.resize((m.width*2,m.height*2),Image.Resampling.NEAREST),(x,y+22))
proof.save('/tmp/g3-derived-glyphs.png')
print('Derived actual G3 letters:', ''.join(sorted(meta)))
