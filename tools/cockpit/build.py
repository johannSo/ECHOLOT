"""Builds the cockpit: geometry, atlases, light-map UVs. usage: build.py <work> [nouv]"""
import sys,os,time; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
import numpy as np, bpy
from mathutils.bvhtree import BVHTree
from mathutils import Vector
W=sys.argv[1]; t0=time.time()
from atlas import *
swatches()
from room import *
import room
MP=main_panel(); CS=[console(s) for s in (-1,1)]; overhead(); print('panels %.0fs  atlas %.2f'%(time.time()-t0,AT.use()),len(g.f)); 
canopy(); patches(); glareshield(); horcher(); walls(); stowage(); seat((0,0,0)); 
with g.at((0,0,0)): seat((.74,.02,.92),False)
g.cushion((.74,-.67,.80),(.36,.26,.30),.05,'canvas',(5,5,5),puff=.02,col='#c8c5bb')
for dx in (-.09,.09): 
    ps=[(-.785,.945),(-.66,.982),(-.535,.935),(-.506,.80),(-.535,.665),(-.66,.618),(-.785,.655)]; pp=[A(.74+dx,a,b) for a,b in ps]; g.ribbon(pp,[A(0,a+.67,b-.80) for a,b in ps],.030,'canvas',col='#a8481e')
c=Canvas(.17,.055,bg=(232,228,214),rough=.8); c.text(0,.008,'ERSATZANZUG',.022,'CB',col=(26,28,30),leg=0); c.text(0,-.014,'MIKA ARNDT',.013,'M',col=(60,60,60),leg=0); c.done(); decal(c,(.74,-.6,.6295),rot(A(0,1,0),np.pi),.001)
pilot_extras(); throttle(); stick(); pedals(); PLB=plumb(); cables(); lamps_aft(); K=keepsakes(); place_keepsake(K,CS[1][1])
save(W); print('atlas saved %.0fs'%(time.time()-t0))
# ------------------------------------------------------------------ arrays
V=np.array(g.v); nF=len(g.f); print('faces',nF,'verts',len(V))
tri=[];tc=[];tf=[]          # vertex index, uv, face id
for i,q in enumerate(g.f):
    for k in range(1,len(q)-1): tri.append((q[0],q[k],q[k+1])); tc.append((g.uv[i][0],g.uv[i][k],g.uv[i][k+1])); tf.append(i)
tri=np.array(tri);tc=np.array(tc,float);tf=np.array(tf); fn=np.cross(V[tri[:,1]]-V[tri[:,0]],V[tri[:,2]]-V[tri[:,0]]); ar=np.linalg.norm(fn,axis=1); ok=ar>1e-13; tri,tc,tf,fn,ar=tri[ok],tc[ok],tf[ok],fn[ok],ar[ok]; un=fn/ar[:,None]
# area weighted normals, 52 deg
vt=tri.ravel(); cf=np.repeat(np.arange(len(tri)),3); o=np.argsort(vt,kind='stable'); sv=vt[o]; st=np.r_[0,np.flatnonzero(np.diff(sv))+1,len(sv)]; N=np.zeros((len(vt),3)); cs=np.cos(np.radians(52))
for a,b in zip(st[:-1],st[1:]): c_=o[a:b]; u=un[cf[c_]]; w=(u@u.T>cs)*ar[cf[c_]][None]; N[c_]=w@u
N/=np.maximum(np.linalg.norm(N,axis=1,keepdims=True),1e-12)
mat=np.array(g.mat);node=np.array(g.node);host=np.array(g.host);part=np.array(g.part);col=np.array(g.col)
# ------------------------------------------------------------------ light-map UVs
hf=np.flatnonzero(host[tf]); print('host tris',len(hf),'of',len(tri),'%.0fs'%(time.time()-t0)); 
g2b=lambda p:np.stack([p[...,0],-p[...,2],p[...,1]],-1)
hv,inv=np.unique(tri[hf],return_inverse=True); inv=inv.reshape(-1,3)
# charts and packing with xatlas; texel density is steered by scaling the three groups before charting
import xatlas
hz=V[tri[hf]].mean(1)[:,2]; dens=np.where(mat[tf[hf]]=='atlas',1.6,np.where(hz>.5,.62,1.)); XA=xatlas.Atlas(); grp=[]
for d_ in np.unique(dens):
    k=np.flatnonzero(dens==d_); iv_,ix_=np.unique(tri[hf[k]],return_inverse=True); XA.add_mesh((V[iv_]*d_).astype(np.float32),ix_.reshape(-1,3).astype(np.uint32)); grp.append(k)
co=xatlas.ChartOptions(); co.max_cost=3.; po=xatlas.PackOptions(); po.resolution=1024; po.padding=3; po.bilinear=True; po.rotate_charts=True; po.create_image=False
XA.generate(chart_options=co,pack_options=po); print('xatlas',XA.width,XA.height,'charts',XA.chart_count,'atlases',XA.atlas_count,'%.0fs'%(time.time()-t0)); u=np.zeros((len(hf),3,2)); sq=max(XA.width,XA.height)
for m_,k in enumerate(grp): _,ix_,uv_=XA[m_]; u[k]=uv_[ix_.reshape(-1,3)]*[XA.width/sq,XA.height/sq]
a3=np.linalg.norm(np.cross(V[tri[hf]][:,1]-V[tri[hf]][:,0],V[tri[hf]][:,2]-V[tri[hf]][:,0]),axis=1)/2; e1=u[:,1]-u[:,0];e2=u[:,2]-u[:,0]; print('lm coverage %.2f  area %.1f m2'%(abs(e1[:,0]*e2[:,1]-e1[:,1]*e2[:,0]).sum()/2,a3.sum()))
uv1=np.zeros((len(tri),3,2)); uv1[hf]=u; UD=np.percentile(np.linalg.norm(u[:,1]-u[:,0],axis=1)/np.maximum(np.linalg.norm(V[tri[hf]][:,1]-V[tri[hf]][:,0],axis=1),1e-6),95); print('uv/m',UD)
bv=BVHTree.FromPolygons([tuple(p) for p in V[hv]],[list(map(int,t)) for t in inv]); HP=V[tri[hf]]
def look(p):
    q,n_,i,d=bv.find_nearest(Vector(p)); q=np.array(q); a,b,c=HP[i]; v0=b-a;v1=c-a;v2=q-a; d00=v0@v0;d01=v0@v1;d11=v1@v1;d20=v2@v0;d21=v2@v1; de=d00*d11-d01*d01; y=(d11*d20-d01*d21)/de if abs(de)>1e-18 else 0; z=(d00*d21-d01*d20)/de if abs(de)>1e-18 else 0; return u[i][0]*(1-y-z)+u[i][1]*y+u[i][2]*z
nh=np.flatnonzero(~host[tf]); pr=part[tf[nh]]; order=np.argsort(pr,kind='stable'); nh=nh[order]; pr=pr[order]; cut=np.r_[0,np.flatnonzero(np.diff(pr))+1,len(pr)]; small=np.zeros(len(tri),bool)
for a,b in zip(cut[:-1],cut[1:]):
    t=nh[a:b]; P_=V[tri[t]].reshape(-1,3); lo,hi=P_.min(0),P_.max(0); small[t]=np.linalg.norm(hi-lo)<.16 or max(bv.find_nearest(Vector(p))[3] for p in P_[::max(1,len(P_)//24)])<.032
    if np.linalg.norm(hi-lo)<.07: uv1[t]=look((lo+hi)/2); small[t]=True
    else:
        k,iv=np.unique(tri[t],return_inverse=True); r=np.array([look(V[i]) for i in k]); uv1[t]=r[iv].reshape(-1,3,2)
        # vertices that fell on different charts would smear across the map: such faces use one texel
        for q_ in t:
            p_=V[tri[q_]]; e3=max(np.linalg.norm(p_[1]-p_[0]),np.linalg.norm(p_[2]-p_[0]),1e-4); w_=uv1[q_]; eu=max(np.linalg.norm(w_[1]-w_[0]),np.linalg.norm(w_[2]-w_[0]))
            if eu>e3*UD*1.6: uv1[q_]=look(p_.mean(0))
np.savez(W+'/mesh.npz',V=V,tri=tri,uv0=tc,uv1=uv1,N=N.reshape(-1,3,3),mat=mat[tf],node=node[tf],col=col[tf],host=host[tf],small=small,pivots=np.array([room.PIV_['throttle'],room.PIV_['stick'],PLB]))
import collections; print(collections.Counter(zip(node[tf],mat[tf])).most_common()); print('done %.0fs'%(time.time()-t0))
