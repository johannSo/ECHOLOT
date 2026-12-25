"""Panel atlas painter: canvases measured in metres, legends, swatches, wear. All drawings are procedural."""
import numpy as np, os
from PIL import Image,ImageDraw,ImageFont,ImageFilter
from scipy.ndimage import gaussian_filter,zoom
from kit import *
import kit
S=4096; PX=1900; SS=2; FD=os.path.join(os.path.dirname(os.path.abspath(__file__)),'../../node_modules/@fontsource/')
FN={'C':'barlow-condensed/files/barlow-condensed-latin-600-normal.woff2','CB':'barlow-condensed/files/barlow-condensed-latin-700-normal.woff2','CM':'barlow-condensed/files/barlow-condensed-latin-500-normal.woff2','M':'b612-mono/files/b612-mono-latin-400-normal.woff2','MB':'b612-mono/files/b612-mono-latin-700-normal.woff2'}
_f={}
def font(n,px): 
    k=(n,int(round(px))); 
    if k not in _f: _f[k]=ImageFont.truetype(FD+FN[n],k[1])
    return _f[k]
rng=np.random.default_rng(7)
def fbm(n,lo,oct=6,seed=0,g=.55):
    r=np.random.default_rng(seed); f=np.fft.fftfreq(n)*n; k=np.hypot(*np.meshgrid(f,f)); a=np.where(k>0,1/np.maximum(k,lo)**1.6,0); o=np.fft.ifft2(np.fft.fft2(r.standard_normal((n,n)))*a).real; return ((o-o.mean())/o.std()).astype(np.float32)
N1=fbm(2048,8,8,1); N2=fbm(2048,64,5,2); GR=np.random.default_rng(3).standard_normal((2048,2048)).astype(np.float32); BR=gaussian_filter(np.random.default_rng(4).standard_normal((2048,2048)).astype(np.float32),(.4,24),mode='wrap'); BR/=BR.std()
def scr(n=2048,k=1500,seed=5):
    im=Image.new('L',(n,n)); d=ImageDraw.Draw(im); r=np.random.default_rng(seed)
    for _ in range(k): x,y=r.random(2)*n; a=r.normal(0,.9); l=r.exponential(38)+6; d.line([x,y,x+np.cos(a)*l,y+np.sin(a)*l],fill=int(r.integers(30,200)),width=1)
    return np.asarray(im,np.float32)/255
SC=scr()
def tile(a,h,w,oy,ox): return a[np.ix_((np.arange(h)+oy)%a.shape[0],(np.arange(w)+ox)%a.shape[1])]
class Atlas:
    def __init__(s): s.base=np.zeros((S,S,3),np.float32)+90; s.leg=np.zeros((S,S),np.float32); s.rough=np.full((S,S),.6,np.float32); s.metal=np.zeros((S,S),np.float32); s.h=np.zeros((S,S),np.float32); s.sky=[(0,0,S)]
    def alloc(s,w,h,pad=6):
        w+=pad;h+=pad; best=None
        for i,(x,y,_) in enumerate(s.sky):
            if x+w>S: continue
            my=0;r=w;j=i
            while r>0 and j<len(s.sky): my=max(my,s.sky[j][1]); r-=s.sky[j][2]; j+=1
            if my+h<=S and (best is None or (my+h,x)<best[:2]): best=(my+h,x,my)
        if best is None: raise SystemExit('atlas full %dx%d'%(w,h))
        t,x,y=best; new=[]
        for (a,b,c) in s.sky:
            if a+c<=x or a>=x+w: new.append((a,b,c)); continue
            if a<x: new.append((a,b,x-a))
            if a+c>x+w: new.append((x+w,b,a+c-x-w))
        new.append((x,t,w)); new.sort(); s.sky=new; return x+pad//2,y+pad//2
    def use(s): return sum((y)*w for x,y,w in s.sky)/S/S
AT=Atlas()
def swatch(name,rgb,rough,metal,size=96,noise=2.,brush=0,scratch=.0,rn=.05,grain=1.5,edge=0,fn=None,hfn=None):
    x,y=AT.alloc(size+8,size+8); n=size+8; o=rng.integers(0,2048,2); n1=tile(N1,n,n,*o); n2=tile(N2,n,n,*o); b=np.array(rgb,np.float32)+ (n1*noise+tile(GR,n,n,*o)*grain)[...,None]
    if brush: b+=(tile(BR,n,n,*o)*brush)[...,None]
    sc=tile(SC,n,n,*o); b+=(sc*scratch*255)[...,None]
    r=rough+n1*rn+n2*rn*.5-sc*.1; h=np.zeros((n,n),np.float32)
    if fn is not None: b,r=fn(b,r)
    if hfn is not None: h=hfn(n)
    AT.base[y:y+n,x:x+n]=b; AT.rough[y:y+n,x:x+n]=r; AT.metal[y:y+n,x:x+n]=metal; AT.h[y:y+n,x:x+n]=h; kit.SW[name]=(x+4,y+4,size)
LEG=(226,222,208); PG=(101,107,109); DG=(56,59,61)
class Canvas:
    """drawing surface in metres (x right, y up, origin centre)"""
    def __init__(s,w,h,px=PX,bg=PG,rough=.62,metal=0.,wear=1.,name=None):
        s.w,s.h,s.px=w,h,px; s.W,s.H=int(round(w*px)),int(round(h*px)); s.x0,s.y0=AT.alloc(s.W,s.H); k=SS; z=(s.W*k,s.H*k); s.sz=z; s.wear=wear; s.name=name; s.r0,s.m0=rough,metal
        s.i=Image.new('RGB',z,tuple(int(c) for c in bg)); s.d=ImageDraw.Draw(s.i); s.l=Image.new('L',z); s.ld=ImageDraw.Draw(s.l); s.r=Image.new('L',z,int(rough*255)); s.rd=ImageDraw.Draw(s.r); s.m=Image.new('L',z,int(metal*255)); s.md=ImageDraw.Draw(s.m); s.hh=Image.new('L',z,128); s.hd=ImageDraw.Draw(s.hh); s.ao=Image.new('L',z,255); s.ad=ImageDraw.Draw(s.ao); s.post=[]
    def P(s,x,y): return ((x+s.w/2)*s.px*SS,(s.h/2-y)*s.px*SS)
    def K(s,v): return v*s.px*SS
    def uv(s,x,y): return (s.x0+(x+s.w/2)*s.px,s.y0+(s.h/2-y)*s.px)
    def R(s,x,y,w,h): a=s.P(x-w/2,y+h/2);b=s.P(x+w/2,y-h/2); return [a[0],a[1],b[0],b[1]]
    def rect(s,x,y,w,h,fill=None,line=None,lw=.0005,r=0,rough=None,metal=None,height=None,leg=0):
        q=s.R(x,y,w,h); k=dict(radius=s.K(r)); wd=max(1,int(round(s.K(lw))))
        if fill is not None: s.d.rounded_rectangle(q,fill=fill,**k); s.ld.rounded_rectangle(q,fill=leg,**k)
        if line is not None: s.d.rounded_rectangle(q,outline=line,width=wd,**k)
        if line is not None and leg: s.ld.rounded_rectangle(q,outline=leg,width=wd,**k)
        if rough is not None: s.rd.rounded_rectangle(q,fill=int(rough*255),**k)
        if metal is not None: s.md.rounded_rectangle(q,fill=int(metal*255),**k)
        if height is not None: s.hd.rounded_rectangle(q,fill=128+height,**k)
    def circ(s,x,y,r,fill=None,line=None,lw=.0004,rough=None,metal=None,height=None,leg=0):
        q=s.R(x,y,2*r,2*r); wd=max(1,int(round(s.K(lw))))
        if fill is not None: s.d.ellipse(q,fill=fill)
        if line is not None: s.d.ellipse(q,outline=line,width=wd)
        if line is not None and leg: s.ld.ellipse(q,outline=leg,width=wd)
        if rough is not None: s.rd.ellipse(q,fill=int(rough*255))
        if metal is not None: s.md.ellipse(q,fill=int(metal*255))
        if height is not None: s.hd.ellipse(q,fill=128+height)
    def line(s,pts,col=LEG,lw=.00045,leg=200):
        q=[s.P(*p) for p in pts]; w=max(1,int(round(s.K(lw)))); s.d.line(q,fill=col,width=w,joint='curve')
        if leg: s.ld.line(q,fill=leg,width=w,joint='curve')
    def text(s,x,y,t,size=.0036,f='C',col=LEG,anchor='mm',leg=255,sp=1.0):
        t=t.replace('₂','2').replace('₄','4')
        """size = font size in metres; multi-line with \\n"""
        ls=t.split('\n'); n=len(ls); F=font(f,s.K(size))
        for i,q in enumerate(ls):
            X,Y=s.P(x,y+((n-1)/2-i)*size*.95*sp); s.d.text((X,Y),q,font=F,fill=col,anchor=anchor)
            if leg: s.ld.text((X,Y),q,font=F,fill=leg,anchor=anchor)
    def tw(s,t,size,f='C'): return max(font(f,s.K(size)).getlength(q) for q in t.split('\n'))/s.px/SS
    def bracket(s,x0,x1,y,title,size=.0050,drop=.004):
        w=s.tw(title,size)+.004; m=(x0+x1)/2
        if w<x1-x0-.004: s.line([(x0,y-drop),(x0,y),(m-w/2,y)]); s.line([(m+w/2,y),(x1,y),(x1,y-drop)]); s.text(m,y,title,size)
        else: s.line([(x0,y-drop),(x0,y),(x1,y),(x1,y-drop)]); s.text(m,y+size*.62,title,size)
    def screw(s,x,y,r=.0032,kind=0,col=(150,152,150)):
        s.shade(x,y,r*1.6,r*1.6,.55); s.circ(x,y,r*1.18,fill=(40,42,43),height=-26); s.circ(x,y,r,fill=col,rough=.38,metal=.9,height=22); s.circ(x,y,r*.72,fill=tuple(int(c*1.08) for c in col),height=34)
        a=rng.random()*3.1416
        if kind==0:   # hex socket
            q=[s.P(x+np.cos(a+k*np.pi/3)*r*.42,y+np.sin(a+k*np.pi/3)*r*.42) for k in range(6)]; s.d.polygon(q,fill=(22,22,22)); s.hd.polygon(q,fill=70)
        else:         # cross / quarter-turn
            for b in (a,a+np.pi/2) if kind==1 else (a,):
                q=[s.P(x+np.cos(b)*r*.75,y+np.sin(b)*r*.75),s.P(x-np.cos(b)*r*.75,y-np.sin(b)*r*.75)]; s.d.line(q,fill=(26,26,26),width=int(s.K(r*.26))); s.hd.line(q,fill=76,width=int(s.K(r*.26)))
    def shade(s,x,y,rx,ry,k=.6): s.ad.ellipse(s.R(x,y,2*rx,2*ry),fill=int(255*k))
    def shader(s,x,y,w,h,k=.6): s.ad.rounded_rectangle(s.R(x,y,w,h),radius=s.K(min(.003,min(w,h)*.3)),fill=int(255*k))
    def unshade(s,x,y,w,h): s.ad.rectangle(s.R(x,y,w,h),fill=255)
    def stripes(s,x,y,w,h,a=(214,166,30),b=(28,28,26),n=.012,leg=0):
        lay=Image.new('RGB',s.sz,a); d=ImageDraw.Draw(lay); p=s.K(n); X0,Y0,X1,Y1=s.R(x,y,w,h); t=X0-(Y1-Y0)*2
        while t<X1+p: d.polygon([(t,Y1),(t+p/2,Y1),(t+p/2+(Y1-Y0),Y0),(t+(Y1-Y0),Y0)],fill=b); t+=p
        mk=Image.new("L",s.sz); ImageDraw.Draw(mk).rectangle([X0,Y0,X1,Y1],fill=255); s.i.paste(lay,(0,0),mk)
    def image(s,im,x,y,w,h):
        q=[int(v) for v in s.R(x,y,w,h)]; s.i.paste(im.resize((q[2]-q[0],q[3]-q[1]),Image.LANCZOS),(q[0],q[1])); s.ld.rectangle(q,fill=0)
    def done(s):
        for fn in s.post: fn(s)
        ds=lambda im:np.asarray(im.resize((s.W,s.H),Image.BOX),np.float32); b=ds(s.i); l=ds(s.l)/255; r=ds(s.r)/255; m=ds(s.m)/255; h=(ds(s.hh)-128)/64
        ao=ds(s.ao.filter(ImageFilter.GaussianBlur(s.K(.0022))))/255; o=rng.integers(0,2048,2); H,W=s.H,s.W; n1=tile(N1,H,W,*o); n2=tile(N2,H,W,*o); g=tile(GR,H,W,*o); sc=tile(SC,H,W,*o)
        w=s.wear; k=1+w*(.018*n1+.012*n2)
        # rim: worn edge brighter, dust
        yy,xx=np.mgrid[0:H,0:W]; e=np.minimum(np.minimum(xx,W-1-xx),np.minimum(yy,H-1-yy))/s.px; rim=np.exp(-e/.0011)*np.clip(.55+.5*n2,0,1)*w
        b=b*k[...,None]*(.25+.75*ao)[...,None]+(g*1.3*w)[...,None]+(rim*34)[...,None]+(sc*np.clip(n1-.4,0,2)*26*w)[...,None]*np.array([1,.99,.96])
        r=np.clip(r+w*(.045*n1+.03*n2)-sc*.10*w-rim*.12,.08,1); a=AT; sl=np.s_[s.y0:s.y0+H,s.x0:s.x0+W]; a.base[sl]=b; a.leg[sl]=l; a.rough[sl]=r; a.metal[sl]=np.clip(m+rim*.35,0,1); a.h[sl]=h+g*.01*w
        # bleed 2 px
        for t in (a.base,a.leg,a.rough,a.metal,a.h):
            for q in (1,2):
                t[s.y0-q,s.x0:s.x0+W]=t[s.y0,s.x0:s.x0+W]; t[min(S-1,s.y0+H-1+q),s.x0:s.x0+W]=t[s.y0+H-1,s.x0:s.x0+W]
            for q in (1,2): t[s.y0-2:s.y0+H+2,s.x0-q]=t[s.y0-2:s.y0+H+2,s.x0]; t[s.y0-2:s.y0+H+2,min(S-1,s.x0+W-1+q)]=t[s.y0-2:s.y0+H+2,s.x0+W-1]
        del s.i,s.l,s.r,s.m,s.hh,s.ao,s.d,s.ld,s.rd,s.md,s.hd,s.ad
def swatches():
    swatch('grey',PG,.6,0,128); swatch('bezel',(62,65,67),.55,0,160,noise=2.5,scratch=.03); swatch('black',(24,24,25),.45,0,128,noise=1.5); swatch('rubber',(20,20,21),.82,0,96,noise=1); swatch('knob',(118,121,120),.5,0,96)
    swatch('chrome',(196,195,190),.24,1,112,noise=3,brush=3,scratch=.06); swatch('alu',(168,169,168),.40,1,512,noise=4,brush=5,scratch=.12,rn=.05); swatch('olive',(143,128,82),.42,1,256,noise=7,brush=3,scratch=.1); swatch('steel',(120,121,120),.34,1,160,noise=4,brush=4,scratch=.1)
    swatch('white',(205,203,194),.55,0,96); swatch('beige',(172,168,154),.6,0,160,noise=3,scratch=.05); swatch('red',(150,34,24),.42,0,96); swatch('orange',(206,98,28),.5,0,96); swatch('yellow',(205,164,38),.5,0,96); swatch('blue',(34,66,128),.45,0,128,scratch=.05); swatch('green',(52,92,66),.5,0,64)
    swatch('brass',(186,146,84),.27,1,256,noise=3,brush=1,scratch=.0,grain=.4,rn=.03); swatch('glassdark',(12,14,16),.12,0,64,noise=.4,grain=.3); swatch('paper',(214,208,192),.8,0,96); swatch('kapton',(176,104,22),.28,.35,96,noise=6); swatch('dark',(9,9,10),.9,0,64,noise=.4,grain=.4); swatch('copper',(170,96,60),.35,1,64); swatch('string',(196,186,160),.9,0,64)
def save(W):
    b=np.clip(AT.base,0,255).astype(np.uint8); a=np.clip(255-190*AT.leg,0,255).astype(np.uint8); Image.fromarray(np.dstack([b,a]),'RGBA').save(W+'/panel_base.png',compress_level=1); Image.fromarray(b).save(W+'/panel_rgb.png',compress_level=1)
    dn=lambda x:np.asarray(Image.fromarray(x).resize((S//2,S//2),Image.BOX)); o=np.dstack([np.full((S//2,S//2),255,np.uint8),(np.clip(dn(AT.rough),.04,1)*255).astype(np.uint8),(np.clip(dn(AT.metal),0,1)*255).astype(np.uint8)]); Image.fromarray(o).save(W+'/panel_orm.png',compress_level=1)
    h=gaussian_filter(AT.h,.7)*1.5; gy,gx=np.gradient(h); n=np.dstack([-gx,gy,np.ones_like(h)]); n/=np.linalg.norm(n,axis=2,keepdims=True); q=np.asarray(Image.fromarray(((n*.5+.5)*255).astype(np.uint8)).resize((S//2,S//2),Image.BOX)); Image.fromarray(q).save(W+'/panel_normal.png',compress_level=1); print('atlas use %.2f'%AT.use())
