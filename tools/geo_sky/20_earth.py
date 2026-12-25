"""usage: 20_earth.py <scratch> <project>"""
import sys, gzip, numpy as np, cv2, tifffile, os
from common import *
from PIL import Image
Image.MAX_IMAGE_PIXELS=None
S,P=sys.argv[1:3]; O=P+'/public/assets/bodies/earth/'; os.makedirs(O,exist_ok=True)
rd=lambda f: cv2.imread(S+'/dl/'+f, cv2.IMREAD_UNCHANGED)
W,H=8192,4096
base=area(rd('bmng03.jpg'),W,H)[...,::-1]; bath=area(rd('bmngtb03.jpg'),W,H)[...,::-1]; wm8=rd('gibs_wm.png')[...,3]
d8=np.zeros((H,W,3),'u1'); water=np.zeros((H//2,W//2),'f4'); ST,PD=512,24
for y in range(0,H,ST):
    a,b=max(0,y-PD),min(H,y+ST+PD); lb=lin(base[a:b].astype('f4')/255); lt=lin(bath[a:b].astype('f4')/255); wm=wm8[a:b].astype('f4')/255; w3=wm[...,None]
    # ocean: water leaving colour; shallow banks stay visible (soft), deep sea relief does not
    lt=np.where(w3>.5,cv2.GaussianBlur(lt.astype('f4'),(0,0),4),lt); sh=np.clip((lt.sum(-1)-.16)/.35,0,1)[...,None]; sh=sh*sh*(3-2*sh)
    deep=np.array([.0045,.0165,.045],'f4'); white=np.clip((lb.min(-1)-.12)/.2,0,1)[...,None]
    oc=(deep*(1-sh)+(.45*lb+.6*lt)*sh)*(1-white)+lb*white
    day=lb*(1-w3)+oc*w3; g=day@np.array([.2126,.7152,.0722],'f4'); day=np.clip(g[...,None]+(day-g[...,None])*1.06,0,1)
    k=slice(y-a,y-a+ST); d8[y:y+ST]=to8(srgb(day)[k].astype('f4'),y); ice=np.clip((lb.min(-1)-.25)/.2,0,1); water[y//2:(y+ST)//2]=area(np.clip(wm*(1-ice),0,1)[k].astype('f4'),W//2,ST//2)
del base,bath
webp(O+'water.webp',to8(water),80); np.save(S+'/out/earth_day.npy',d8)
n=rd('gibs_night.png')[...,:3][...,::-1]; nl=np.zeros((H//2,W//2,3),'f4')
for y in range(0,H,ST):
    q=n[y:y+ST].astype('f4'); l=np.clip((q[...,0]-.66*q[...,2]-4)/(.34*255-4),0,1)**1.15
    tint=np.clip(q/np.maximum(q.max(-1,keepdims=True),1),0,1)*np.array([1,.9,.72],'f4'); nl[y//2:(y+ST)//2]=area((l[...,None]*lin(tint)).astype('f4'),W//2,ST//2)
del n; nl/=np.percentile(nl.max(-1),99.95); webp(O+'night.webp',to8((srgb(np.clip(nl,0,1))*(nl.max(-1,keepdims=True)>.0008)).astype('f4')),84)
c=rd('sss_8k_earth_clouds.jpg'); c=(c[...,0] if c.ndim==3 else c).astype('f4')/255
c=c*np.clip((cv2.GaussianBlur(c,(0,0),3)-.05)/.17,0,1)**.8; c=np.clip((c-.07)/.88,0,1); c8=to8(c); del c   # drop swath veils / isolated bright-ground pixels
z=area(tifffile.imread(S+'/dl/etopo.tif').astype('f4'),2048,1024)
open(O+'height_i16_2048x1024.bin.gz','wb').write(gzip.compress(np.round(z).astype('<i2').tobytes(),9)); print('height',z.min(),z.max(),os.path.getsize(O+'height_i16_2048x1024.bin.gz')//1024,'KB')
ds=lin(area(d8,4096,2048).astype('f4')/255); cs=area(c8,4096,2048).astype('f4')[...,None]/255; m=(srgb(np.clip(ds*(1-cs*.92)+cs*.85,0,1))*255).astype('u1')
show(S+'/look/earth.jpg',np.hstack([globe(m,lon0=20,lat0=20),globe((srgb(np.clip(nl*2,0,1))*255),lon0=10,lat0=40,sun=(0,0,1))])); show(S+'/look/earth_crop.jpg',np.hstack([d8[1000:1600,4000:4900],cv2.cvtColor(c8[1000:1600,4000:4900],cv2.COLOR_GRAY2RGB)]))
ktx2(S,O+'day.ktx2',d8,q=200); ktx2(S,O+'clouds.ktx2',c8,srgb=False,q=170)
