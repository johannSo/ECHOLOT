"""Englische Beschriftung des Cockpit-Atlas: derselbe Maler wie build.py, nur die Wörter werden beim Zeichnen übersetzt.
Belegung, Zufallsfolge und Gebrauchsspuren bleiben gleich, die UVs von cockpit.glb gelten weiter.
usage: labels_en.py <work> [de]   (python mit bpy, numpy, scipy, pillow)
schreibt <work>/panel_base.png (4096², Alpha = Leuchtmaske) und .webp wie export.py; mit "de" entsteht genau die ausgelieferte deutsche Fassung.
Schlüssel in labels_en.json: Text, "Schild|Text", "Pult|Text" oder "Pult|Schild|Text" (das Genaueste gewinnt)."""
import sys,os,json; D=os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0,D)
import atlas; from atlas import Canvas; from PIL import Image
W=sys.argv[1]; os.makedirs(W,exist_ok=True); DE='de' in sys.argv[2:]; T={} if DE else json.load(open(D+'/labels_en.json')); LOG=[]; CTX=['']; WIDE=[0]
_text,_tw,_br=Canvas.text,Canvas.tw,Canvas.bracket
def tr(c,t):
    s={.044:'Leuchttaster',.1:'Hebelschild'}.get(round(c.w,4),CTX[0]) if c.name is None else CTX[0]
    for k in (f'{c.name}|{s}|{t}',f'{c.name}|{t}',f'{s}|{t}',t):
        if k in T: return T[k]
    return t
def tw(s,t,size,f='C'): return _tw(s,tr(s,t),size,f)      # Kappen und Lampen passen ihre Schriftgröße dem englischen Wort an
def text(s,x,y,t,size=.0036,f='C',**k):
    e=tr(s,t); a,b=_tw(s,t,size,f),_tw(s,e,size,f); z=size
    if e!=t:                                              # freie Beschriftung: nicht breiter als der deutsche Platz, kurze Wörter bis 3,1 Geviert
        fit=s.name is None and s.w<.045
        if not fit: z=size*min(1,max(a*1.06,3.1*size,WIDE[0] if f=='CB' else 0,s.w*.88 if s.name is None and abs(x)<.004 and k.get('anchor','mm')=='mm' else 0)/b)
    LOG.append((s.name,CTX[0],t,e,round(size,5),round(z/size,2))); return _text(s,x,y,e,z,f,**k)
def bracket(s,x0,x1,y,title,size=.0050,drop=.004): 
    e=tr(s,title); size*=min(1,(x1-x0+.006)/_tw(s,e,size)) if e!=title else 1; return _br(s,x0,x1,y,e,size,drop)
Canvas.text,Canvas.tw,Canvas.bracket=text,tw,bracket
import parts; _plate,_row=parts.Panel.plate,parts.Panel.row
def plate(s,x,y,w,*a,title=None,**k):
    CTX[0]=title or ''; WIDE[0]=w-.026      # Schildtitel dürfen die Breite zwischen den Schrauben nutzen
    try: return _plate(s,x,y,w,*a,title=title,**k)
    finally: WIDE[0]=0
def row(s,x,y,items,*a,title=None,**k):
    o=CTX[0]; CTX[0]=title or o
    try: return _row(s,x,y,items,*a,title=title,**k)
    finally: CTX[0]=o
parts.Panel.plate,parts.Panel.row=plate,row
src=open(D+'/build.py').read(); src=src[:src.index('save(W);')]+'save(W)'; sys.argv=[D+'/build.py',W]; exec(compile(src,D+'/build.py','exec'),{'__file__':D+'/build.py','__name__':'build'})
json.dump(LOG,open(W+'/labels.json','w'),ensure_ascii=False,indent=0)
Image.open(W+'/panel_base.png').save(W+'/panel_base.webp',quality=94,method=6,exact=True); print('labels',len(LOG),'webp',os.path.getsize(W+'/panel_base.webp'))
