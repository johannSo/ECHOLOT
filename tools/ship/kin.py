"""Kinematics of all moving parts. Joints are modelled with gear extended, doors closed, ladder deployed, hatch closed.
pose(gear,hatch,caps in 0..1) -> {joint: 4x4 matrix that maps modelled (bind) coordinates to posed coordinates}; pivots in PIV."""
import numpy as np
from hull import *
T_GEAR,T_HATCH,T_CAPS=4.0,5.0,2.5
def rot(a,ang):
    a=np.asarray(a,float); a=a/np.linalg.norm(a); c,s=np.cos(ang),np.sin(ang); x,y,z=a
    K=np.array([[0,-z,y],[z,0,-x],[-y,x,0]]); return np.eye(3)*c+s*K+(1-c)*np.outer(a,a)
def about(p,R,t=(0,0,0)):
    M=np.eye(4); M[:3,:3]=R; M[:3,3]=p-R@p+np.asarray(t); return M
def ramp(t,a,b):
    x=np.clip((t-a)/(b-a),0,1); return x*x*x*(x*(6*x-15)+10)
def r_between(a,b):
    a=a/np.linalg.norm(a); b=b/np.linalg.norm(b); ax=np.cross(a,b); s=np.linalg.norm(ax)
    return np.eye(3) if s<1e-9 else rot(ax/s,np.arctan2(s,a@b))
PIV={}
for L in LEGS:
    i=L['i']; m=np.array([L['side'],1,1.])
    L['d']=(L['A']-L['H'])/np.linalg.norm(L['A']-L['H']); L['len']=np.linalg.norm(L['A']-L['H'])
    ds=L['S']-L['H']; L['len_s']=np.linalg.norm(ds); ds/=L['len_s']
    ax=np.cross(ds,L['d']); L['ax']=ax/np.linalg.norm(ax); L['ang']=np.arctan2(np.linalg.norm(ax),ds@L['d'])   # stowed -> extended
    L['stroke']=L['len']-L['len_s']
    sgn=1 if L['fa']=='f' else -1
    L['P']=L['H']+L['d']*L['len']*.40+np.array([-.10*L['side'],0,.09*sgn])               # actuator attach
    b=L['bay']
    L['C']=np.array([(b[0]+.12)*L['side'],-0.80,(b[3]-.62) if L['fa']=='f' else (b[2]+.62)])     # actuator anchor
    zc=(b[2]+b[3])/2
    L['door_piv']=np.array([L['side']*b[0],y_at(zc,b[0],False)+.012,zc])
    PIV[f'gear{i}_door']=L['door_piv']; PIV[f'gear{i}_leg']=L['H']; PIV[f'gear{i}_oleo']=L['A']; PIV[f'gear{i}_foot']=L['A']
    for k in range(3): PIV[f'gear{i}_act{k}']=L['C'] if k==0 else (L['C']+L['P'])/2 if k==1 else L['P']
_b=surf('up',u_from_y(HATCH['z0'],HATCH['y0'],-1),HATCH['z0']); _t=surf('up',u_from_y(HATCH['z0'],HATCH['y1'],-1),HATCH['z0'])
HA=(_t-_b)/np.linalg.norm(_t-_b); HOUT=np.cross(HA,[0,0,1.]); HOUT*=np.sign(-HOUT[0])
PIV['hatch_door']=(_b+_t)/2+HOUT*.045
LK=np.array([-2.48,-0.34,-3.26]); LT=np.array([-2.80,-0.36,-3.26]); LB=np.array([-3.34,-2.95,-3.26])   # pivot, top, bottom
LD=(LB-LT)/np.linalg.norm(LB-LT); LN=np.array([LD[1],-LD[0],0]); LN*=np.sign(LN[0])   # normal pointing to the hull
LM=(LT+LB)/2+LN*.035
PIV['ladder_a']=LK; PIV['ladder_b']=LM
for s,n in ((-1,'L'),(1,'R')): PIV['capsule_door_'+n]=np.array([s*CAPS[1],y_at(3.9,CAPS[1],False)+.012,(CAPS[2]+CAPS[3])/2])

def pose(gear=1.,hatch=0.,caps=0.):
    M={}
    for L in LEGS:
        i=L['i']; s=L['side']
        M[f'gear{i}_door']=about(L['door_piv'],rot([0,0,1],-s*np.radians(97)*ramp(gear,0,.30)))
        k=1-ramp(gear,.16,.80)
        R=rot(L['ax'],-L['ang']*k); leg=about(L['H'],R); M[f'gear{i}_leg']=leg
        o=-(1-ramp(gear,.70,.97))*L['stroke']
        T=np.eye(4); T[:3,3]=L['d']*o; ol=leg@T; M[f'gear{i}_oleo']=ol
        a=(ol@np.r_[L['A'],1])[:3]; F=np.eye(4); F[:3,3]=a-L['A']; M[f'gear{i}_foot']=F
        p=(leg@np.r_[L['P'],1])[:3]; C=L['C']; R=r_between(L['P']-C,p-C)
        M[f'gear{i}_act0']=about(C,R)
        A2=np.eye(4); A2[:3,:3]=R; A2[:3,3]=p-R@L['P']; M[f'gear{i}_act2']=A2
        A1=np.eye(4); A1[:3,:3]=R; mid=(C+L['P'])/2; A1[:3,3]=(C+p)/2-R@mid; M[f'gear{i}_act1']=A1
    pop=ramp(hatch,0,.12)*.05
    M['hatch_door']=about(PIV['hatch_door'],rot(HA,-np.radians(128)*ramp(hatch,.06,.48)),HOUT*pop)
    # ladder: extended direction LD, stowed direction inside the airlock
    ds=np.array([.42,.907,0]); a0=np.arctan2(LD[1],LD[0])%(2*np.pi); a1=np.arctan2(ds[1],ds[0])
    st=1-ramp(hatch,.42,.78); la=about(LK,rot([0,0,1],(a1-a0)*st)); M['ladder_a']=la
    fo=1-ramp(hatch,.66,1.0); M['ladder_b']=la@about(LM,rot([0,0,1],np.radians(-178)*fo))
    for s,n in ((-1,'L'),(1,'R')):
        M['capsule_door_'+n]=about(PIV['capsule_door_'+n],rot([0,0,1],s*np.radians(100)*ramp(caps,0,1)))
    return M
