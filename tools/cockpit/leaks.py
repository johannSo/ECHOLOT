"""Ray test from the pilot's eye: directions that leave the cabin elsewhere than through a pane (back faces count as open, like in the game).
usage: leaks.py <work> [step-deg] [ex ey ez]"""
import sys,numpy as np,bpy
from mathutils.bvhtree import BVHTree
from mathutils import Vector
from scipy.ndimage import label
W=sys.argv[1]; st=float(sys.argv[2]) if len(sys.argv)>2 else .4; E=Vector([float(x) for x in sys.argv[3:6]] or (0,0,0)); d=np.load(W+'/mesh.npz'); V,tri,mat=d['V'],d['tri'],d['mat'].astype(str)
nr=np.cross(V[tri][:,1]-V[tri][:,0],V[tri][:,2]-V[tri][:,0]); bv=BVHTree.FromPolygons([tuple(p) for p in V],[list(map(int,t)) for t in tri]); ya=np.arange(-155,155,st); pa=np.arange(-69,69,st); L=np.zeros((len(pa),len(ya)),bool)
for i,p in enumerate(np.radians(pa)):
    for j,y in enumerate(np.radians(ya)):
        D=Vector((-np.sin(y)*np.cos(p),np.sin(p),-np.cos(y)*np.cos(p))); o=E.copy(); leak=True
        for _ in range(24):
            h=bv.ray_cast(o,D)
            if h[2] is None: break
            k=h[2]
            if mat[k]=='glass' or nr[k]@np.array(D)<0: leak=False; break
            o=h[0]+D*1e-5
        L[i,j]=leak
lb,n=label(L,np.ones((3,3))); print('leaks',n,'%.3f %% of view'%(100*L.mean()))
s=np.bincount(lb.ravel()); 
for k in np.argsort(-s[1:])[:25]+1: a,b=np.where(lb==k); print('yaw %.1f..%.1f pitch %.1f..%.1f  %d rays'%(ya[b.min()],ya[b.max()],pa[a.min()],pa[a.max()],s[k]))
