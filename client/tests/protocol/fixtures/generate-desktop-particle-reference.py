"""Literal 6f6884 / 5c023c byte-record reference; output contains hashes, not artwork."""
import hashlib,json
from pathlib import Path
class Rand:
 def __init__(self,seed):self.state=seed
 def next(self):
  self.state=(self.state*0x15a00004e35+1)&0xffffffffffffffff
  return (self.state>>32)&0x7fffffff

def initialize(kind,size,seed):
 r=Rand(seed);s=bytearray(58);s[5]=max(1,size);r.next()
 if kind in (14,19,20):
  ranges=((10,15),(10,1),(7,0),(10,10),(10,10),(10,10),(7,23),(10,10),(10,15),(9,20)) if size<50 else ((20,10),(15,1),(11,0),(15,16),(10,15),(15,16),(11,29),(15,16),(20,10),(9,32))
  for i,(span,offset) in enumerate(ranges):s[15+i]=r.next()%span+offset
  for i in range(5):
   s[35+2*i]=r.next()%4;s[36+2*i]=r.next()%4;s[25+2*i]=r.next()%2;s[26+2*i]=r.next()%2
 if kind==21:
  ranges=((20,10),(8,3),(11,0),(8,11),(10,15),(8,11),(11,29),(8,11),(20,10),(8,21))
  for i,(span,offset) in enumerate(ranges):s[15+i]=r.next()%span+offset
  for i in range(10):s[35+i]=r.next()%8
 return s

def frame(kind,s,n,r,alternate):
 a=bytearray((i*13+7)%256 for i in range(n*n))
 def put(x,y,value):
  if 0<=x<n and 0<=y<n:a[y*n+x]=value&255
 def get(x,y):return a[y*n+x] if 0<=x<n and 0<=y<n else 0
 if kind in (14,19,21):
  for i in range(5):
   if not s[35+i]:s[35+i]=(r.next()%5)*4+8 if kind==14 else r.next()%10+20 if kind==19 else (r.next()%3)*4+8
   s[35+i]=(s[35+i]-1)&255
 if kind==20:
  for axis in range(2):
   if not s[47+axis]:
    for i in range(4):s[25+2*i+axis]=r.next()%2
    s[47+axis]=(r.next()%2)*4+4
   s[47+axis]-=1
 for i in range(5):
  c=s[35+i];offset=n//2-20
  if kind in (14,19) and c<11:
   x=(s[15+2*i]+offset)&255;y=(s[16+2*i]+offset)&255;v=abs(5-c)
   if kind==14:put(x,y,v*35)
   else:
    for dx in range(-2,3):
     for dy in range(-2,3):put(x+dx,y+dy,v*5)
    put(x,y,v*25);put(x-2,y,v*10);put(x-1,y,v*20);put(x+1,y,v*20);put(x+2,y,v*10);put(x,y-1,v*20);put(x,y+1,v*20)
  if kind==20:
   x=(s[15+2*i]+offset)&255;y=(s[16+2*i]+offset)&255
   px=(s[35+2*i]+s[47])&3;py=(s[36+2*i]+s[48])&3
   if px==1:x=(x-s[25+2*i])&255
   if px==2:x=(x+s[25+2*i])&255
   if py==1:y=(y-s[26+2*i])&255
   if py==2:y=(y+s[26+2*i])&255
   put(x,y,160)
   if r.next()%3:put(x-1,y,120);put(x+1,y,120);put(x,y-1,120)
  if kind==21 and c<9:
   x=s[15+2*i];y=(s[16+2*i]+8-c)&255;v=get(x,y-1)
   put(x,y-2,min(250,v*2));put(x,y-1,min(250,v*4))
   if alternate:put(x,y,200)
 return a

seed=0x1234567800000007;vectors=[]
for kind in (14,19,20,21):
 for size in (10,55):
  s=initialize(kind,size,seed);n=min(220,size*10 if size<=10 else (size*150-1500)//40+100)
  for tick in range(32):
   a=frame(kind,s,n,Rand(((tick+1)<<32)|17),tick%2==0)
   if tick in (0,1,2,5,9,15,23,31):vectors.append(dict(kind=kind,size=size,frame=tick,sha256=hashlib.sha256(a).hexdigest()))
Path(__file__).with_name('desktop-particle-reference.json').write_text(json.dumps(vectors,indent=2)+'\n')
print(f'{len(vectors)} independent native-state mask hashes generated.')
