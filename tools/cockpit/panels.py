"""All instrument panels: placement and content (German legends)."""
from parts import *
sd=np.sin;cd=np.cos
def P3(o,right,up): r=nrm(right);n=nrm(np.cross(r,up));u=np.cross(n,r); return np.asarray(o,float),np.stack([r,u,n],1)
def corners(p,x,y,z=0): return p.o+p.Rm@A(x,y,z)
T8=np.radians(8)
QUART={}
def main_panel():
    o,R=P3((0,-.352,-.745),(1,0,0),(0,cd(T8),-sd(T8))); p=Panel('haupt',.822,.262,o,R,px=40); 
    for i,t,x in ((0,'PRIMÄRFLUGANZEIGE',-.272),(1,'NAVIGATION',0),(3,'OBERFLÄCHE',.272)): bezel(p,x,0,'screen_%d'%i,t,keys={0:('FLUG','LAGE','RATE','KURS','SKALA','MENÜ'),1:('KARTE','ZIEL','BAHN','MASS +','MASS –','MENÜ'),3:('RADAR','NEIGG','STRAHL','RASTER','SKALA','MENÜ')}[i])
    p.face(False); p.done()
    for sg,i,t in ((-1,4,'MISSION / FUNK'),(1,2,'BORDSYSTEME')):
        a=np.radians(20)*sg; e=corners(p,sg*.411,0); r=A(cd(a),0,sd(a)*1.0) ; u=A(0,cd(T8),-sd(T8)); c=e+r*sg*.137+A(0,.006,0)
        o,R=P3(c,r if sg>0 else r,u); q=Panel('fluegel%d'%sg,.274,.262,o,R,px=40); bezel(q,0,0,'screen_%d'%i,t,keys={4:('BORDB','FUNK','PLAN','LOGB','QUITT','MENÜ'),2:('TANK','ANTR','STROM','KLIMA','FAHRW','MENÜ')}[i]); q.face(False); q.done()
        QUART[sg]=quarter(sg,corners(q,sg*.137,0)+A(0,-.012,0))
    lower(); return p
def quarter(sg,e):
    b=A(sg*.945,e[1]-.045,-.205); d=b-e; L=np.linalg.norm(d); r=nrm(d)*sg; o,R=P3((e+b)/2,r,A(0,1,0)+A(sg*-.0,0,-.10)); p=Panel('viertel%d'%sg,L,.235,o,R)
    if sg<0:
        p.plate(-.115,.052,.215,.112,title='KABINE'); 
        for i,(t,u,k,v) in enumerate((('DRUCK','bar',('0','.5','1.0','1.5'),.67),('O₂','%',('0','10','20','30'),.70),('CO₂','kPa',('0','.4','.8','1.2'),.22),('TEMP','°C',('0','10','20','30'),.71),('FEUCHTE','%',('0','25','50','75'),.58),('BATT','V',('20','24','28','32'),.70))): p.meter(-.202+i*.0345,.042,t,u,k,v,green=(.5,.82) if i!=2 else (0,.45))
        p.plate(.118,.052,.195,.112,title='BRANDMELDER'); p.row(.052,.045,[('t','KABINE','PRÜF'),('t','AVIONIK 1','PRÜF'),('t','AVIONIK 2','PRÜF'),('t','ANTRIEB','PRÜF')],.033)
        p.lamp(.196,.055,'RAUCH\nKABINE',.024,.012); p.lamp(.196,.041,'RAUCH\nAVIONIK',.024,.012); p.lamp(.196,.027,'RAUCH\nANTRIEB',.024,.012)
        p.plate(-.06,-.062,.325,.098); p.row(-.198,-.066,[('t','EIN','AUS'),('t','EIN','AUS'),('t','AUTO','HAND',1),('t','1','2',-1)],title='KABINENLÜFTER'); p.row(-.058,-.066,[('t','A','B'),('t','A','B',-1),('t','EIN','AUS')],title='CO₂-ABSORBER'); p.knob(.058,-.068,'TEMPERATUR',('KÜHL','','','','WARM'),-.4)
        p.velcro(.155,-.055,.05,.034); p.velcro(.155,-.095,.06,.02,'#d9d4c6')
    else:
        p.plate(-.105,.052,.235,.112,title='FUNK'); p.row(-.198,.045,[('t','EIN','AUS'),('t','EIN','AUS',-1),('t','EIN','AUS')],title=None); [p.text(-.198+i*.031,.074,t,.0050) for i,t in enumerate(('S-BAND','X-BAND','KA-BAND'))]; p.knob(-.083,.043,'ANTENNE',('BUG','HECK','AUTO','RICHT','AUS'),-.66); p.knob(-.028,.043,'LAUTSTÄRKE',('0','','5','','10'),.5)
        p.plate(.125,.052,.185,.112,title='ZEITGEBER'); p.rect(.105,.058,.088,.024,fill=(22,16,12),r=.001,rough=.15,height=-18); p.text(.105,.058,'8.8:8.8:8.8',.0125,'M',col=(46,30,20),leg=0); p.text(.105,.040,'TAG       STD       MIN       SEK',.0042); p.row(.068,.020,[('n','START','STOPP',0),('n','AUF','AB',0),('n','NULL','',0)],guard=False); p.button(.182,.058,'NULL',.020,.014); p.button(.182,.036,'PRÜF',.020,.014)
        p.plate(-.03,-.062,.385,.098); p.row(-.196,-.066,[('t','EIN','AUS'),('t','EIN','AUS'),('t','EIN','AUS',-1)],title='STERNSENSOR'); p.row(-.086,-.066,[('t','1','AUS'),('t','2','AUS'),('t','3','AUS')],title='INERTIALPLATTFORM'); p.row(.024,-.066,[('t','EIN','AUS'),('t','HOCH','TIEF')],title='RADARHÖHE'); p.knob(.110,-.070,'KOPPELNAV',('A','B','C','AUTO'),.95)
        p.velcro(.205,-.06,.04,.06); 
    p.face(); p.done(); return p
def lower():
    o,R=P3((0,-.573,-.672),(1,0,0),(0,.185,-.118)); p=Panel('unten',.822,.212,o,R)
    hx=[['0','1','2'],['3','4','5'],['6','7','8'],['9','A','B'],['C','D','E'],['F','–','·']]; fk=[['PROG','VERB','OBJ'],['GPC','ANZ','EIN'],['WEITER','STOPP','RES']]
    p.plate(-.315,0,.178,.200,title='FAHRWERK'); gearlever(p,-.362,-.016)
    p.lamp(-.288,.058,'BUG LI',.026,.0125); p.lamp(-.260,.058,'BUG RE',.026,.0125); p.lamp(-.288,.044,'HECK LI',.026,.0125); p.lamp(-.260,.044,'HECK RE',.026,.0125); p.text(-.274,.0745,'VERRIEGELT',.0048); p.row(-.292,.004,[('t','EIN','AUS'),('t','AUF','ZU',-1)],.034,title='KLAPPEN'); p.row(-.292,-.062,[('c','NOTAUS-\nFAHREN','GESICHERT',-1)],.034); p.knob(-.254,-.066,'DÄMPFER',('1','2','3'),0)
    p.plate(-.130,0,.180,.200,title='RECHNER 1'); keypad(p,-.166,-.010,hx); keypad(p,-.092,.018,fk,kw=.0185); p.row(-.110,-.066,[('t','AKTIV','HALT'),('t','A','B')],.033)
    p.plate(.052,0,.172,.200,title='WARNTAFEL'); p.matrix(.052,.018,[['O₂-DRUCK','KABINEN-\nDRUCK','CO₂','FEUER\nRAUCH'],['TREIBST\nLECK','TANK\nDRUCK','TRIEBW 1','TRIEBW 2'],['TRIEBW 3','HUBTRIEB\nWERKE','RCS\nBUG','RCS\nHECK'],['KREISEL','STERN\nSENSOR','RADAR','RECHNER'],['BUS A','BUS B','BATTERIE','REAKTOR'],['KÜHLKR 1','KÜHLKR 2','HEIZUNG','LUKE'],['STRAHLUNG','STRUKTUR\nTEMP','ANTENNE','FAHRWERK']],.0385,.0128); p.row(.005,-.062,[('n','QUITT','',0),('n','LAMPEN-\nTEST','',0)],guard=False); p.knob(.085,-.066,'HELLIGKEIT',('','','','',''),.3)
    p.plate(.272,0,.250,.200,title='TRIEBWERKE'); p.row(.172,.040,[('c','1','GESICH.',-1),('c','2','GESICH.',-1),('c','3','GESICH.',-1)],.030,title='SCHNELLSCHLUSS',ty=.030); p.row(.278,.040,[('t','SCHARF','AUS'),('t','SCHARF','AUS'),('t','SCHARF','AUS')],.031,title='ZÜNDUNG 1 – 2 – 3'); p.row(.172,-.028,[('t','AUF','ZU'),('t','AUF','ZU'),('t','AUF','ZU'),('t','AUF','ZU')],.031,title='HUBTRIEBWERKE'); p.knob(.312,-.036,'REGELUNG',('HAND','AUTO','LAND'),0); p.button(.364,-.030,'NOT\nAUS',.024,.024,bg=(140,26,18),fg=(240,232,220)); p.text(.300,-.078,'SCHUBVEKTOR NICHT UNTER 0,2 BAR PRÜFEN',.0042); p.text(.190,-.074,'BUG LI   BUG RE   HECK LI   HECK RE',.0042)
    p.face(); p.done(); return p
def gearlever(p,x,y):
    p.rect(x,y,.020,.104,fill=(14,14,14),r=.004,height=-30); p.text(x,y+.0625,'EIN',.0044,'CB'); p.text(x,y-.0625,'AUS',.0044,'CB'); z=p.z(x,y)
    with p.fr(z):
        frame2d(.030,.114,.018,.102,.005,'sw:bezel',o=(x,y,0),r=.004); a=(x,y-.030,0); b=(x,y-.040,.052); g.tube([a,b],.0042,'sw:steel',8); g.lathe([(0,-.007),(.0145,-.007),(.0165,-.0055),(.0165,.0055),(.0145,.007),(0,.007)],None,16,(x,y-.042,.060),(1,0,0),mats=['sw:white','sw:black','sw:black','sw:black','sw:white'])
def lip():
    """glareshield front face: lamps + placards; returns canvases for the three straight segments"""
    pass
def console(sg):
    """horizontal side console and inclined side panel"""
    t=np.radians(9); o,R=P3((sg*.635,-.602,-.035),(cd(t),sg*sd(t),0),(0,0,-1)); p=Panel('konsole%d'%sg,.345,.80,o,R)
    if sg<0:
        p.plate(.0,.165,.330,.130,title='LAGEREGELUNG'); p.row(-.140,.158,[('t','EIN','AUS'),('t','EIN','AUS'),('t','EIN','AUS'),('t','EIN','AUS')],title='BUG'); p.row(.0,.158,[('t','EIN','AUS'),('t','EIN','AUS')],title='MITTE'); p.row(.074,.158,[('t','EIN','AUS'),('t','EIN','AUS'),('t','EIN','AUS')],title='HECK'); p.text(0,.114,'LEINEN 1 – 4  GETRENNT ABSPERREN',.0044)
        p.plate(-.083,.030,.164,.130,title='TREIBSTOFF'); p.row(-.142,.036,[('t','AUF','ZU'),('t','AUF','ZU'),('t','AUF','ZU',-1),('t','AUF','ZU')],title='ABSPERRVENTILE'); p.row(-.142,-.016,[('n','PUMPE 1','AUS'),('n','PUMPE 2','AUS'),('n','QUER','ZU',-1)],guard=False)
        p.plate(.083,.030,.164,.130,title='VERTEILUNG'); p.knob(.045,.030,'MESSUNG',('TANK 1','TANK 2','SUMME'),.6,r=.0125); p.knob(.118,.030,'MISCHUNG',('ARM','NORM','REICH'),0,r=.0125); p.text(.083,-.026,'NUR AM BODEN UMSCHALTEN',.0042)
        p.plate(0,-.110,.330,.130,title='SICHERUNGEN  BUS A'); names=['LAGE 1','LAGE 2','LAGE 3','PUMPE 1','PUMPE 2','VENT 1','VENT 2','HEIZ 1','HEIZ 2','LÜFTER']
        for j in range(3):
            for i in range(10): p.breaker(-.140+i*.031,-.076-j*.029,names[i] if j==0 else str(j*10+i+1),int(rng.random()>.06))
        p.plate(0,-.262,.330,.150,title='TASTATUR HILFSRECHNER'); keypad(p,-.075,-.268,[['Q','W','E','R','T','Z'],['A','S','D','F','G','H'],['Y','X','C','V','B','N'],['1','2','3','4','5','6'],['7','8','9','0','.','–']],.0165,.0165); keypad(p,.075,-.268,[['U','I','O','P'],['J','K','L','Ö'],['M','Ü','Ä','LÖSCH'],['↑','↓','←','→'],['LEER','ESC','STRG','EIN']],.0185,.0165)
    else:
        p.plate(-.0,.165,.330,.130,title='HORCHER  /  AUSSENANTENNE'); p.row(-.140,.158,[('t','EIN','AUS'),('t','FILTER','AUS'),('t','BREIT','SCHMAL',-1)],title='EMPFÄNGER'); p.knob(-.022,.150,'VERSTÄRKUNG',('0','20','40','60','80'),.4,r=.0125); p.knob(.050,.150,'BAND',('RADIO','EIS','GAS','WASSER'),-.55,r=.0125); p.row(.106,.158,[('t','AUF','EIN'),('t','NACHF','FEST')],title='AUSLEGER')
        p.plate(-.083,.030,.164,.130,title='AUSSENLICHT'); p.row(-.142,.036,[('t','EIN','AUS'),('t','EIN','AUS'),('t','EIN','AUS'),('t','EIN','AUS',-1)],title='LANDE   –   POSITION'); p.knob(-.120,-.014,'',('0','','','1'),.4); p.row(-.066,-.014,[('n','LUKE','AUS'),('n','BLITZ','AUS',-1)],guard=False)
        p.plate(.083,.030,.164,.130,title='KAMERAS'); keypad(p,.050,.024,[['BUG','HECK'],['BAUCH','LUKE'],['SCHACHT','ZOOM']],.024,.0175); p.row(.110,.030,[('n','AUF','AB',0),('n','LI','RE',0)],.027,guard=False,title='SCHWENK')
        p.plate(0,-.110,.330,.130,title='TAUCHKAPSEL  „LOT“'); p.row(-.140,-.100,[('c','LÖSEN','GESICH.',-1),('c','LEINE\nKAPPEN','GESICH.',-1)],.034,title=None); p.row(-.062,-.104,[('t','EIN','AUS',-1),('t','EIN','AUS',-1),('t','EIN','AUS',-1)],title='HEIZUNG 1 – 3'); p.meter(.058,-.106,'LEINE','km',('0','5','10','15'),.0,h=.060); p.meter(.094,-.106,'BATT','%',('0','50','100'),.97,h=.060,green=(.4,1)); p.button(.137,-.090,'BEREIT',.026,.014); p.button(.137,-.114,'SCHACHT\nOFFEN',.026,.014)
        p.plate(-.083,-.262,.164,.150,title='PROBENSAMMLER'); p.row(-.142,-.252,[('t','AUF','ZU',-1),('t','AUF','ZU',-1),('t','AUF','ZU',-1),('t','AUF','ZU',-1)],title='KLAPPE 1 – 4'); p.row(-.142,-.306,[('n','SPÜLEN','',0),('n','KÜHLEN','AUS')],guard=False); p.lamp(-.062,-.300,'PROBE',.03,.012); p.lamp(-.062,-.314,'STERIL',.03,.012)
    p.face(); p.done()
    bx=A(sg*.806,-.585,.065); tx=A(sg*.975,-.318,.065); up=tx-bx; H=np.linalg.norm(up); o,R=P3((bx+tx)/2,(0,0,-1) if sg<0 else (0,0,1),up); R_=R; q=Panel('seite%d'%sg,.545,H,o,R)
    if sg<0:
        q.plate(-.135,.075,.255,.150,title='STROMVERSORGUNG'); q.row(-.242,.092,[('t','EIN','AUS'),('t','EIN','AUS'),('t','EIN','AUS')],title='BATTERIE 1 – 3'); q.row(-.132,.092,[('t','A','AUS'),('t','B','AUS'),('t','KOPPEL','AUS',-1)],title='HAUPTBUS'); q.knob(-.034,.088,'BUSWAHL',('A','B','C'),.6); q.row(-.242,.034,[('t','EIN','AUS'),('t','EIN','AUS')],title='WECHSELRICHTER',ty=.026); q.meter(-.160,.036,'','A',('0','40','80'),.45,h=.040,green=(.1,.7)); q.meter(-.128,.036,'','V',('20','28','36'),.52,h=.040,green=(.4,.7)); q.row(-.080,.032,[('t','EIN','AUS'),('t','EIN','AUS')],title='SOLAR',ty=.026)
        q.plate(.137,.075,.255,.150,title='KÜHLUNG'); q.row(.030,.092,[('t','EIN','AUS'),('t','EIN','AUS',-1)],title='KREIS 1 / 2'); q.row(.104,.092,[('t','AUTO','AUS'),('t','AUTO','AUS')],title='RADIATOR'); q.knob(.200,.086,'VORLAUF',('4','8','12','16','20'),.3,r=.0125); q.row(.030,.034,[('t','EIN','AUS'),('t','EIN','AUS'),('t','EIN','AUS')],title='HEIZMATTEN',ty=.026); q.row(.150,.034,[('t','EIN','AUS',-1),('t','EIN','AUS'),('t','EIN','AUS')],title='SCHEIBENHEIZUNG',ty=.026)
        q.plate(0,-.075,.527,.130,title='SICHERUNGEN  BUS B')
        for j in range(3):
            for i in range(16): q.breaker(-.240+i*.032,-.044-j*.030,('FUNK 1','FUNK 2','NAV 1','NAV 2','RADAR','STERN','ANZ 1','ANZ 2','ANZ 3','ANZ 4','ANZ 5','LICHT','KAMERA','LUKE','HORCH','RES')[i] if j==0 else str(j*16+i+1),int(rng.random()>.05))
    else:
        q.plate(-.137,.075,.255,.150,title='LEBENSERHALTUNG'); q.row(-.242,.092,[('t','AUF','ZU'),('t','AUF','ZU'),('t','AUF','ZU',-1)],title='O₂-ZUFUHR'); q.row(-.132,.092,[('t','AUF','ZU'),('t','AUF','ZU',-1)],title='N₂-ZUFUHR'); q.knob(-.044,.086,'KABINENDRUCK',('0,7','0,8','0,9','1,0'),.5,r=.0125); q.row(-.242,.034,[('t','EIN','AUS'),('t','EIN','AUS')],title='WASSER',ty=.026); q.row(-.164,.034,[('t','EIN','AUS'),('t','EIN','AUS'),('t','EIN','AUS',-1)],title='FILTER',ty=.026); q.button(-.045,.030,'SPÜLUNG',.026,.014)
        q.plate(.137,.075,.255,.150,title='LUFTSCHLEUSE'); q.row(.030,.092,[('c','AUSLASS','ZU',-1),('c','LUKE\nAUSSEN','ZU',-1)],.034); q.meter(.110,.080,'SCHLEUSE','bar',('0','.5','1'),.98,h=.050,green=(.8,1)); q.meter(.146,.080,'ANZUG','bar',('0','.2','.4'),.0,h=.050,green=(.6,.9)); q.knob(.206,.086,'DRUCKAUSGL.',('ZU','LANGS','SCHNELL'),-.66,r=.0125); q.row(.030,.030,[('t','EIN','AUS'),('t','EIN','AUS')],title='LICHT',ty=.026); q.button(.210,.028,'LUKE ZU',.028,.014); q.text(.140,.022,'VOR ÖFFNEN DRUCK PRÜFEN',.0046)
        q.plate(-.137,-.075,.255,.130,title='SPRECHSTELLE'); q.knob(-.225,-.075,'FUNK',('','','','',''),.4); q.knob(-.170,-.075,'BORD',('','','','',''),-.2); q.knob(-.115,-.075,'WARNTON',('','','','',''),.1); q.row(-.070,-.070,[('t','SENDEN','AUTO',-1),('t','HELM','LAUTSPR')])
        for i in range(9):
            for j in range(5): q.circ(.075+i*.0085,-.052-j*.0085,.0023,fill=(12,12,12),height=-40)
        q.plate(.213,-.075,.100,.130); q.velcro(.213,-.118,.07,.018)
    q.face(); q.done(); return p,q
def overhead():
    # eyebrow
    a=A(0,.386,-.655);b=A(0,.412,-.500); o,R=P3((a+b)/2,(1,0,0),a-b); R=np.stack([A(1,0,0),nrm(b-a),np.cross(A(1,0,0),nrm(b-a))],1)
    if R[1,2]>0: R=np.stack([A(-1,0,0),nrm(b-a),np.cross(A(-1,0,0),nrm(b-a))],1)
    # text upright for a pilot looking up: panel up = towards the front window's far side (aft edge is 'top')
    R=np.stack([A(1,0,0),nrm(b-a),np.cross(A(1,0,0),nrm(b-a))],1); 
    if (R[:,2]@(-(a+b)/2))<0: R=np.stack([-R[:,0],R[:,1],-R[:,2]],1)
    p=Panel('braue',.80,np.linalg.norm(b-a),(a+b)/2,R)
    p.plate(-.262,0,.255,.145,title='FEUERLÖSCHANLAGE'); p.row(-.365,.006,[('c','KABINE','GESICH.',-1),('c','AVIONIK','GESICH.',-1),('c','ANTRIEB','GESICH.',-1)],.036,title='AUSLÖSEN',ty=.031); p.row(-.244,.006,[('t','PRÜF','AUS',-1),('t','PRÜF','AUS',-1)],title='MELDER'); p.lamp(-.170,.018,'FLASCHE 1\nVOLL',.034,.013); p.lamp(-.170,.002,'FLASCHE 2\nVOLL',.034,.013); p.text(-.262,-.052,'NUR BEI GESCHLOSSENEM HELM AUSLÖSEN',.0048)
    p.plate(0,0,.255,.145,title='INNENLICHT'); [p.knob(-.092+i*.061,-.004,t,('','','','','','',''),a_,r=.0125) for i,(t,a_) in enumerate((('FLUTLICHT',.5),('TAFELN',.9),('ANZEIGEN',.7),('LESELAMPE',-1.4)))]; p.text(0,-.048,'DUNKEL  –  HELL',.0048)
    p.plate(.262,0,.255,.145,title='WARNSYSTEM'); p.row(.158,.006,[('t','EIN','AUS'),('t','LAUT','LEISE'),('t','EIN','AUS')],title='HAUPTALARM'); p.button(.262,.012,'QUITT',.024,.016); p.button(.262,-.014,'SPEICHER',.024,.016); p.row(.300,.006,[('t','A','AUS'),('t','B','AUS'),('t','C','AUS')],title='BORDRECHNER'); p.text(.262,-.052,'FALK SAGT: ERST DENKEN, DANN SCHALTEN',.0048,col=(210,190,140))
    p.face(); p.done(); E=p
    for sg in (-1,1):
        z0,z1=-.14,.90; sl=.1032; i0=A(sg*.505,.415,z0);o0=A(sg*.865,.352,z0); d=nrm(A(0,sl,1)); L=(z1-z0)/d[2]; W=np.linalg.norm(o0-i0); c=(i0+o0)/2+d*L/2; up=nrm(o0-i0)       # text reads for a pilot turning the head outboard: up = outboard edge
        n=np.cross(d,up); n=n if n@(-c)>0 else -n; r=np.cross(up,n); R=np.stack([r,up,n],1); p=Panel('decke%d'%sg,L,W,c,R); s=-1 if r[2]>0 else 1       # s*x>0 = forward
        X=lambda f,w:s*(L/2-f-w/2) # f: distance from forward end
        def pos(f,w): return X(f,w)
        if sg<0:
            x=pos(.008,.25); p.plate(x,.092,.25,.172,title='STROMERZEUGUNG'); p.row(x-.105,.110,[('t','EIN','AUS'),('t','EIN','AUS'),('t','EIN','AUS'),None,('t','AUF','ZU'),('t','AUF','ZU'),('t','AUF','ZU')],.034,title='BRENNSTOFFZELLE 1 – 3         REAKTANT'); p.row(x-.105,.052,[('t','EIN','AUS'),('t','EIN','AUS'),('t','EIN','AUS',-1),('t','EIN','AUS'),('t','EIN','AUS'),('t','EIN','AUS'),('t','EIN','AUS',-1)],.034,title='VERBRAUCHER 1 – 7')
            p.plate(x,-.090,.25,.172,title='REAKTOR'); p.row(x-.100,-.066,[('c','ABSCHALT','GESICH.',-1),('c','TRENNEN','GESICH.',-1)],.040); p.meter(x-.012,-.080,'LEIST','%',('0','50','100'),.62,h=.072,green=(.3,.8)); p.meter(x+.022,-.080,'KERN','×100 K',('0','6','12'),.55,h=.072,green=(.3,.8)); p.meter(x+.056,-.080,'DRUCK','bar',('0','40','80'),.5,h=.072,green=(.3,.8)); p.meter(x+.090,-.080,'DOSIS','µSv/h',('0','20','40'),.18,h=.072,green=(0,.5)); p.row(x-.100,-.130,[('t','AUTO','HAND'),('t','EIN','AUS')],.034)
            f=.266
        else:
            x=pos(.008,.25); p.plate(x,.092,.25,.172,title='ANTENNEN / FUNK'); p.row(x-.105,.110,[('t','EIN','AUS'),('t','EIN','AUS'),('t','EIN','AUS',-1),('t','HOCH','TIEF'),('t','HOCH','TIEF'),('t','AUTO','HAND'),('t','AUTO','HAND')],.034,title='VERSTÄRKER 1 – 7'); p.knob(x-.085,.046,'KANAL',('1','2','3','4','5'),.4,r=.0125); p.knob(x-.020,.046,'MODE',('SPR','DAT','BAKE'),-.6,r=.0125); p.row(x+.040,.050,[('t','EIN','AUS'),('t','EIN','AUS'),('t','EIN','AUS')],title='REKORDER',ty=.026)
            p.plate(x,-.090,.25,.172,title='KRYOTANKS'); [p.meter(x-.100+i*.036,-.076,t,'%',('0','50','100'),v,h=.072,green=(.2,1)) for i,(t,v) in enumerate((('O₂ 1',.88),('O₂ 2',.86),('CH₄ 1',.93),('CH₄ 2',.92),('N₂',.77)))]; p.row(x+.088,-.066,[('t','AUTO','AUS')],.034,title='HEIZER'); p.row(x+.088,-.126,[('t','EIN','AUS')],.034)
            f=.266
        x=pos(f,.32); p.plate(x,.0,.32,.352,title='SICHERUNGEN  '+('BUS C' if sg<0 else 'BUS D'))
        for j in range(9):
            for i in range(9): p.breaker(x-.136+i*.034,.140-j*.036,('PUMPE','VENTIL','HEIZER','LÜFTER','SENSOR','REGLER','LAMPE','RELAIS','RESERVE')[i]+' %d'%(j+1) if j%3==0 else '%s%d%d'%('C' if sg<0 else 'D',j,i+1),int(rng.random()>.04))
        x=pos(f+.330,.20); p.plate(x,.0,.20,.352,title='BELÜFTUNG' if sg<0 else 'PUMPEN'); [p.row(x-.068,.120-k*.070,[('t','EIN','AUS'),('t','EIN','AUS',-1 if k==2 else 1),('t','EIN','AUS'),('t','AUTO','HAND')],.034,title=t) for k,t in enumerate(('BUG','KABINE','SCHLEUSE','AVIONIK','LABOR'))]
        x=pos(f+.538,.225); p.velcro(x-.06,.09,.07,.05); p.velcro(x+.05,.09,.08,.05); p.velcro(x,-.10,.12,.045,'#d9d4c6'); p.plate(x,.0,.21,.075,title=None); p.row(x-.075,.0,[('n','AUF','ZU',-1),('n','AUF','ZU',-1),('n','AUF','ZU',-1),('n','AUF','ZU',-1),('n','AUF','ZU',-1)],.0375,guard=False)
        p.face(); p.done()
    a=A(0,.470,.325);b=A(0,.425,.845); up=nrm(b-a); r=A(1,0,0); n=np.cross(r,up); 
    if n@(-(a+b)/2)<0: r=-r; n=-n
    p=Panel('hinten_oben',.94,np.linalg.norm(b-a),(a+b)/2,np.stack([r,up,n],1),px=1250)
    p.plate(0,.135,.92,.235,title='HAUPTVERTEILER'); 
    for k in range(4): p.row(-.425+k*.222,.180,[('t','EIN','AUS',int(rng.choice([1,1,-1]))) for _ in range(6)],.034,title='GRUPPE %d'%(k+1)); p.row(-.425+k*.222,.100,[('t','EIN','AUS',int(rng.choice([1,1,1,-1]))) for _ in range(6)],.034,title='GRUPPE %d'%(k+5))
    p.plate(-.235,-.125,.45,.24,title='PYROTECHNIK'); p.row(-.40,-.100,[('c','SCHARF','GESICH.',-1),('c','SCHARF','GESICH.',-1),('c','SCHARF','GESICH.',-1),('c','SCHARF','GESICH.',-1),('c','SCHARF','GESICH.',-1),('c','SCHARF','GESICH.',-1)],.066,title='KAPPEN / ABWURF 1 – 6',ty=.036); p.stripes(-.235,-.215,.40,.020)
    p.plate(.235,-.125,.45,.24,title='SICHERUNGEN  HAUPTNETZ'); [[p.breaker(.05+i*.041,-.055-j*.040,'%d%s'%(i+1,'ABCDE'[j]),1) for i in range(10)] for j in range(5)]
    p.face(); p.done(); return E
