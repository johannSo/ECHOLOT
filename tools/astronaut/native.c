// Native helpers: cloth relaxation (XPBD style), UV rasteriser, AO free of any dependency.
// gcc -O3 -march=native -shared -fPIC -fopenmp native.c -o native.so -lm
#include <math.h>
#include <stdlib.h>
#include <string.h>
#define IDX(i,j) (((size_t)(j))*nu+(i))
typedef double D; typedef float R;
static inline void dist(R*a,R*b,R rest,R wa,R wb,R k){
  R dx=b[0]-a[0],dy=b[1]-a[1],dz=b[2]-a[2]; R l=sqrtf(dx*dx+dy*dy+dz*dz)+1e-9f; R w=wa+wb+1e-9f;
  R s=k*(l-rest)/(l*w); R sa=s*wa,sb=s*wb; a[0]+=dx*sa;a[1]+=dy*sa;a[2]+=dz*sa;b[0]-=dx*sb;b[1]-=dy*sb;b[2]-=dz*sb;}
// P: nv*nu*3, periodic in u. B: base surface, NB: outward base normal. ru/rv rest lengths to +u / +v neighbour.
// w: inverse mass (0 = pinned). lo/hi: allowed displacement band along base normal.
void cloth(int nu,int nv,D*Pd,const D*Bd,const D*NBd,const D*rud,const D*rvd,const D*wd,const D*lod,const D*hid,
  int steps,int iters,D pressure,D gravity,D kstretch,D kshear,D kbend,int bspan,D damp,const D*sheard){
  size_t n=(size_t)nu*nv;
  #define CP(nm,src,k) R*nm=malloc(n*k*sizeof(R));for(size_t q=0;q<n*k;q++)nm[q]=(R)src[q];
  CP(P,Pd,3)CP(B,Bd,3)CP(NB,NBd,3)CP(ru,rud,1)CP(rv,rvd,1)CP(w,wd,1)CP(lo,lod,1)CP(hi,hid,1)CP(shear,sheard,1)
 R*V=calloc(n*3,sizeof(R)),*Q=malloc(n*3*sizeof(R));
  for(int s=0;s<steps;s++){
    #pragma omp parallel for
    for(int j=0;j<nv;j++)for(int i=0;i<nu;i++){ size_t a=IDX(i,j); if(w[a]<=0){for(int c=0;c<3;c++)Q[a*3+c]=P[a*3+c];continue;}
      int ip=(i+1)%nu,im=(i+nu-1)%nu,jp=j<nv-1?j+1:j,jm=j>0?j-1:j;
      R*x1=P+3*IDX(ip,j),*x0=P+3*IDX(im,j),*y1=P+3*IDX(i,jp),*y0=P+3*IDX(i,jm);
      R du[3],dv[3]; for(int c=0;c<3;c++){du[c]=x1[c]-x0[c];dv[c]=y1[c]-y0[c];}
      R N[3]={du[1]*dv[2]-du[2]*dv[1],du[2]*dv[0]-du[0]*dv[2],du[0]*dv[1]-du[1]*dv[0]};
      R l=sqrtf(N[0]*N[0]+N[1]*N[1]+N[2]*N[2])+1e-15f; R sg=(N[0]*NB[a*3]+N[1]*NB[a*3+1]+N[2]*NB[a*3+2])<0?-1:1; (void)sg;
      R o=NB[a*3]*N[0]+NB[a*3+1]*N[1]+NB[a*3+2]*N[2]; o=o<0?-1:1;
      for(int c=0;c<3;c++){ R f=pressure*o*N[c]/l; if(c==1)f-=gravity; V[a*3+c]=V[a*3+c]*damp+f; Q[a*3+c]=P[a*3+c]+V[a*3+c]; } }
    for(int it=0;it<iters;it++){
      // red/black rows in parallel for u constraints
      #pragma omp parallel for
      for(int j=0;j<nv;j++){ for(int i=0;i<nu;i++){int ip=(i+1)%nu;size_t a=IDX(i,j),b=IDX(ip,j);dist(Q+3*a,Q+3*b,ru[a],w[a],w[b],kstretch);}
        for(int i=0;i<nu;i++){int ip=(i+bspan)%nu;size_t a=IDX(i,j),b=IDX(ip,j);R r=0;for(int k=0;k<bspan;k++)r+=ru[IDX((i+k)%nu,j)];dist(Q+3*a,Q+3*b,r,w[a],w[b],kbend);} }
      for(int col=0;col<2;col++){
        #pragma omp parallel for
        for(int j=col;j<nv-1;j+=2)for(int i=0;i<nu;i++){ size_t a=IDX(i,j),b=IDX(i,j+1);dist(Q+3*a,Q+3*b,rv[a],w[a],w[b],kstretch);
          int ip=(i+1)%nu; size_t c=IDX(ip,j+1),d=IDX(ip,j); R g=shear?shear[a]:0; R r1=ru[a],r2=rv[a]; R d1=sqrtf((r1+g*r2)*(r1+g*r2)+r2*r2),d2=sqrtf((r1-g*r2)*(r1-g*r2)+r2*r2);
          dist(Q+3*a,Q+3*c,d1,w[a],w[c],kshear);dist(Q+3*d,Q+3*b,d2,w[d],w[b],kshear);} }
      for(int col=0;col<2*bspan;col++){
        #pragma omp parallel for
        for(int j=col;j<nv-bspan;j+=2*bspan)for(int i=0;i<nu;i++){size_t a=IDX(i,j),b=IDX(i,j+bspan);R r=0;for(int k=0;k<bspan;k++)r+=rv[IDX(i,j+k)];dist(Q+3*a,Q+3*b,r,w[a],w[b],kbend);} }
      #pragma omp parallel for
      for(size_t a=0;a<n;a++)if(w[a]>0){ R d=0;for(int c=0;c<3;c++)d+=(Q[a*3+c]-B[a*3+c])*NB[a*3+c]; R t=d<lo[a]?lo[a]:(d>hi[a]?hi[a]:d); if(t!=d)for(int c=0;c<3;c++)Q[a*3+c]+=(t-d)*NB[a*3+c]; }
    }
    #pragma omp parallel for
    for(size_t a=0;a<n*3;a++){V[a]=Q[a]-P[a];P[a]=Q[a];}
  }
  for(size_t q=0;q<n*3;q++)Pd[q]=P[q]; free(V);free(Q);free(P);free(B);free(NB);free(ru);free(rv);free(w);free(lo);free(hi);free(shear);
}
// Rasterise triangles in UV space. uv: nt*3*2 in pixels. out: tri index, bary (W*H*3). conservative by eps.
void raster(int W,int H,int nt,const D*uv,int*tri,float*bary){
  for(size_t i=0;i<(size_t)W*H;i++)tri[i]=-1; float*best=malloc(sizeof(float)*W*H); for(size_t i=0;i<(size_t)W*H;i++)best[i]=-1e9f;
  for(int t=0;t<nt;t++){ const D*a=uv+t*6,*b=a+2,*c=a+4; D area=(b[0]-a[0])*(c[1]-a[1])-(b[1]-a[1])*(c[0]-a[0]); if(fabs(area)<1e-9)continue;
    D xm=fmin(a[0],fmin(b[0],c[0]))-1.5,xM=fmax(a[0],fmax(b[0],c[0]))+1.5,ym=fmin(a[1],fmin(b[1],c[1]))-1.5,yM=fmax(a[1],fmax(b[1],c[1]))+1.5;
    int x0=xm<0?0:(int)xm,x1=xM>W-1?W-1:(int)xM,y0=ym<0?0:(int)ym,y1=yM>H-1?H-1:(int)yM;
    D la=hypot(c[0]-b[0],c[1]-b[1]),lb=hypot(a[0]-c[0],a[1]-c[1]),lc=hypot(b[0]-a[0],b[1]-a[1]);
    for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++){ D px=x+.5,py=y+.5;
      D w0=((b[0]-px)*(c[1]-py)-(b[1]-py)*(c[0]-px))/area,w1=((c[0]-px)*(a[1]-py)-(c[1]-py)*(a[0]-px))/area,w2=1-w0-w1;
      D m=fmin(w0*fabs(area)/la,fmin(w1*fabs(area)/lb,w2*fabs(area)/lc)); // px distance to edge
      if(m<-1.2)continue; size_t k=(size_t)y*W+x; if(m>best[k]){ if(best[k]>0&&m>0)continue; best[k]=m;tri[k]=t;bary[k*3]=w0;bary[k*3+1]=w1;bary[k*3+2]=w2;} } }
  free(best);
}
// bilinear sample of grid (nv rows, nu cols, ch channels); pu,pv in grid units; periodic u if per
void bilin(int nu,int nv,int ch,const D*G,size_t n,const D*pu,const D*pv,int per,D*out){
  #pragma omp parallel for
  for(size_t k=0;k<n;k++){ D x=pu[k],y=pv[k]; if(y<0)y=0;if(y>nv-1)y=nv-1; int j=(int)y; if(j>nv-2)j=nv-2; D fy=y-j; int i=(int)floor(x); D fx=x-i; int i1=i+1;
    if(per){i=((i%nu)+nu)%nu;i1=((i1%nu)+nu)%nu;}else{ if(i<0){i=0;} if(i>nu-1)i=nu-1; if(i1<0)i1=0; if(i1>nu-1)i1=nu-1;}
    for(int c=0;c<ch;c++)out[k*ch+c]=(G[((size_t)j*nu+i)*ch+c]*(1-fx)+G[((size_t)j*nu+i1)*ch+c]*fx)*(1-fy)+(G[((size_t)(j+1)*nu+i)*ch+c]*(1-fx)+G[((size_t)(j+1)*nu+i1)*ch+c]*fx)*fy; }
}
static inline unsigned hsh(int x,int y,int z,unsigned s){unsigned h=(unsigned)x*374761393u+(unsigned)y*668265263u+(unsigned)z*2147483647u*3u+s*1274126177u;h=(h^(h>>13))*1274126177u;return h^(h>>16);}
static inline D r01(unsigned h){return (h&0xffffff)/(D)0xffffff;}
// value-noise fbm in 3D
void fbm(size_t n,const D*p,D freq,int oct,D gain,unsigned seed,float*out){
  #pragma omp parallel for
  for(size_t k=0;k<n;k++){ D s=0,a=1,t=0,f=freq; for(int o=0;o<oct;o++){ D x=p[k*3]*f+o*17.3,y=p[k*3+1]*f+o*5.7,z=p[k*3+2]*f+o*9.1; int X=floor(x),Y=floor(y),Z=floor(z); D u=x-X,v=y-Y,w=z-Z; u=u*u*u*(u*(u*6-15)+10);v=v*v*v*(v*(v*6-15)+10);w=w*w*w*(w*(w*6-15)+10);
      D r=0; for(int i=0;i<8;i++){int dx=i&1,dy=(i>>1)&1,dz=i>>2; r+=r01(hsh(X+dx,Y+dy,Z+dz,seed+o))*(dx?u:1-u)*(dy?v:1-v)*(dz?w:1-w);} s+=a*r;t+=a;a*=gain;f*=2.03;} out[k]=s/t; }
}
// worley F1,F2 and cell id
void worley(size_t n,const D*p,D freq,unsigned seed,float*f1,float*f2,float*id){
  #pragma omp parallel for
  for(size_t k=0;k<n;k++){ D x=p[k*3]*freq,y=p[k*3+1]*freq,z=p[k*3+2]*freq; int X=floor(x),Y=floor(y),Z=floor(z); D b1=1e9,b2=1e9; unsigned bi=0;
    for(int c=-1;c<2;c++)for(int b=-1;b<2;b++)for(int a=-1;a<2;a++){ unsigned h=hsh(X+a,Y+b,Z+c,seed); D qx=X+a+r01(h)-x,qy=Y+b+r01(h*2654435761u+77)-y,qz=Z+c+r01(h*3266489917u+13)-z; D d=qx*qx+qy*qy+qz*qz; if(d<b1){b2=b1;b1=d;bi=h;}else if(d<b2)b2=d;}
    f1[k]=sqrt(b1);f2[k]=sqrt(b2);if(id)id[k]=r01(bi*668265263u+5); }
}
