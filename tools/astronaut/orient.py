"""sanity: closed parts must have outward normals (signed volume / facing tests)"""
import pickle; from common import *; from geo import *
import build
D=pickle.load(open(WORK+'/build.pkl','rb'))
for g in D:
    m,N=D[g]['mesh'][0]; P=m['V'][m['F']]; n=np.cross(P[:,2]-P[:,0],P[:,3]-P[:,1]); c=P.mean(1)
    for k,p in enumerate(D[g]['parts']):
        s=m['PID']==k; cc=c[s].mean(0); f=((c[s]-cc)*n[s]).sum()/ (np.abs((c[s]-cc)*n[s]).sum()+1e-12); print(g,p.part,p.data.get('name',''),cc.round(2),round(float(f),2)) if f<0 else 0
