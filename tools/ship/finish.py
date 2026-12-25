"""png -> webp textures for the glb. usage: finish.py <work> [lod]"""
import sys,numpy as np,os
from PIL import Image
W=sys.argv[1]; F=lambda n:np.load(f'{W}/mech_{n}.npy').astype(np.float32)
srgb=lambda x: np.where(x<=.0031308,x*12.92,1.055*np.clip(x,1e-6,1)**(1/2.4)-.055)
I=lambda a:Image.fromarray((np.clip(a,0,1)*255+.5).astype(np.uint8))
if not os.environ.get('SKIPMECH'):
    ao=np.clip(F('ao')[...,0],0,1); base=F('base'); n=base.shape[0]; out=np.empty(base.shape,np.uint8); ai=Image.fromarray(ao); B=512
    # fine paint grain / scratches, added at full resolution
    g=np.random.default_rng(7).normal(size=(n//2,n//2)).astype(np.float32)
    for y in range(0,n,B):
        q=ao.shape[0]/n; a=np.asarray(ai.resize((n,B),Image.BICUBIC,box=(0,y*q,ao.shape[1],(y+B)*q))); k=np.repeat(np.repeat(g[y//2:(y+B)//2],2,0),2,1); out[y:y+B]=np.clip(srgb(np.clip(base[y:y+B]*(.72+.28*a[...,None])*(1+.035*k[...,None]),0,1))*255+.5,0,255)
    Image.fromarray(out).save(W+'/mech_base.png',compress_level=1); del base,out
    nn=np.load(f'{W}/mech_normal.npy',mmap_mode='r'); out=np.empty(nn.shape,np.uint8); B=min(512,nn.shape[0])
    for y in range(0,nn.shape[0],B):
        v=np.array(nn[y:y+B]).astype(np.float32)*2-1; v[...,1]*=-1; bad=np.linalg.norm(v,axis=-1)<.3; v[bad]=(0,0,1); v/=np.linalg.norm(v,axis=-1,keepdims=True); out[y:y+B]=np.clip((v*.5+.5)*255+.5,0,255)
    Image.fromarray(out).save(W+'/mech_normal.png',compress_level=1)
    rm=F('rm'); ao=np.asarray(ai.resize(rm.shape[1::-1],Image.BICUBIC)); I(np.stack([ao,np.clip(rm[...,0],.06,1),rm[...,1]],-1)).save(W+'/mech_orm.png',compress_level=1)
Q={'hull_base':(4096,88),'hull_normal':(4096,90),'hull_orm':(2048,84),'mech_base':(4096,82),'mech_normal':(4096,84),'mech_orm':(2048,78)}
for k,(s,q) in Q.items():
    im=Image.open(f'{W}/{k}.png').convert('RGB'); 
    if im.width>s: im=im.resize((s,s),Image.LANCZOS)
    im.save(f'{W}/{k}.webp',quality=q,method=int(os.environ.get('WM',5))); lo=im.resize((1024,1024) if k!='hull_orm' and k!='mech_orm' else (512,512),Image.LANCZOS); lo.save(f'{W}/{k}_lod.webp',quality=78,method=int(os.environ.get('WM',5)))
    print(k,im.width,os.path.getsize(f'{W}/{k}.webp')//1024,'KB lod',os.path.getsize(f'{W}/{k}_lod.webp')//1024)
p=np.zeros((4,16,3),np.uint8); 
for i,c in enumerate([(255,24,10),(18,255,60),(255,246,232),(0,0,0)]): p[:,i*4:i*4+4]=c
Image.fromarray(p).save(W+'/pal_nav.webp',lossless=True)
# cockpit screens + cabin lamp seen from outside: warm left half, instrument page right half
from PIL import ImageDraw
im=Image.new('RGB',(16,4),(255,214,160)); im.paste((38,70,78),(8,0,16,4)); im.save(W+'/pal_int.webp',lossless=True)
