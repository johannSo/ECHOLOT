"""Cabin: canopy frames, glareshield, walls, seats, controllers, hatch, stowage, personal items."""
import json,os
from panels import *
from mathutils.geometry import tessellate_polygon
from mathutils import Vector
C=json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)),'../ship/canopy.json')))
BEI='#b9b4a3'; BEID='#a29d8d'; EDGE='#d2cec2'; BLK='#2a2b2c'; BLKE='#4c4d4d'; GRY='#8b8f90'; FL='#6c7072'; NAVY='#20304f'
up=A(0,1,0)
P=[dict(n=nrm(p['normal_out']),c=[A(*q) for q in p['corners']],name=p['name']) for p in C['panes']]
for p in P: p['d']=p['n']@p['c'][0]+.03           # outer hull plane
def X(*pl): return np.linalg.solve(np.array([a for a,_ in pl]),np.array([b for _,b in pl]))
INN=[(p['n'],p['d']-.09) for p in P]; SY=-.435; SILL=(up,SY); ROOF=INN[5]; ZA=.34; AFT=(A(0,0,1),ZA)
F=INN[:5]; ed=[AFT,*F,AFT]
Sl=[X(ed[i],ed[i+1],SILL) for i in range(6)]; Hd=[X(ed[i],ed[i+1],ROOF) for i in range(6)]
def tri_with_hole(outer,hole,n,mat,col,host=True):
    T=tessellate_polygon([[Vector(p) for p in outer],[Vector(p) for p in hole]]); V=list(outer)+list(hole); f=[]
    for t in T:
        a,b,c=[V[i] for i in t]; w=np.cross(b-a,c-a)
        if np.linalg.norm(w)<1e-10: continue
        f.append(list(t) if w@n<0 else list(t)[::-1])           # facing inwards (-n)
    g.add(V,f,mat,col=col,host=host)
def window(i,outer):
    p=P[i]; n=p['n']; c=p['c']
    if np.cross(c[1]-c[0],c[2]-c[1])@n<0: c=c[::-1]
    gl=roundpoly(c,.045,6); proj=[q-n*.06 for q in gl]; big=inset(proj,-.006,n); wide=inset(proj,-.040,n)
    tri_with_hole(outer,big,n,'paint',BEI)
    m=len(gl); inn=lambda P_,k:[q-n*k for q in P_]
    # retainer ring (raised), chamfers, reveal, gasket, glass
    a=wide;b=inset(proj,-.037,n);d=inset(proj,-.004,n)
    for r0,r1,col in ((a,inn(a,.0065),BEID),(inn(a,.0065),inn(b,.009),EDGE),(inn(b,.009),inn(d,.009),BEI),(inn(d,.009),inn(big,.005),EDGE)): g.loft([r0,r1],'paint',col=col,closed=True,flip=True)
    g.loft([inn(big,.005),inset([q-n*.012 for q in gl],-.001,n)],'paint',col='#77766e',closed=True,flip=True)
    k0=[q-n*.013 for q in inset(gl,-.004,n)]; g.loft([k0,[q-n*.017 for q in inset(gl,.006,n)],[q-n*.004 for q in inset(gl,.010,n)]],'sw:rubber',closed=True,flip=True)
    pts=inset(proj,-.022,n); L=0
    for q,w in zip(pts,pts[1:]+pts[:1]):
        l=np.linalg.norm(w-q)
        if l>.05: k=max(1,int(round(l/.075))); [screwhead(q+(w-q)*(j+.5)/k-n*.009,-n,.0048) for j in range(k)]
        elif L%2: screwhead((q+w)/2-n*.009,-n,.0048)
        L+=1
    # glass uv: planar, 1 m = .8 tile
    x=nrm(np.cross(up if i<5 else A(0,0,1),n)); y=np.cross(n,x); G=[q-n*.008 for q in gl]
    with g.at(node='glass'): g.add(G,[list(range(m))[::-1]],'glass',uv=[[((q@x)*.7+i*.37,-(q@y)*.7+i*.21) for q in G][::-1]])
def canopy():
    for i in range(5): window(i,[Sl[i],Sl[i+1],Hd[i+1],Hd[i]] )
    window(5,[Hd[0],Hd[1],Hd[2],Hd[3],Hd[4],Hd[5]])
    # rounded cover strips over the facet joints
    for i in range(1,5):
        a,b=Sl[i],Hd[i]; n=nrm(P[i-1]['n']+P[i]['n']); d=nrm(b-a); R=np.stack([nrm(np.cross(d,-n)),d,-n],1); L=np.linalg.norm(b-a); g.box((a+b)/2-n*.004,(.046,L,.020),'paint',.007,R=R,col=BEI,edge=EDGE,host=True)
        for k in range(5): screwhead(a+(b-a)*(k+.5)/5-n*.014,-n,.0045)
    for i in range(5):       # head joints
        a,b=Hd[i],Hd[i+1]; n=nrm(P[i]['n']+P[5]['n']); d=nrm(b-a); R=np.stack([d,nrm(np.cross(-n,d)),-n],1); g.box((a+b)/2-n*.004,(np.linalg.norm(b-a),.040,.018),'paint',.006,R=R,col=BEI,edge=EDGE,host=True)
    for i in (1,4):     # hand rails on the outer posts
        a,b=Sl[i],Hd[i]; n=-nrm(P[i-1]['n']+P[i]['n']); handhold(a+(b-a)*.36+n*.006,a+(b-a)*.78+n*.006,n,.05,.0085,'sw:blue')
    for i,(u,v,w,h) in ((1,(.09,.12,.05,.035)),(3,(.90,.10,.05,.035)),(2,(.055,.93,.05,.03)),(2,(.93,.93,.05,.03))):
        a=Sl[i]+(Sl[i+1]-Sl[i])*u; b=Hd[i]+(Hd[i+1]-Hd[i])*u; q=a+(b-a)*v; n=-P[i]['n']; r=nrm(np.cross(up,n)); velcro(q+n*.0012,np.stack([r,np.cross(n,r),n],1),w,h)
LP=[A(1.03,-.300,.34),A(.915,-.262,-.18),A(.655,-.200,-.592),A(.425,-.180,-.700)]
def glareshield():
    ztgt=-.18; a,b=Sl[4],Sl[5]; SS_=[Sl[5],a+(b-a)*((ztgt-a[2])/(b[2]-a[2])),Sl[4],Sl[3]]; fl=lambda P_:[q*A(-1,1,1) for q in P_][::-1]
    S6=fl(SS_[:])+SS_[::-1]; S6=[q*A(-1,1,1) for q in SS_]+SS_[::-1]; L6=[q*A(-1,1,1) for q in LP]+LP[::-1]
    S6=[q+A(0,.0,0) for q in S6]; n=len(S6); rows=[]
    def off(q,j,d):   # along inward direction of lip
        t=nrm(L6[min(j+1,n-1)]-L6[max(j-1,0)]); return nrm(np.cross(t,up))*d
    inw=[off(None,j,1.) for j in range(n)]; inw=[w if w[2]>-.2 and (w@(-L6[j]*A(1,0,1)))>0 else -w for j,w in enumerate(inw)]
    prof=[]
    for t in (0,.25,.5,.75,1): prof.append([S6[j]+(L6[j]-S6[j])*t+A(0,-.018*np.sin(np.pi*t),0)-(inw[j]*.012 if t==1 else 0) for j in range(n)])
    cr=[[L6[j]+inw[j]*(-.012+.012*np.sin(k))+A(0,-.010+.010*np.cos(k),0) for j in range(n)] for k in (np.pi/6,np.pi/3,np.pi/2)]
    g.loft(prof+cr,'canvas',col='#17181a',flip=False)
    # lip front, canvases per segment
    bot=[L6[j]+A(0,-.036,0) for j in range(n)]; top=[L6[j]+A(0,-.010,0)+inw[j]*0 for j in range(n)]; back=[b_-inw[j]*.05+A(0,.006,0) for j,b_ in enumerate(bot)]
    g.loft([bot,back,[q-inw[j]*.10+A(0,.03,0) for j,q in enumerate(back)]],'paint',col=BLK)
    for j in range(n-1):
        a,b=(bot[j]+top[j])/2,(bot[j+1]+top[j+1])/2; W=np.linalg.norm(b-a); u=top[j]-bot[j]; o,R=P3((a+b)/2,b-a,u); H=np.linalg.norm(u); c=Panel('lippe%d'%j,W,H,o,R,bg=(38,39,40),rough=.6)
        if j==3:
            for x,t,nd,bg,fg in ((-.322,'WARNUNG','btn_caution',(232,146,22),(24,14,4)),(-.268,'ALARM','btn_master',(226,40,22),(255,238,226)),(.206,'FAHRWERK','btn_gear',(70,190,96),(6,24,10)),(.262,'LICHT','btn_lights',(232,226,206),(24,24,22)),(.318,'REISEFLUG','btn_cruise',(96,158,190),(6,18,26))): c.button(x,0,t,.044,.020,bg=tuple(int(q*.42) for q in bg) if 0 else bg,fg=fg,node=nd,d=.0065,size=.0062)
            c.text(-.205,.0,'HAUPT-\nWARNUNG',.0042,anchor='lm'); c.text(.170,0,'BETRIEB',.0042,anchor='rm'); c.rect(0,0,.105,.021,fill=(20,21,22),r=.001,line=(80,82,82)); c.text(0,.0035,'KORMORAN',.0076,'CB'); c.text(0,-.0056,'KENNUNG  EX-4 / 2071',.0036)
            for x in (-.415,-.13,.105,.415): c.screw(x,0,.0028,0)
        elif j in (2,4): c.velcro(.03 if j==2 else -.03,0,.07,.018); c.screw(-.11,0,.0028); c.screw(.11,0,.0028); c.text(-.05 if j==2 else .05,0,'NICHT BELASTEN',.0036,col=(190,172,120))
        else: c.velcro(0,0,.09,.018); c.screw(-W/2+.012,0,.0028); c.screw(W/2-.012,0,.0028)
        c.face(False,d=0); c.done()
    # flood strip under the lip
    with g.at(node='flood_lamps'):
        for j in (2,3,4): a,b=back[j]+(back[j+1]-back[j])*.12,back[j]+(back[j+1]-back[j])*.88; d=nrm(b-a); n_=nrm(np.cross(d,up)); n_=n_ if n_[2]>0 else -n_; R=np.stack([d,up,np.cross(d,up)],1); g.box((a+b)/2+A(0,-.004,0),(np.linalg.norm(b-a),.006,.010),'flood_lamps',0,R=R)
    # defrost ducts on the shield, scuffed
    for sg,x,z,L_,an in ((0,0,-1.150,.62,0),(-1,-.80,-.86,.44,.70),(1,.80,-.86,.44,-.70)):
        with g.at((x,-.411,z),rot(up,an)@rot((1,0,0),.05)):
            g.box((0,.004,0),(L_,.014,.045),'paint',.004,col=BLK,edge=BLKE)
            for k in range(int(L_/.022)): g.box((-L_/2+.02+k*.022,.0116,0),(.013,.0006,.030),'sw:dark',0,skip=('-y',))
    # top of glareshield: velcro, checklist card
    c=Canvas(.115,.165,bg=(222,216,200),rough=.85,wear=.6); c.text(0,.073,'ANFLUG / LANDUNG',.0085,'CB',col=(30,30,30),leg=0); c.line([(-.052,.066),(.052,.066)],col=(40,40,40),leg=0)
    for i,t in enumerate(('1  Horizont ausrichten','2  Seitendrift unter 1 m/s','3  Fahrwerk EIN, 4 grün','4  Scheinwerfer EIN','5  1000 m: Sinken max. 40','6  300 m: Sinken max. 15','7  50 m: Sinken max. 3','8  Kontakt: Schub AUS','9  Neigung unter 12° prüfen','ABBRUCH: Schub voll, 90° HOCH')): c.text(-.052,.054-i*.0128,t,.0076,'CM',col=(160,30,20) if i==9 else (36,36,36),anchor='lm',leg=0)
    c.done(); j=5; o=(S6[5]*.42+L6[5]*.58)*A(-1,1,1); nn=nrm(A(.18,1,.42)); r=nrm(A(1,.05,-.12)); R=P3(o,r,np.cross(nn,r))[1]; decal(c,o+A(-.115,.014,-.01),R,curl=.006)
def horcher():
    """retrofitted lab receiver, clamped onto the glareshield"""
    o=A(.548,-.134,-.842); f=nrm(-o*A(1,.55,1)); R=basis(f); w,h,d=.182,.118,.075
    with g.at(o,R):
        g.box((0,0,-d/2),(w,h,d),'paint',.004,col='#8e9290',edge='#b9bcb8',host=True,skip=('+z',)); c=Canvas(w,h,bg=(150,153,150),rough=.45); sw,sh=.118,.074; sx,sy=-.024,.008; c.rect(sx,sy,sw+.004,sh+.004,fill=(8,8,8)); c.text(-w/2+.008,h/2-.0062,'HORCHER',.0062,'CB',col=(28,30,32),anchor='lm'); c.text(sx+sw/2,h/2-.0062,'EMPF. 0,1 Hz – 40 MHz',.0038,col=(40,42,44),anchor='rm',leg=0)
        c.rect(w/2-.024,-.049,.036,.010,fill=(214,196,96)); c.text(w/2-.024,-.049,'NACHRÜSTUNG',.0038,col=(20,20,20),leg=0); c.text(sx,-.0525,'DAEDALUS-LABOR  INV. 0417',.0036,col=(50,52,54),leg=0)
        for a in (-1,1):
            for b in (-1,1): c.screw(a*(w/2-.005),b*(h/2-.005),.0024,1)
        c.shade(w/2-.024,.030,.013,.013,.5); c.shade(w/2-.024,-.004,.010,.010,.5); c.text(w/2-.024,.0485,'PEGEL',.0034,col=(30,32,34)); c.text(w/2-.024,.0105,'BAND',.0034,col=(30,32,34)); c.shade(w/2-.032,-.030,.005,.005); c.done()
        O=rrect(w-.004,h-.004,.004,3);I=rrect(sw+.004,sh+.004,.003,3); m=len(O); v=[(q[0],q[1],0) for q in O]+[(q[0]+sx,q[1]+sy,0) for q in I]; q=[[i,(i+1)%m,m+(i+1)%m,m+i] for i in range(m)]; g.add(v,q,'atlas',uv=[[c.uv(v[k][0],v[k][1]) for k in b] for b in q],host=True)
        J=rrect(sw,sh,.0015,3); g.loft([[(q[0]+sx,q[1]+sy,0) for q in I],[(q[0]+sx,q[1]+sy,-.005) for q in J]],'sw:black',closed=True)
        with g.at((sx,sy,-.0045),node='screen_5'): g.add([(-sw/2,-sh/2,0),(sw/2,-sh/2,0),(sw/2,sh/2,0),(-sw/2,sh/2,0)],[[0,1,2,3]],'screen',uv=[[(0,1),(1,1),(1,0),(0,0)]])
        for y,r in ((.030,.0095),(-.004,.0072)): g.lathe([(r,0),(r,.003),(r*.85,.005),(r*.82,.013),(0,.0135)],'sw:black',14,(w/2-.024,y,0),(0,0,1)); g.box((w/2-.024,y+r*.5,.0138),(.0011,r*.8,.0004),'sw:white',0)
        g.lathe([(.0035,0),(.0035,.002),(.002,.002),(.0016,.012),(.0022,.014),(0,.0145)],'sw:chrome',7,(w/2-.032,-.030,0),(.0,.3,1)); g.lathe([(.0052,0),(.0052,.004),(.0032,.004),(.0032,.012),(0,.012)],'sw:brass',9,(w/2-.014,-.032,0),(0,0,1))
        for a in (-1,1):  # rack handles
            g.tube(bend([(a*(w/2+.003),-.04,-.012),(a*(w/2+.003),-.04,.026),(a*(w/2+.003),.04,.026),(a*(w/2+.003),.04,-.012)],.012,3),.0034,'sw:steel',6,cap=False); g.box((a*(w/2+.001),0,-.018),(.004,.10,.018),'sw:alu',.0008)
        for y in (-.03,-.015,0,.015,.03): g.box((0,h/2+.0004,-.018-(y+.03)*.7),(w*.7,.0012,.004),'sw:dark',0)
        # clamp plate + thumb screws
        g.box((0,-h/2-.013,-.03),(w*1.08,.008,.085),'sw:olive',.0015); 
        for a in (-1,1): g.lathe([(.009,0),(.009,.007),(.006,.009),(.006,.016),(0,.016)],'sw:black',10,(a*w*.47,-h/2-.009,.0),(0,1,0))
    # cable: coax with yellow tag, taped along the shield down behind the panel
    E=o+R@A(w/2-.014,-.032,.012); pts=spline([E,E+R@A(.004,-.004,.035),E+A(.055,-.035,.045),A(.690,-.222,-.700),A(.700,-.203,-.625),A(.712,-.215,-.555),A(.722,-.262,-.548),A(.735,-.33,-.575)],6); g.tube(pts,.0030,'sw:black',7); c=Canvas(.030,.014,bg=(226,196,52),rough=.6); c.text(0,0,'HF 417',.0085,'CB',col=(20,20,20),leg=0); c.done(); q=pts[len(pts)//2]; decal(c,q+A(-.004,.0055,.004),P3(q,(1,0,-.4),(0,.5,-1))[1])
    c=Canvas(.036,.016,bg=(206,198,170),rough=.7,metal=0); c.done(); decal(c,A(.690,-.2165,-.690),P3((0,0,0),(1,.0,.4),(.35,.18,-1))[1],z=.004)
def tee(x,z,y): pass
def walls():
    """lower cabin shell, aft section, bulkhead"""
    zb=1.50; fy=-1.32; W=1.40
    sl=[A(-Sl[5][0],0,0),A(Sl[5][0],0,0)]
    for sg in (-1,1):
        s0=Sl[5]*A(sg,1,1); h0=Hd[5]*A(sg,1,1); s1=A(sg*W,SY,ZA+.14); h1=A(sg*1.04,.50,ZA+.14); s2=A(sg*W,SY,zb);h2=A(sg*1.04,.50,zb)
        fl=sg>0
        g.loft([[s0,h0],[s1,h1]],'paint',col=BEI,flip=None); n=3
        # quilted insulation on upper aft wall, between metal frames
        g.loft([[s1+(h1-s1)*k for k in np.linspace(0,1,5)],[s2+(h2-s2)*k for k in np.linspace(0,1,5)]],'blanket',col='#c9c6bb',flip=None); nn=nrm(np.cross(s2-s1,h1-s1)); nn=nn if nn@A(-sg,0,0)>0 else -nn
        for z in (ZA+.14,.98,zb-.03):
            a=A(sg*W,SY,z);b=A(sg*1.04,.50,z); d=nrm(b-a); R=np.stack([A(0,0,1),d,np.cross(A(0,0,1),d)],1); L=np.linalg.norm(b-a); g.box((a+b)/2+nn*.012,(.055,L,.030),'paint',.005,R=R,col=BEI,edge=EDGE,host=True); [screwhead(a+(b-a)*(k+.5)/9+nn*.027+A(0,0,s_*.016),nn,.0042) for k in range(9) for s_ in (-1,1)]
            g.box((sg*(W-.012),(SY+fy)/2,z),(.030,SY-fy,.055),'paint',.005,col=BEI,edge=EDGE,host=True)
        # lower side wall
        g.loft([[A(sg*W,fy,-.9),A(sg*W,SY,-.9)],[A(sg*W,fy,zb),A(sg*W,SY,zb)]],'paint',col=BEID,flip=None)
        # shelf behind the glareshield end, curtain below the instrument panels
        q0,q1=LP[0]*A(sg,1,1),Sl[5]*A(sg,1,1); m0,m1=q0+(q1-q0)*.5+A(0,-.018,0),None; r0,r1=A(sg*1.03,-.300,.385),A(sg*1.47,SY,.385); g.loft([[q0,m0,q1],[r0,m0+A(0,0,.045),r1]],'canvas',col='#17181a',flip=(sg<0)); 
        g.poly([A(sg*.80,fy,.385),A(sg*.80,-.60,.385),A(sg*1.03,-.300,.385),A(sg*1.40,-.42,.385),A(sg*1.40,fy,.385)],'paint',col=BEI,flip=(sg<0)); g.box((sg*1.215,-.372,.392),(.40,.022,.03),'paint',.005,col=BEI,edge=EDGE,host=True,R=rot((0,0,1),-sg*.31))
        path=[A(sg*.41,0,-.742),A(sg*.437,0,-.725),A(sg*.69,0,-.640),A(sg*.965,0,-.205)]; g.loft([[p+A(0,-.44,0) for p in path],[p+A(0,-.9,0) for p in path],[p+A(0,fy,0) for p in path]],'paint',col=BEID,flip=None)
        pb=[A(sg*.0,0,-.86),A(sg*.44,0,-.86),A(sg*.74,0,-.70),A(sg*1.02,0,-.25)]; pb=pb if sg>0 else pb[::-1]; g.loft([[p+A(0,-.215,0) for p in pb],[p+A(0,-.56,0) for p in pb]],'sw:dark',host=False,flip=False); g.loft([[p+A(0,-.215,0) for p in pb],[p+A(0,-.56,0) for p in pb]],'sw:dark',host=False,flip=True)   # dark backing behind the display joints
    roofy=lambda z:Hd[5][1]+(z-ZA)*.0
    g.loft([[Hd[0],Hd[5]],[A(-1.04,.50,ZA+.14),A(1.04,.50,ZA+.14)]],'paint',col=BEI,flip=None); g.loft([[A(x,.50,ZA+.14) for x in np.linspace(-1.04,1.04,5)],[A(x,.50,zb) for x in np.linspace(-1.04,1.04,5)]],'blanket',col='#c9c6bb',flip=None)
    for z in (.98,zb-.03): g.box((0,.488,z),(2.08,.030,.055),'paint',.005,col=BEI,edge=EDGE,host=True); [screwhead((x,.473,z+s_*.016),(0,-1,0),.0042) for x in np.linspace(-.95,.95,15) for s_ in (-1,1)]
    # floor: panels with seams, floor rails, foot well
    for ix in range(4):
        for iz in range(5):
            x=-W+.35+ix*.70; z=-1.06+iz*.58; g.box((x,fy-.012,z),(.694,.024,.574),'paint',.003,col=FL,edge='#8d9192',host=True,skip=('-y',))
            for a in (-1,1):
                for b in (-1,1): screwhead((x+a*.315,fy,z+b*.24),up,.006)
    g.box((0,fy-.03,.05),(2.9,.01,2.95),'sw:dark',0)
    for x in (-.28,.28): 
        g.box((x,fy+.006,.45),(.042,.012,1.95),'sw:alu',.002,host=True); [g.lathe([(.011,0),(0,.0002)],'sw:dark',8,(x,fy+.0122,-.45+k*.075),up) for k in range(25)]
    # forward foot-well: side cheeks, front bulkhead, cable trays
    for sg in (-1,1):
        g.box((sg*.435,-.93,-.99),(.014,.80,.72),'paint',.003,col=BEI,edge=EDGE,host=True); 0
        [screwhead((sg*.427,-.60-k*.13,-.70),(-sg,0,0),.0045) for k in range(6)]; [screwhead((sg*.427,-.60-k*.13,-1.28),(-sg,0,0),.0045) for k in range(6)]
    g.box((0,-.88,-1.34),(.90,.95,.014),'paint',.002,col=BEID,host=True); g.poly([A(-.43,-.44,-1.34),A(.43,-.44,-1.34),A(.43,-.44,-.75),A(-.43,-.44,-.75)],'paint',col=BLK)
    for k in range(5): y=-.62-k*.012; g.tube(spline([(-.43,y,-1.31+k*.012),(-.2,y-.02,-1.315+k*.011),(.05,y+.004,-1.31+k*.01),(.43,y-.012,-1.315+k*.012)],5),.0052,('sw:white','sw:black','sw:white','sw:blue','sw:black')[k],6,cap=False)
    for x in (-.30,-.02,.27): g.box((x,-.645,-1.305),(.022,.075,.045),'sw:black',.003)
    bulkhead(zb,W,fy)
def bulkhead(zb,W,fy):
    n=A(0,0,-1); cx,cy,w,h=-.34,-.555,.78,1.24; r=.17; hole=[A(cx+q[0],cy+q[1],zb) for q in rrect(w,h,r,7)]; outer=[A(-W,fy,zb),A(W,fy,zb),A(W,SY,zb),A(1.04,.50,zb),A(-1.04,.50,zb),A(-W,SY,zb)]
    tri_with_hole(outer,hole,A(0,0,1),'paint',BEI)
    with g.at((cx,cy,zb),rot(up,np.pi)):
        f=lambda q,z:[(a,b,z) for a,b in q]; q=lambda e,rr:rrect(w+e,h+e,rr,7)
        # coaming
        for a,b,c in ((f(q(.13,r+.065),0),f(q(.13,r+.065),.028),BEID),(f(q(.13,r+.065),.028),f(q(.12,r+.06),.034),EDGE),(f(q(.12,r+.06),.034),f(q(.012,r+.006),.034),BEI),(f(q(.012,r+.006),.034),f(q(0,r),.028),EDGE),(f(q(0,r),.028),f(q(0,r),-.05),'#7d7b72')): g.loft([a,b],'paint',col=c,closed=True)
        for k,(a,b) in enumerate(q(.066,r+.033)): 
            if k%2==0: screwhead((a,b,.034),(0,0,1),.007)
        for y in np.linspace(-.36,.36,7): 
            for x in (-1,1): screwhead((x*(w/2+.033),y,.034),(0,0,1),.007)
        # seal + door leaf, slightly recessed
        g.loft([f(q(0,r),-.012),f(q(-.02,r-.01),-.006),f(q(-.035,r-.018),-.014)],'sw:rubber',closed=True)
        d0=q(-.036,r-.018); d1=q(-.13,r-.065); d2=q(-.17,r-.085); g.loft([f(d0,-.016),f(d1,-.012)],'paint',col='#c3bfb1',closed=True); g.loft([f(d1,-.012),f(d2,-.030)],'paint',col=EDGE,closed=True); g.add(f(d2,-.030),[list(range(len(d2)))],'paint',col='#b7b3a4',host=True)
        # stiffening ribs, porthole
        for y in (-.40,-.13): g.box((0,y,-.022),(w-.18,.034,.020),'paint',.004,col='#c3bfb1',edge=EDGE,host=True)
        py=.33; g.lathe([(.150,-.030),(.150,-.004),(.143,.002),(.104,.002),(.098,-.004),(.098,-.022)],'paint',28,(0,py,0),(0,0,1),col='#b9b5a6',host=True); g.lathe([(.099,-.021),(.092,-.018),(.088,-.024)],'sw:rubber',28,(0,py,0),(0,0,1)); g.lathe([(.099,-.024),(0,-.024)],'sw:glassdark',28,(0,py,0),(0,0,1)); [screwhead((np.cos(a)*.124,py+np.sin(a)*.124,.002),(0,0,1),.0055) for a in np.arange(16)*np.pi/8]
        # central lock wheel with gear box and dog linkages
        g.lathe([(.075,-.03),(.075,0),(.068,.008),(.030,.010),(.030,.055),(.026,.060),(0,.060)],'sw:steel',20,(0,.045,0),(0,0,1)); ring=[(np.cos(a)*.115,.045+np.sin(a)*.115,.068) for a in np.linspace(0,2*np.pi,25)]; g.tube(ring,.011,'sw:yellow',8,cap=False)
        for a in (np.pi/2,np.pi/2+2.094,np.pi/2+4.189): g.tube([(0,.045,.056),(np.cos(a)*.112,.045+np.sin(a)*.112,.068)],.0075,'sw:yellow',7)
        for a,b in ((-1,.045),(1,.045),(-.86,.40),(.86,.40),(-.86,-.36),(.86,-.36)): 
            ex=a*(w/2-.055); s_=np.sign(a); g.tube([(s_*.07,.045+(b-.045)*.12,.0),(ex,b,.0)],.0085,'sw:steel',7); g.box((ex+s_*.022,b,.010),(.085,.044,.026),'sw:alu',.004); g.lathe([(.014,0),(.014,.012),(.008,.014),(0,.014)],'sw:steel',10,(ex,b,.022),(0,0,1)); g.box((s_*(w/2+.030),b,.044),(.050,.070,.022),'sw:olive',.004)
        for y in (-.44,.0,.44): g.lathe([(.017,-.06),(.017,.06)],'sw:steel',12,(-(w/2+.055),y,.052),(0,1,0)); g.box((-(w/2+.02),y,.045),(.09,.075,.014),'paint',.003,col=BEID,edge=EDGE)
        c=Canvas(.30,.100,bg=(206,202,190),rough=.6); c.stripes(0,.040,.30,.018); c.stripes(0,-.040,.30,.018); c.text(0,.012,'LUFTSCHLEUSE',.030,'CB',col=(150,26,18),leg=0); c.text(0,-.018,'VOR ÖFFNEN DRUCKAUSGLEICH PRÜFEN',.0125,'CB',col=(28,28,28),leg=0); c.done(); decal(c,(0,-.265,-.0295),np.eye(3),.001)
        c=Canvas(.10,.045,bg=(40,41,42),rough=.6); c.text(-.012,0,'ZU',.018,'CB'); c.text(.03,0,'AUF',.018,'CB'); c.line([(-.03,-.015),(.04,-.015)],lw=.0012); c.done(); decal(c,(0,-.085,-.0295),np.eye(3),.001)
        # manual equalisation valve, gauge
        g.lathe([(.034,0),(.034,.014),(.030,.018),(.027,.013)],'sw:alu',18,(.235,.18,-.03),(0,0,1)); c=Canvas(.056,.056,bg=(222,218,206),rough=.3); c.circ(0,0,.0245,line=(20,20,20),lw=.0006)
        for k in range(11): a=np.radians(225-27*k); c.line([(np.cos(a)*.019,np.sin(a)*.019),(np.cos(a)*.024,np.sin(a)*.024)],col=(20,20,20),lw=.0007,leg=0)
        c.text(0,-.010,'bar',.0065,'CM',col=(20,20,20),leg=0); a=np.radians(35); c.line([(0,0),(np.cos(a)*.02,np.sin(a)*.02)],col=(170,20,10),lw=.0011,leg=0); c.done(); decal(c,(.235,.18,-.018),np.eye(3),.0)
    # hatch controls right of the door
    o,R=P3((.255,-.30,zb-.012),(-1,0,0),up); p=Panel('schleuse',.20,.30,o,R); p.text(0,.134,'SCHLEUSE',.0075,'CB'); p.plate(0,.075,.185,.095); p.row(-.060,.074,[('t','LICHT','AUS'),('t','LÜFTER','AUS'),('c','AUSLASS','GESICH.',-1)],.040); p.plate(0,-.055,.185,.150); p.meter(-.058,-.045,'KABINE','bar',('0','.5','1','1.5'),.67,h=.078); p.meter(-.014,-.045,'SCHLEUSE','bar',('0','.5','1','1.5'),.66,h=.078); p.button(.050,-.010,'ÖFFNEN',.040,.026); p.button(.050,-.048,'SCHLIESSEN',.040,.026); p.button(.050,-.090,'NOT',.040,.026,bg=(150,30,20),fg=(245,240,230)); p.face(); p.done(); g.box(o+A(0,0,.009),(.215,.315,.022),'paint',.004,col=BEID,edge=EDGE,host=True)
    # vertical hand rails, extinguisher, emergency placards
    handhold(A(.115,-.80,zb),A(.115,-.12,zb),n,.055,.0125,'sw:yellow'); handhold(A(-.86,-.80,zb),A(-.86,-.12,zb),n,.055,.0125,'sw:yellow')
    with g.at((-1.07,-.62,zb-.075)):
        g.lathe([(0,-.20),(.045,-.195),(.056,-.18),(.056,.13),(.046,.162),(.020,.176),(.020,.195),(0,.195)],None,18,(0,0,0),up,mats=['sw:red']*4+['sw:red','sw:steel','sw:steel']); g.box((0,.212,0),(.03,.035,.032),'sw:steel',.004); g.tube([(0,.222,0),(-.01,.236,-.02),(-.02,.246,-.085)],.0055,'sw:black',6); g.tube([(0,.205,-.01),(-.01,.205,-.05),(-.02,.212,-.08)],.0055,'sw:black',6); g.tube(spline([(.016,.21,0),(.06,.20,-.01),(.075,.10,-.02),(.066,-.05,-.02),(.062,-.11,-.02)],5),.007,'sw:rubber',7)
        for y in (-.12,.09): g.tube([(np.cos(a)*.0585,y,np.sin(a)*.0585) for a in np.linspace(-np.pi*1.05,.05*np.pi,15)],.009,'sw:steel',4,cap=False,flat=.25,up=up); g.box((0,y,.062),(.05,.045,.018),'sw:olive',.002)
        c=Canvas(.075,.085,bg=(222,216,204),rough=.5); c.text(0,.026,'FEUER-\nLÖSCHER',.0145,'CB',col=(150,24,18),leg=0); c.text(0,-.018,'CO₂  4 kg\nBOX: 2 STÖSSE\nABSTAND 1 m',.0085,'CB',col=(30,30,30),leg=0); c.done()
        with g.at((0,.0,0)): 
            for k in range(6): a0,a1=[np.radians(-128+13*(k+q)) for q in (0,1)]; u0,u1=[-c.w/2+c.w*(k+q)/6 for q in (0,1)]; g.add([(np.cos(a)*.0567,y,np.sin(a)*.0567) for a,y in ((a0,-.045),(a1,-.045),(a1,.045),(a0,.045))],[[3,2,1,0]],'atlas',uv=[[c.uv(-u0,.0425),c.uv(-u1,.0425),c.uv(-u1,-.0425),c.uv(-u0,-.0425)][::1]] )
def stowage():
    """lockers starboard aft + port rack"""
    zb=1.50
    rngl=np.random.default_rng(4)
    for sg,x0,x1,ys in ((1,.52,1.34,(-1.22,-.86)),(1,.52,1.20,(-.02,.36))):
        pass
    # starboard lockers on the bulkhead, 2 x 3
    k=0; names=('VERPFLEGUNG','WERKZEUG','HYGIENE','PROBEN  LEER','ERSATZTEILE','MEDIZIN','FILTER','KLEIDUNG')
    for (x,y) in ((.66,.285),(.97,.285),(.60,-.985),(.94,-.985)):
        w,h,d=.30,.30,.16
        g.box((x,y,zb-d/2),(w,h,d),'paint',.004,col='#b4b1a4',edge=EDGE,host=True,skip=('+z',)); g.box((x,y,zb-d-.006),(w-.012,h-.012,.012),'paint',.004,col='#c0bdb0',edge=EDGE,host=True)
        c=Canvas(.16,.05,bg=(224,220,206),rough=.7); c.text(-.074,.008,names[k],.021,'CB',col=(28,30,34),anchor='lm',leg=0); c.text(-.074,-.014,'SF-%02d'%(k+11),.012,'M',col=(60,60,60),anchor='lm',leg=0)
        xx=.02
        for q in range(26): l=.0008+rngl.random()*.0018; c.rect(xx+l/2,-.013,l,.013,fill=(20,20,20)); xx+=l+.0007+rngl.random()*.0012
        c.done(); decal(c,(x+.045,y+.09,zb-d-.0125),rot(up,np.pi),.0006); 
        for a in (-1,1): g.box((x+a*.095,y-.105,zb-d-.018),(.030,.052,.012),'sw:steel',.002); g.lathe([(.010,0),(.010,.006),(0,.007)],'sw:black',10,(x+a*.095,y-.088,zb-d-.024),(0,0,-1))
        velcro((x-.07,y+.015,zb-d-.0128),rot(up,np.pi),.06,.04); k+=1
    # soft bags on the port wall behind the pilot (CTB style) with straps
    for (y,z,h,w,col,t) in ((-1.09,.80,.36,.52,'#c8c5bb','SF-31  SEILE'),(-.72,.78,.30,.46,'#6f7a62','SF-32  NOTVORRAT'),(-1.10,1.24,.34,.30,'#c8c5bb','SF-33')):
        x=-1.40+.16; R=np.eye(3); g.cushion((x,y,z),(.27,h,w),.045,'canvas',(5,6,7),puff=.022,col=col); 
        for dz in (-w*.27,w*.27): 
            ps=[(-1.39,y+h/2+.02),(x-.02,y+h/2+.026),(x+.09,y+h/2+.018),(x+.150,y+h/2-.045),(x+.166,y),(x+.150,y-h/2+.045),(x+.09,y-h/2-.018),(-1.39,y-h/2-.012)]; pp=[A(a,b,z+dz) for a,b in ps]; nn=[nrm(A(p_[0]-x,p_[1]-y,0)) for p_ in pp]; g.ribbon(pp,nn,.030,'canvas',col='#8d7a4d'); g.box((x+.167,y+.03,z+dz),(.012,.034,.040),'sw:steel',.003)
        c=Canvas(.14,.045,bg=(232,228,214),rough=.8); c.text(0,0,t,.017,'CB',col=(26,28,30),leg=0); c.done(); decal(c,(x+.1605,y-.055,z),rot(up,np.pi/2),.002)
    # cable run + umbilical along the port ceiling corner
    for i in range(6): g.tube(spline([(-1.02+i*.013,.468-(i%3)*.013,ZA+.02),(-1.015+i*.013,.462-(i%3)*.012,.7),(-1.02+i*.013,.468-(i%3)*.013,1.0),(-1.01+i*.012,.465-(i%2)*.014,1.25),(-1.02+i*.013,.466-(i%3)*.013,1.49)],4),.0062,('sw:white','sw:white','sw:black','sw:orange','sw:white','sw:blue')[i],6,cap=False)
    for z in (.45,.72,.98,1.26,1.46): g.box((-.985,.468,z),(.11,.055,.016),'sw:black',.003)
    # oxygen mask box (starboard wall beside second seat), emergency exit placard
    c=Canvas(.24,.11,bg=(196,52,30),rough=.55); c.rect(0,0,.232,.102,line=(236,232,222),lw=.0016,r=.004,leg=0); c.text(0,.022,'NOTAUSSTIEG',.031,'CB',col=(240,236,226),leg=0); c.text(0,-.018,'DACHFENSTER: SPRENGLEITUNG\nHEBEL ZIEHEN, KOPF SCHÜTZEN',.0115,'CB',col=(240,236,226),leg=0); c.done()
    s1,h1=A(1.40,SY,.7),A(1.04,.5,.7); d=nrm(h1-s1); n=nrm(np.cross(d,A(0,0,1))); n=n if n[0]<0 else -n; R=np.stack([np.cross(d,n),d,n],1); decal(c,s1+(h1-s1)*.42+n*.004,R,.002); g.box(s1+(h1-s1)*.42+n*.002,(.25,.12,.004),'sw:alu',.001,R=R)
    c=Canvas(.17,.085,bg=(230,226,212),rough=.6); c.rect(0,.030,.17,.025,fill=(28,96,60)); c.text(0,.030,'SAUERSTOFF',.020,'CB',col=(240,240,232),leg=0); c.text(0,-.012,'MASKE ZIEHEN · VENTIL AUF\nNICHT RAUCHEN, AUCH NICHT HIER',.0100,'CB',col=(28,28,28),leg=0); c.done(); R2=np.stack([np.cross(d*A(-1,1,1),n*A(-1,1,1)),d*A(-1,1,1),n*A(-1,1,1)],1); q=(s1+(h1-s1)*.40)*A(-1,1,1)+n*A(-1,1,1)*.004; decal(c,q+A(0,0,-.02),R2,.002)
def patches():
    """velcro, small placards and hardware on frames and walls"""
    r=np.random.default_rng(21)
    for sg in (-1,1):
        s1,h1=A(sg*1.40,SY,0),A(sg*1.04,.50,0); d=nrm(h1-s1); n=nrm(np.cross(d,A(0,0,1))); n=n if n[0]*sg<0 else -n; R=np.stack([np.cross(d,n),d,n],1)
        for z in (ZA+.14,.98): 
            for t in ((.18,.52,.80) if sg<0 else (.30,.66)): velcro(s1+(h1-s1)*t+A(0,0,z)+n*.0275,R,.046,.036+.02*r.random())
        for z,t,w,h in ((.62,.72,.10,.06),(.80,.16,.08,.05),(1.18,.74,.09,.05),(1.30,.30,.07,.07)): velcro(s1+(h1-s1)*t+A(0,0,z)+n*.004,R@rot((0,0,1),r.normal(0,.04)),w,h,'#54749a' if r.random()>.3 else '#d9d4c6')
        handhold(s1+(h1-s1)*.30+A(0,0,.60)+n*.002,s1+(h1-s1)*.30+A(0,0,.86)+n*.002,n,.05,.0095,'sw:blue')
    for x in (-.72,-.25,.25,.72): velcro((x,.4865-.0145,.98),np.stack([A(1,0,0),A(0,0,1),A(0,-1,0)],1),.06,.034)
    for q,t,w in ((A(-.93,.06,1.4985),'DRUCKSCHOTT  –  LAST MAX. 1,1 BAR',.17),(A(.30,-.93,1.4985),'NICHT ALS HANDGRIFF BENUTZEN',.15)):
        c=Canvas(w,.026,bg=(214,176,52),rough=.6); c.rect(0,0,w-.004,.022,line=(24,24,24),lw=.0007,leg=0); c.text(0,0,t,.0095,'CB',col=(22,22,22),leg=0); c.done(); decal(c,q,rot(up,np.pi),.001)
    for j,(x,y,c_) in enumerate(((-.92,.30,'#54749a'),(-.70,.34,'#54749a'),(.10,.33,'#d9d4c6'),(.30,.05,'#54749a'),(-.05,.24,'#54749a'))): velcro((x,y,1.4985),rot(up,np.pi),.07,.05,c_)
    # ceiling air duct with grille + loose air hose
    g.box((-.30,.468,1.20),(.34,.030,.20),'paint',.006,col=BEI,edge=EDGE,host=True)
    for k in range(9): g.box((-.30,.4525,1.125+k*.0185),(.29,.002,.009),'sw:dark',0)
    # cable loop hanging beside the lockers, tie wraps
    P_=spline([A(1.02,.43,1.44),A(1.04,.30,1.36),A(1.00,.10,1.30),A(1.06,-.05,1.33),A(1.12,.05,1.40),A(1.06,.22,1.42)],6)
    for k in range(4): g.tube([p+A(.008*np.sin(i*.5+k),.006*k,.008*np.cos(i*.4+k*2)) for i,p in enumerate(P_)],.0042,('sw:white','sw:white','sw:black','sw:blue')[k],6)
    g.box(P_[13],(.032,.014,.032),'sw:kapton',.003)
def sill_shelf():
    pass
def seat(o,pilot=True):
    with g.at(o):
        q='quilt'
        # pan with thigh bolsters
        def sag(p): return A(0,-.018*np.exp(-((p[0]/.13)**2+((p[2]-.06)/.16)**2))+(.020*(abs(p[0])/.24)**4 if p[1]>0 else 0),0)
        g.cushion((0,-.845,-.13),(.46,.095,.52),.042,q,(10,4,11),puff=.012,sag=sag)
        g.box((0,-.915,-.12),(.44,.05,.50),'paint',.008,col=GRY,edge='#b4b7b7',host=True)
        Rb=rot((1,0,0),-.20)             # back rest leaning aft
        with g.at((0,-.80,.165),rot((1,0,0),.17)):
            for a in (-1,1): pass
            g.cushion((0,.33,.045),(.44,.62,.085),.04,q,(9,13,4),puff=.012,sag=lambda p:A(0,0,.016*np.exp(-(p[0]/.12)**2) if p[2]<0 else 0)); [g.cushion((a*.215,.34,.025),(.075,.48,.095),.034,q,(3,9,4),puff=.006) for a in (-1,1)]
            g.box((0,.36,.110),(.45,.74,.030),'paint',.008,col=GRY,edge='#b4b7b7',host=True)
            [g.box((a*.17,.36,.135),(.035,.70,.030),'sw:alu',.004,host=True) for a in (-1,1)]
            g.cushion((0,.800,.060),(.27,.165,.070),.032,q,(7,5,4),puff=.010); g.box((0,.76,.108),(.16,.20,.022),'sw:alu',.004); [g.cushion((a*.142,.797,.030),(.040,.14,.105),.019,q,(3,5,4),puff=.004) for a in (-1,1)]
            # shoulder harness hanging over the front
            for a in (-1,1):
                pts=spline([(a*.075,.70,.110),(a*.076,.705,.040),(a*.080,.668,-.012),(a*.086,.52,-.034),(a*.092,.36,-.040),(a*.080,.22,-.042),(a*.060,.130,-.070)],5); g.ribbon(pts,[A(0,.6,-1) if i<4 else A(0,0,-1) for i in range(len(pts))],.046,'canvas',col='#a8481e' if pilot else '#5a5f4c',host=True)
                g.box((a*.088,.44,-.040),(.062,.036,.010),'sw:steel',.0025); g.box((a*.060,.130,-.074),(.046,.030,.010),'sw:chrome',.002,R=rot((1,0,0),.4))
        # lap belts lying on the pan, buckle
        for a in (-1,1):
            pts=spline([(a*.262,-.905,.10),(a*.262,-.835,.075),(a*.232,-.768,.045),(a*.15,-.775,-.005),(a*.085,-.782,-.045 if a>0 else -.075)],5); g.ribbon(pts,[A(a*.9*(1-i/len(pts))**2,1-.6*(1-i/len(pts))**4,0) for i in range(len(pts))],.046,'canvas',col='#a8481e' if pilot else '#5a5f4c',host=True)
        with g.at((.035,-.778,-.058),rot(up,.5)): g.lathe([(.036,0),(.036,.012),(.031,.017),(.024,.018),(.022,.0155),(0,.0155)],'sw:steel',20,(0,0,0),up); g.box((0,.0165,0),(.034,.004,.007),'sw:red',.001)
        with g.at((-.082,-.778,-.085),rot(up,-.35)): g.box((0,.004,0),(.050,.008,.038),'sw:chrome',.002)
        # pedestal
        for a in (-1,1):
            g.box((a*.205,-.965,-.11),(.03,.05,.46),'sw:alu',.004,host=True); g.tube([(a*.205,-.99,-.28),(a*.255,-1.31,.02)],.016,'sw:olive',8,host=True); g.tube([(a*.205,-.99,.08),(a*.255,-1.31,.02)],.016,'sw:olive',8,host=True); g.tube([(a*.205,-.99,.08),(a*.255,-1.31,.32)],.016,'sw:olive',8,host=True); g.tube([(a*.19,-.62,.28),(a*.255,-1.31,.32)],.013,'sw:olive',8); [g.box((a*.27,-1.30,z),(.07,.03,.08),'sw:steel',.005) for z in (.02,.32)]
        g.tube([(-.22,-.955,-.36),(.22,-.955,-.36)],.0085,'sw:steel',8); g.box((.13,-.955,-.385),(.09,.018,.02),'sw:yellow',.005)
def pilot_extras():
    # arm rests: pads on brackets off the consoles
    for sg in (-1,1):
        x=sg*.385; g.cushion((x,-.545,-.02),(.085,.050,.33),.022,'canvas',(4,3,9),puff=.004,col='#1b1c1e'); g.box((x,-.577,-.02),(.075,.012,.31),'sw:alu',.003,host=True); g.box((x+sg*.045,-.60,.02),(.05,.05,.10),'sw:olive',.005); g.box((sg*.452,-.965,-.035),(.014,.70,.80),'paint',.003,col=BEI,edge=EDGE,host=True); [screwhead((sg*.4448,-.70-k*.105,z),(-sg,0,0),.0045) for k in range(6) for z in (-.41,.33)]
        g.box((sg*.645,-.965,-.442),(.39,.70,.012),'paint',.002,col=BEI,edge=EDGE,host=True); g.box((sg*.66,-.965,.375),(.40,.74,.012),'paint',.002,col=BEI,edge=EDGE,host=True)
        g.poly([A(sg*.46,-.644,-.44),A(sg*.80,-.592,-.44),A(sg*.80,-.592,.375),A(sg*.46,-.644,.375)],'paint',col=BLK,flip=sg>0)
        g.poly([A(sg*.80,-.60,-.44),A(sg*.99,-.30,-.44),A(sg*.99,-.30,.375),A(sg*.80,-.60,.375)],'paint',col=BLK,flip=sg>0)
    # side pocket with flight data file (port console wall)
    g.cushion((-.425,-.80,-.13),(.038,.20,.28),.014,'canvas',(3,5,6),col='#565b4a',puff=.003)
    for i,(c_,t) in enumerate((('#c9c4b2','STARTVERFAHREN'),('#b85a35','NOTVERFAHREN'),('#4b6e8c','SYSTEME'))): 
        g.box((-.436+i*.010,-.715,-.13+i*.008),(.0075,.23,.225),'sw:paper' if i==0 else 'sw:orange' if i==1 else 'sw:blue',.0008,R=rot((1,0,0),.03*(i-1)))
    c=Canvas(.12,.040,bg=(216,210,190),rough=.8); c.text(0,.004,'FLUGUNTERLAGEN',.0135,'CB',col=(28,28,28),leg=0); c.text(0,-.012,'KORMORAN  ·  2080',.0072,'M',col=(70,70,70),leg=0); c.done(); decal(c,(-.4045,-.80,-.13),rot(up,np.pi/2),.0008)
    # cables console -> armrest, starboard loop
    g.tube(spline([(.452,-.66,.20),(.41,-.72,.22),(.40,-.86,.16),(.42,-.98,.05),(.452,-1.02,-.06)],6),.0052,'sw:white',7); g.tube(spline([(.452,-.68,.24),(.405,-.76,.25),(.395,-.90,.18),(.42,-1.03,.03),(.452,-1.06,-.10)],6),.0045,'sw:black',7)
    # small gooseneck reading lamp at the port post
    a=A(-.955,-.275,-.10); pts=spline([a,a+A(.01,.06,.0),a+A(.05,.13,-.03),a+A(.12,.150,-.07),a+A(.165,.120,-.10)],7); g.tube(pts,.0046,'sw:black',7); d=nrm(pts[-1]-pts[-3]+A(0,-.02,0)); g.lathe([(.006,-.012),(.012,0),(.014,.028),(.0125,.029),(0,.020)],None,14,pts[-1],d,mats=['sw:black']*3+['sw:white']); g.lathe([(.016,0),(.016,.008),(.009,.012)],'sw:black',12,a+A(0,-.008,0),up)
PIV_=dict(throttle=A(-.405,-.470,-.262),stick=A(.405,-.490,-.262))
def throttle():
    """translation controller: T-handle on a post, node 'throttle' pivot at the gimbal"""
    o=PIV_['throttle']; g.box(o+A(0,-.068,0),(.098,.10,.115),'paint',.006,col='#7d8182',edge='#b8bbba',host=True); g.box(o+A(-.02,-.145,.0),(.06,.09,.07),'sw:olive',.006); 
    c=Canvas(.090,.034,bg=(60,63,65),rough=.5); c.text(0,.008,'SCHUB / VERSATZ',.0072,'CB'); c.text(0,-.006,'VOR  +    ZURÜCK  –',.0056); c.done(); decal(c,o+A(0,-.056,.0580),np.eye(3),.0004)
    for a in (-1,1):
        for b in (-1,1): screwhead(o+A(a*.042,-.018,b*.050),up,.004)
    g.lathe([(.040,-.018),(.040,-.012),(.035,-.008)],'sw:steel',20,o,up)
    with g.at(o,node='throttle',host=True):
        g.lathe([(.034,-.010),(.034,-.006),(.029,-.002),(.032,.002),(.026,.006),(.028,.010),(.021,.014),(.022,.018),(.015,.022),(.0135,.026)],'sw:rubber',18,(0,0,0),up); g.lathe([(.0095,.02),(.0095,.066),(.013,.070),(.013,.092)],'sw:steel',12,(0,0,0),up)
        g.lathe([(0,-.056),(.010,-.056),(.0155,-.050),(.0175,-.030),(.0150,-.008),(.0150,.008),(.0175,.030),(.0155,.050),(.010,.056),(0,.056)],'sw:black',16,(0,.092,0),(1,0,0)); g.box((0,.092,.0145),(.022,.018,.012),'sw:steel',.003); g.lathe([(.0052,0),(.0052,.004),(.004,.005),(0,.005)],'sw:red',10,(.034,.1055,.007),(0,.9,.45)); g.lathe([(.0045,0),(.0045,.003),(0,.0034)],'sw:white',8,(-.034,.1055,.007),(0,.9,.45))
        for k in (-.043,-.036,.036,.043): g.lathe([(.0178,k-.001),(.0185,k),(.0178,k+.001)],'sw:rubber',14,(0,.092,0),(1,0,0))
def stick():
    """rotation controller, node 'stick' pivot at the boot"""
    o=PIV_['stick']; g.box(o+A(0,-.058,0),(.102,.095,.125),'sw:alu',.006,host=True); g.box(o+A(.02,-.135,0),(.06,.09,.07),'sw:olive',.006); 
    for a in (-1,1):
        for b in (-1,1): screwhead(o+A(a*.043,-.0105,b*.054),up,.0045)
    c=Canvas(.090,.034,bg=(60,63,65),rough=.5); c.text(0,.008,'LAGESTEUERUNG',.0076,'CB'); c.text(0,-.006,'NICKEN · ROLLEN · GIEREN',.0056); c.done(); decal(c,o+A(0,-.052,.0630),np.eye(3),.0004)
    with g.at(o,node='stick',host=True):
        pr=[]; 
        for k in range(6): t=k/5; r=.046-.026*t; pr+=[(r,-.010+t*.040),(r-.004,-.006+t*.040)]
        g.lathe(pr+[(.0125,.036)],'sw:rubber',20,(0,0,0),up)
        # contoured grip: stacked rounded sections, leaning
        sec=[(.034,.0165,.0190,0,0),(.052,.0165,.0205,0,-.001),(.070,.0180,.0230,0,-.002),(.090,.0175,.0215,.001,-.004),(.110,.0185,.0235,.001,-.006),(.130,.0190,.0240,.002,-.009),(.146,.0205,.0260,.002,-.012),(.160,.0215,.0290,.003,-.016),(.172,.0190,.0270,.003,-.019),(.179,.0120,.0190,.003,-.021)]
        rings=[]
        for y,a,b,dx,dz in sec: rings.append([(dx+np.sign(np.cos(t))*abs(np.cos(t))**.85*a,y,dz+np.sign(np.sin(t))*abs(np.sin(t))**.85*b*(1 if np.sin(t)>0 else 1.12)) for t in np.linspace(0,2*np.pi,20,endpoint=False)])
        L=np.array(rings).reshape(-1,3); n=20; f=[[i*n+j,(i+1)*n+j,(i+1)*n+(j+1)%n,i*n+(j+1)%n] for i in range(len(rings)-1) for j in range(n)]; f+=[[(len(rings)-1)*n+i for i in range(n)][::-1]]; g.add(L,f,'sw:black')
        g.cushion((0,.036,.002),(.058,.010,.064),.0045,'sw:black',(4,2,4))
        # hat switch, trigger, buttons
        g.lathe([(.0095,0),(.0095,.003),(.0045,.004),(.0045,.009),(.0078,.012),(.0078,.0145),(0,.0155)],'sw:knob',12,(.004,.1745,.004),(0,.75,.66)); g.lathe([(.0052,0),(.0052,.004),(.0040,.005),(0,.005)],'sw:red',10,(-.0135,.170,.004),(-.2,.75,.66)); g.lathe([(.0046,0),(.0046,.003),(0,.0036)],'sw:white',9,(.0205,.160,.008),(.5,.4,.7))
        g.tube(spline([(.002,.150,-.040),(.002,.140,-.049),(.002,.126,-.048),(.002,.114,-.038)],4),[.0055]*13,'sw:steel',8)
        for y in (.066,.074,.082,.098,.106,.114): g.tube([(np.cos(t)*.0186+.0008,y,-.004+np.sin(t)*.0245) for t in np.linspace(.5,2.64,9)],.0009,'sw:rubber',4,cap=False)
def pedals():
    for sg in (-1,1):
        o=A(sg*.17,-1.085,-1.10); g.tube([o+A(-sg*.02,.24,-.10),o+A(0,.02,-.03)],.012,'sw:olive',8); g.lathe([(.016,-.05),(.016,.05)],'sw:steel',12,o+A(-sg*.02,.24,-.10),(1,0,0))
        with g.at(o,rot((1,0,0),-.72)):
            w,h=.135,.225; pts=[(p[0],p[1],0) for p in rrect(w,h,.018,3)]; g.tube(pts+[pts[0]],.0075,'sw:alu',8,cap=False,host=True)
            for y in (-h/2+.012,h/2-.012): g.box((0,y,.004),(w-.01,.030,.010),'sw:rubber',.003); [g.box((0,y+k*.007,.0098),(w-.02,.0028,.0025),'sw:black',0) for k in (-1,0,1)]
            for a in (-1,1): g.tube([(-w/2,-a*h*.36,0),(w/2,a*h*.36,0)],.005,'sw:alu',6,cap=False)
            g.box((0,-h/2-.006,.022),(w,.012,.048),'sw:alu',.004)
    g.tube([(-.42,-.845,-1.20),(.42,-.845,-1.20)],.014,'sw:steel',10); g.box((0,-1.24,-1.02),(.80,.018,.20),'sw:alu',.004,R=rot((1,0,0),.28),host=True)
    for k in range(9): g.box((0,-1.2275-.0+(k-4)*.0055*-1,-1.02+(k-4)*.020),(.76,.004,.006),'sw:rubber',0,R=rot((1,0,0),.28))
def plumb():
    """the brass plumb bob on its string, node 'plumb' pivot at the top"""
    o=A(-.345,.372,-.632); g.lathe([(.011,-.010),(.011,.004),(.006,.007),(.006,.012),(0,.012)],'sw:alu',12,o+A(0,.003,0),(0,-1,0)); g.tube([(np.cos(a)*.0055+o[0],o[1]-.012+np.sin(a)*.0055,o[2]) for a in np.linspace(0,2*np.pi,11)],.0012,'sw:steel',5,cap=False)
    with g.at(o,node='plumb'):
        g.tube([(0,-.016,0),(0,-.09,0),(0,-.170,0)],.0011,'sw:string',5); g.lathe([(.0028,-.172),(.0030,-.166),(0,-.162)][::-1][::-1],'sw:string',8,(0,0,0),up); g.tube([(np.cos(a)*.0024,-.0165+np.sin(a)*.0035,np.sin(a)*.0024) for a in np.linspace(0,2*np.pi,9)],.0011,'sw:string',5,cap=False)
        prof=[(0,-.2530),(.0012,-.2525),(.0022,-.2480),(.0034,-.2460),(.0100,-.2230),(.0126,-.2100),(.0132,-.2030),(.0126,-.1990),(.0110,-.1975),(.0110,-.1960),(.0126,-.1945),(.0126,-.1925),(.0100,-.1900),(.0062,-.1870),(.0052,-.1840),(.0066,-.1815),(.0066,-.1745),(.0052,-.1725),(.0022,-.1715),(0,-.1715)]
        g.lathe(prof,None,24,(0,0,0),up,mats=['sw:steel']*3+['sw:brass']*(len(prof)-4)); 
    return o
def keepsakes():
    # child's drawing (own artwork, procedural crayon) taped to the starboard quarter panel skirt / instrument board
    c=Canvas(.090,.066,bg=(226,220,204),rough=.85,wear=.5,px=2300); r=np.random.default_rng(12)
    def cr(pts,col,w=.0011):
        P_=[]; 
        for a,b in zip(pts,pts[1:]):
            for t in np.linspace(0,1,14): P_.append((a[0]+(b[0]-a[0])*t+r.normal(0,.00022),a[1]+(b[1]-a[1])*t+r.normal(0,.00022)))
        for k in range(3): c.line([(x+r.normal(0,.00025),y+r.normal(0,.00025)) for x,y in P_],col=tuple(int(np.clip(v+r.normal(0,12),0,255)) for v in col),lw=w*.55,leg=0)
    for k in range(34): y=-.031+k*.00042; cr([(-.043,y+r.normal(0,.0006)),(.043,y+r.normal(0,.0006))],(52,96,158),.0009) if k%2==0 else None
    for k in range(9): cr([(-.043,-.0165+.0015*np.sin(k)),(.043,-.0165+.0012*np.cos(k))],(190,208,222),.001)
    an=np.linspace(0,2*np.pi,18); cr([(.026+np.cos(a)*.0095,.020+np.sin(a)*.0095) for a in an],(206,130,60),.0014); [cr([(.026-.009*np.cos(np.arcsin(q)),.020+.009*q),(.026+.009*np.cos(np.arcsin(q)),.020+.009*q)],(214,150,84) if k%2 else (180,98,50),.0014) for k,q in enumerate(np.linspace(-.85,.85,7))]
    cr([(-.012,-.0265),(-.012,-.021),(.006,-.021),(.010,-.0238),(.006,-.0265),(-.012,-.0265)],(236,186,40),.0016); cr([(-.012,-.0238),(-.017,-.020)],(236,186,40),.0014); cr([(-.012,-.0238),(-.017,-.0275)],(236,186,40),.0014); [cr([(.012+k*.004,-.0238+.0022*np.cos(a)) if 0 else (.013+k*.0035+.0016*np.cos(a),-.0238+(.002+k*.0012)*np.sin(a)) for a in np.linspace(-1.1,1.1,6)],(200,60,48),.0009) for k in range(3)]
    for x,h,col in ((-.032,.018,(176,52,60)),(-.021,.012,(70,130,74))):       # two figures on the ice
        y=-.0145; cr([(x,y+h*.35),(x,y+h*.72)],col,.0018); cr([(x,y+h*.35),(x-.0022,y)],col); cr([(x,y+h*.35),(x+.0022,y)],col); cr([(x-.004,y+h*.5),(x,y+h*.66),(x+.0042,y+h*.56)],col); cr([(x+np.cos(a)*h*.13,y+h*.87+np.sin(a)*h*.13) for a in np.linspace(0,6.3,9)],(50,44,40))
    cr([(-.0278,-.0145+.0103),(-.0252,-.0145+.0067)],(176,52,60))
    c.text(-.030,.026,'MIKA',.0088,'CM',col=(60,60,120),leg=0); c.text(.010,-.0315,'NEREUS',.0052,'CM',col=(240,230,200),leg=0)
    c.done(); return c
def place_keepsake(c,q):
    # q: starboard side panel, taped onto the blank module
    o=q.o+q.Rm@A(.213,-.066,.0035); R=q.Rm@rot((0,0,1),-.07); decal(c,o,R,.0006,curl=.004); t=Canvas(.026,.012,bg=(222,214,186),rough=.45,wear=.4); t.done(); decal(t,o+R@A(0,.033,.0045),R@rot((0,0,1),.12),.0008)
def cables():
    # kapton-taped harness along overhead window, camera arm at centre post, pen on tether
    for sg in (-1,1): pts=spline([Hd[2 if sg<0 else 3]+A(sg*.01,-.03,.05),A(sg*.48,.405,-.44),A(sg*.485,.425,-.15),A(sg*.485,.455,.15),A(sg*.485,.47,.33)],6); g.tube(pts,.0055,'sw:white',7); g.tube([p+A(-sg*.009,-.004,0) for p in pts],.0042,'sw:black',6); [g.box(pts[k]+A(-sg*.004,.001,0),(.026,.016,.012),'sw:kapton' if k%2 else 'sw:black',.002) for k in range(2,len(pts)-1,4)]
    # HD camera on a small ball mount, right of centre post
    o=Hd[3]+A(-.055,-.040,.050); g.lathe([(.012,0),(.012,.006),(.006,.008),(.006,.022)],'sw:steel',10,o,(0,-1,.1)); R=rot((1,0,0),-.12)@rot(up,-.35); g.box(o+A(0,-.040,.005),(.052,.036,.060),'sw:black',.004,R=R); g.lathe([(.015,0),(.015,.018),(.013,.020),(.011,.016),(0,.014)],None,14,o+A(0,-.040,.005)+R@A(0,0,-.030),R@A(0,0,-1),mats=['sw:black']*3+['sw:glassdark']); g.lathe([(.002,0),(.002,.001),(0,.0012)],'sw:red',6,o+A(0,-.040,.005)+R@A(.018,.012,.030),R@A(0,0,1))
def lamps_aft():
    with g.at(node='flood_lamps'):
        for sg in (-1,1): g.box((sg*.72,.468,1.22),(.30,.012,.055),'flood_lamps',.003); 
        g.box((0,.4705,1.22),(.0,.0,.0),'flood_lamps',0) if 0 else None
    for sg in (-1,1): g.box((sg*.72,.478,1.22),(.33,.018,.085),'sw:alu',.004)
