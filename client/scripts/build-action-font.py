"""Build G3 refined action lettering from approved painted contours and its atlas.
Run: .local/font-tools/bin/python client/scripts/build-action-font.py
Wood, outline and fill colors are rendered separately by UIKit.
"""
from pathlib import Path
import json
from PIL import Image, ImageFont, ImageDraw
from fontTools.fontBuilder import FontBuilder
from fontTools.ttLib import TTFont
from fontTools.pens.ttGlyphPen import TTGlyphPen
from fontTools.feaLib.builder import addOpenTypeFeaturesFromString
ROOT=Path(__file__).resolve().parents[2]
ASSETS=ROOT/'client/apps/resources/Fonts/HandPainted'
GRID=48; UNIT=768//GRID
order=['.notdef','space'];glyphs={};metrics={};cmap={32:'space'};contours={}
for name in order:
 glyphs[name]=TTGlyphPen(None).glyph();metrics[name]=(12*UNIT,0)
def install(name,mask):
 contours[name]=(mask.copy(),baseline)
 # Trace the UNION boundary, not individual pixel rectangles: outlining
 # separate rows would create dark seams through the cream letter interiors.
 edges=set()
 for y in range(mask.height):
  for x in range(mask.width):
   if not mask.getpixel((x,y)):continue
   corners=[(x,y),(x+1,y),(x+1,y+1),(x,y+1)]
   for a,b in zip(corners,corners[1:]+corners[:1]):
    if (b,a) in edges:edges.remove((b,a))
    else:edges.add((a,b))
 pen=TTGlyphPen(None)
 while edges:
  a,b=min(edges);edges.remove((a,b));points=[a];current=b
  while current!=a:
   points.append(current)
   options=sorted(edge for edge in edges if edge[0]==current)
   if not options:raise ValueError(f'Open contour {name}')
   edge=options[0];edges.remove(edge);current=edge[1]
  points=[point for i,point in enumerate(points) if
    (point[0]-points[i-1][0])*(points[(i+1)%len(points)][1]-point[1]) !=
    (point[1]-points[i-1][1])*(points[(i+1)%len(points)][0]-point[0])]
  pen.moveTo(((points[0][0]+1)*UNIT,(baseline-points[0][1])*UNIT))
  for x,y in points[1:]:pen.lineTo(((x+1)*UNIT,(baseline-y)*UNIT))
  pen.closePath()
 glyphs[name]=pen.glyph();metrics[name]=((mask.width+1)*UNIT,UNIT)
def clean_atlas(mask,char):
 remaining={(x,y) for y in range(mask.height) for x in range(mask.width) if mask.getpixel((x,y))}
 parts=[]
 while remaining:
  seed=remaining.pop();queue=[seed]
  for x,y in queue:
   for dx,dy in ((1,0),(-1,0),(0,1),(0,-1),(1,1),(-1,-1),(1,-1),(-1,1)):
    point=x+dx,y+dy
    if point in remaining:remaining.remove(point);queue.append(point)
  parts.append(queue)
 parts.sort(key=len,reverse=True);keep=parts[0]
 if char in 'ij!?':
  center=sum(x for x,y in keep)/len(keep)
  for part in parts[1:]:
   if len(part)>len(parts[0])*.08 and abs(sum(x for x,y in part)/len(part)-center)<mask.width*.35:keep+=part
 result=Image.new('L',mask.size)
 for point in keep:result.putpixel(point,255)
 return result

def sized(mask,height):
 mask=mask.crop(mask.getbbox())
 return mask.resize((max(2,round(mask.width*height/mask.height)),height),Image.Resampling.LANCZOS).point(lambda p:255 if p>=128 else 0)

def paint_mask(box):
 tile=approved.crop(box);mask=Image.new('L',tile.size)
 for y in range(tile.height):
  for x in range(tile.width):
   r,g,b=tile.getpixel((x,y))
   if r>180 and g>160 and b>100 and g-b>25 and r-g<50:mask.putpixel((x,y),255)
 return mask

source=Image.open(ASSETS/'g3-alphabet.png').convert('L')
rows=['ABCDEFGH','IJKLMNOP','QRSTUVWX','YZabcdef','ghijklmn','opqrstuv','wxyz0123','456789!?']
bands=[(20,178),(205,358),(380,530),(545,704),(705,865),(866,1002),(1003,1130),(1131,1254)]
base_masks={}
for row,(top,bottom) in zip(rows,bands):
 for col,char in enumerate(row):
  # The painted B overhangs its nominal atlas cell on the right.
  # Keep the complete bowl; component filtering removes neighboring marks.
  right=round((col+1)*source.width/8)+(20 if char=='B' else 0)
  part=source.crop((round(col*source.width/8),top,right,bottom))
  mask=clean_atlas(part.point(lambda p:255 if p<128 else 0),char)
  if char in 'gjpqy':height=44;baseline=31
  elif char=='i':height=44;baseline=44
  elif char.islower() and char not in 'bdfhklt':height=31;baseline=31
  else:height=48;baseline=48
  mask=sized(mask,height)
  mask=mask.resize((max(2,round(mask.width*.88)),mask.height),Image.Resampling.NEAREST)
  name=f'uni{ord(char):04X}'
  order.append(name);cmap[ord(char)]=name;install(name,mask);base_masks[char]=(mask,baseline)

# Reusable letters come from actual approved paint components. This keeps
# Connect/Password and arbitrary captions in the same family as word ligatures.
# Joined groups are never cut by vertical rectangles, which would damage slants.
approved=Image.open(ASSETS/'approved-g3.png').convert('RGB')
approved_meta=json.loads((ASSETS/'g3-glyphs.json').read_text())
for char,entry in approved_meta.items():
 assert entry['grid']==GRID
 mask=Image.open(ASSETS/'g3-glyphs'/entry['files'][0]).convert('L')
 baseline=entry['baseline'];install(f'uni{ord(char):04X}',mask)
 base_masks[char]=(mask,baseline)

# Stable alternate forms use actual repeated painted glyphs where available.
for char in 'aceonrstC':
 mask,baseline=base_masks[char];name=f'uni{ord(char):04X}'
 for index in (1,2):
  files=approved_meta.get(char,{}).get('files',[])
  if index<len(files):alt=Image.open(ASSETS/'g3-glyphs'/files[index]).convert('L').resize(mask.size,Image.Resampling.NEAREST)
  else:
   alt=mask.copy()
   for y in range(4+index*2,min(20,mask.height)):
    xs=[x for x in range(mask.width) if mask.getpixel((x,y))]
    if len(xs)>5:alt.putpixel((xs[0] if index==1 else xs[-1],y),0);break
  alternate=name+('.alt' if index==1 else '.alt2');order.append(alternate);install(alternate,alt)

# Required word ligatures retain the actual approved G3 hand-painted shapes.
# Case-sensitive: lowercase captions must not silently acquire capitals.
word_sources=json.loads((ASSETS/'g3-words.json').read_text())
word_rules=[]
for word,entry in word_sources.items():
 box=entry['box'];bottom=entry['baseline']
 mask=paint_mask(box);bounds=mask.getbbox()
 if bounds is None:raise ValueError(word)
 mask=mask.crop(bounds);cap=entry['cap']
 scale=GRID/cap;baseline=GRID
 mask=mask.resize((round(mask.width*scale),round(mask.height*scale)),Image.Resampling.LANCZOS).point(lambda p:255 if p>=115 else 0)
 name='word.'+word;order.append(name);install(name,mask)
 word_rules.append('sub '+' '.join(f'uni{ord(c):04X}' for c in word)+' by '+name+';')

# OFL Carter One supplies only punctuation, rasterized onto the same fine grid.
font=ImageFont.truetype(str(ROOT/'.local/ui-fonts/CarterOne.ttf'),GRID)
for code in list(range(33,127))+[0x00d7,0x2013,0x2014,0x2018,0x2019,0x201c,0x201d,0x2026,0x2039,0x203a]:
 if code in cmap:continue
 char=chr(code);box=font.getbbox(char,anchor='ls')
 mask=Image.new('L',(max(1,box[2]-box[0]),max(1,box[3]-box[1])))
 ImageDraw.Draw(mask).text((-box[0],-box[1]),char,font=font,fill=255,anchor='ls')
 baseline=-box[1];mask=mask.point(lambda p:255 if p>=128 else 0)
 name=f'uni{code:04X}';order.append(name);cmap[code]=name;install(name,mask)
fb=FontBuilder(768,isTTF=True);fb.setupGlyphOrder(order);fb.setupCharacterMap(cmap)
fb.setupGlyf(glyphs);fb.setupHorizontalMetrics(metrics);fb.setupHorizontalHeader(ascent=896,descent=-256)
fb.setupNameTable({'licenseDescription':'Licensed under the SIL Open Font License, Version 1.1.','licenseInfoURL':'https://openfontlicense.org/','familyName':'EO Hand Painted Pixel','styleName':'Regular','uniqueFontIdentifier':'EOHandPaintedPixel-Regular-G3','fullName':'EO Hand Painted Pixel Regular','psName':'EOHandPaintedPixel-Regular','version':'Version 2.101','copyright':'Custom generated G3 lettering for Endless Apple. Punctuation adapted from Carter One under SIL OFL 1.1.'})
fb.setupOS2(sTypoAscender=896,sTypoDescender=-256,usWinAscent=896,usWinDescent=256,sxHeight=496,sCapHeight=768)
fb.setupPost();fb.setupMaxp()
letters=' '.join(f'uni{ord(c):04X}' for c in 'abcdefghijklmnopqrstuvwxyz')
features='feature rlig {\n'+'\n'.join(word_rules)+'\n} rlig;\nfeature calt {\n'
first=' '.join(f'uni{ord(c):04X}.alt' for c in 'aceonrst')
second=' '.join(f'uni{ord(c):04X}.alt2' for c in 'aceonrst')
for c in 'aceonrst':
 n=f'uni{ord(c):04X}'
 features+=f"sub [{first}] {n}' by {n}.alt2;\nsub [{second}] {n}' by {n};\nsub [{letters}] {n}' by {n}.alt;\n"
features+="sub uni0043' uni0072 by uni0043.alt;\nsub uni0043' uni0068 by uni0043.alt2;\n} calt;"
# Italic bounding boxes include empty space under overhanging capitals. Correct
# only visibly loose pairs, using overlapping contour rows instead of tracking.
# Keep whole-word paint, spaces, advances and contextual alternates unchanged.
letter_names=[name for name in contours if name.startswith('uni') and
              chr(int(name[3:7],16)).isascii() and chr(int(name[3:7],16)).isalpha()]
row_edges={}
for name in letter_names:
 mask,base=contours[name];rows={}
 for y in range(mask.height):
  xs=[x for x in range(mask.width) if mask.getpixel((x,y))]
  if xs:rows[base-y]=(min(xs),max(xs))
 row_edges[name]=rows
kerning=[]
for left in letter_names:
 for right in letter_names:
  a=row_edges[left];b=row_edges[right];overlap=a.keys() & b.keys()
  if len(overlap)<8:continue
  advance=metrics[left][0]//UNIT
  gap=min(advance+b[y][0]-a[y][1]-1 for y in overlap)
  if gap>6:
   adjustment=-min(16,gap-5)*UNIT
   kerning.append(f'pos {left} {right} {adjustment};')
features+='\nfeature kern {\n'+'\n'.join(kerning)+'\n} kern;\n'
addOpenTypeFeaturesFromString(fb.font,features)
fb.font.recalcTimestamp=False;fb.font['head'].created=fb.font['head'].modified=3813696000
output=ASSETS.parent/'EOHandPaintedPixel.ttf';fb.save(output)
compiled=TTFont(output);assert all(i in compiled.getBestCmap() for i in range(32,127))
assert all(metrics[n][0]>0 for n in order)
for c in 'aceonrstC':
 n=f'uni{ord(c):04X}'
 assert metrics[n]==metrics[n+'.alt']==metrics[n+'.alt2']
print(f'Compiled G3: {len(cmap)} characters / {len(order)} glyphs: {output}')
proof=Image.new('RGB',(1500,1000),(39,32,23));draw=ImageDraw.Draw(proof);font=ImageFont.truetype(str(output),48)
for i,text in enumerate(['Login   Delete   View Credits','Create Account   Paperdoll   Loadouts','Connect   Forgot Password   Create Character','Collect all   List item   Cancel   Refresh world','Equipment   Invite to party   Trade   More','ABCDEFGHIJKLMNOPQRSTUVWXYZ','abcdefghijklmnopqrstuvwxyz','0123456789   !? / + -','L l ll   Login   Collect all']):
 draw.text((24,20+i*105),text,font=font,fill=(222,196,144),stroke_width=1,stroke_fill=(55,32,8))
proof.save('/tmp/g3-font-proof.png')
