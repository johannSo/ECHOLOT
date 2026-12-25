"""light map post, texture encoding, binary buffers for pack.mjs. usage: export.py <work>"""
import sys,json,numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter
W=sys.argv[1]; d=np.load(W+'/mesh.npz'); a=np.load(W+'/lm.npy'); H,WW=a.shape[:2]
m=(a.sum(2)>0).astype(np.float32)
# noise: masked joint bilateral filter (all three channels steer the weight), radius 3; keeps contact shadows
a=np.minimum(a,[1.2,1.6,1.6]); g_=np.sqrt(a+1e-4); acc=np.zeros_like(a); ws=np.zeros(m.shape,np.float32)
from scipy.ndimage import median_filter
gm=np.dstack([median_filter(g_[...,k],3) for k in range(3)])
for dy in range(-4,5):
    for dx in range(-4,5):
        if dx*dx+dy*dy>18: continue
        r=lambda x:np.roll(x,(dy,dx),(0,1)); w=np.exp(-(dx*dx+dy*dy)/9.)*np.exp(-((r(gm)-gm)**2).sum(2)/(2*.085**2))*r(m); acc+=r(a)*w[...,None]; ws+=w
v=acc/np.maximum(ws,1e-6)[...,None]
S=np.array([1.,1.1,1.0]); q=np.sqrt(np.clip(v/S,0,1)); Image.fromarray((q*255).astype(np.uint8)).save(W+'/light.webp',quality=97,method=6,exact=True)
def wp(n,o,q,size=None,**k):
    im=Image.open(f'{W}/{n}.png'); im=im.resize((size,size),Image.LANCZOS) if size else im; im.save(f'{W}/{o}.webp',quality=q,method=6,exact=True,**k)
wp('panel_base','panel_base',94); wp('panel_orm','panel_orm',90); wp('panel_normal','panel_normal',88)
wp('paint_base','paint_base',90); wp('paint_orm','paint_orm',74,1024); wp('paint_normal','paint_normal',80,1024)
for n in ('quilt','canvas','blanket'): wp(n+'_base',n+'_base',84); wp(n+'_normal',n+'_normal',86); wp(n+'_orm',n+'_orm',78,512)
wp('glass_base','glass_base',84,None,lossless=False)
V,tri,uv0,uv1,N,mat,node,col,piv=[d[k] for k in ('V','tri','uv0','uv1','N','mat','node','col','pivots')]; mat=mat.astype(str);node=node.astype(str); node=node.astype('U24'); node[(node=='static')&(mat=='atlas')&d['small']&~d['host']]='cabin_detail'  # small hardware: separate node, casts no shadow
P={'throttle':piv[0],'stick':piv[1],'plumb':piv[2]}; buf=bytearray(); prims=[]
def put(x): 
    o=len(buf); buf.extend(x.tobytes()); return [o,x.size]
for n in sorted(set(node)):
    for mt in sorted(set(mat[node==n])):
        s=np.flatnonzero((node==n)&(mat==mt)); p=V[tri[s]].reshape(-1,3); nn=N[s].reshape(-1,3); u0=uv0[s].reshape(-1,2).copy(); u1=uv1[s].reshape(-1,2); c=np.repeat(col[s],3,0); at=mt=='atlas' or mt.startswith('btn'); u0=u0/4096 if at else u0; o=P.get(n,np.zeros(3)); p=p-o
        if mt in ('paint','quilt','blanket','canvas','glass') :  # keep tile uvs near zero for quantisation: shift per primitive by whole tiles
            u0-=np.floor(u0.min(0))
        if mt=='screen': p0=p.reshape(-1,3); 
        usec=mt in ('paint','canvas','blanket','quilt'); K=np.hstack([np.round(p/2e-5),np.round(nn*400),np.round(u0*2e4),np.round(u1*2e4),np.round(c*255) if usec else np.zeros((len(p),3))]).astype(np.int64); _,ix,iv=np.unique(K,axis=0,return_index=True,return_inverse=True)
        prims.append(dict(node=n,mat=mt,pos=put(p[ix].astype(np.float32)),nrm=put(nn[ix].astype(np.float32)),uv0=put(u0[ix].astype(np.float32)),uv1=put(u1[ix].astype(np.float32)),col=put(c[ix].astype(np.float32)) if usec else None,idx=put(iv.reshape(-1).astype(np.uint32)),t=[float(x) for x in o],tris=len(s)))
open(W+'/geo.bin','wb').write(buf); json.dump(prims,open(W+'/geo.json','w')); print('tris',len(tri),'prims',len(prims),'verts',sum(p['pos'][1]//3 for p in prims))
