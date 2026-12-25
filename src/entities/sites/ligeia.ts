import { BufferAttribute, BufferGeometry, CustomBlending, Mesh, OneFactor, OneMinusSrcAlphaFactor, ShaderMaterial, Vector2, Vector3, Vector4 } from 'three';
import { rng, TitFilm } from '../creatures';
import { damp } from '../../core/math';
import { LAMP_GLSL, NOISE_GLSL, U } from '../../render/shared';
import { SQ, SQUALL_GLSL } from '../../render/squall';
import { type RockItem, SiteBase, SKYMAP_GLSL, SkyMap } from './common';

/** Ligeia Mare: spiegelglattes Methan an einem flachen Ufer aus Eiskieseln, darauf die Filmtreiber */
/** Mitte des Films: 14 m vor der Uferkante */ const FX = 71, FZ = -50, SW: { dir: Vector2; length: number; amp: number; speed: number }[] = [{ dir: new Vector2(0.86, 0.51), length: 6.2, amp: 0.0045, speed: 1.15 }, { dir: new Vector2(0.4, 0.917), length: 2.7, amp: 0.0016, speed: 0.76 }, { dir: new Vector2(-0.35, 0.937), length: 1.3, amp: 0.0006, speed: 0.53 }];
export default class Ligeia extends SiteBase {
  private film: TitFilm | null = null; private sky: SkyMap | null = null; private on = false; private k = 0; private u: Record<string, { value: any }> = {};
  private big: { x: number; z: number; r: number }[] = [];
  api = { /** Platz p (wahr) im Umkreis r frei von großen Blöcken? */ free: (p: Vector3, r: number) => { this.toLocal(p, _c); return !this.big.some((q) => Math.hypot(q.x - _c.x, q.z - _c.z) < r + q.r); }, /** Langzeitmessung: Film und Flüssigkeit kräuseln sich im beschleunigten Takt */ measure: (on: boolean) => { this.on = on; } };
  clear() { this.film?.dispose(); this.film = null; this.sky = null; this.on = false; this.k = 0; super.clear(); }
  async build() {
    const f = this.T!.field, R = this.T!.R, sea = f.seaLevel ?? -950, y0 = this.toLocal(_a.copy(this.origin).setLength(R + sea), _b).y; const seaY = (x: number, z: number) => y0 - (x * x + z * z) / (2 * (R + sea));
    // Uferlinie auf dem Weg vom Landeplatz: dort steht man mit den Sohlen gerade im Methan
    let sx = 60, sz = -40; for (let k = 0.3; k < 1.5; k += 0.004) { const x = 60 * k, z = -40 * k; if (this.ground(x, z) < y0 - 0.02) { sx = x; sz = z; break; } }
    this.sky = this.own(new SkyMap(this.g, this)); await this.sea(y0, seaY);
    const m = (this.film = await TitFilm.load(this.g.assets.base + 'creatures/', this.g.assets.gltf, { count: 6, radius: 7, minSize: 2.5, maxSize: 11, swell: SW, drift: new Vector2(0.02, 0.008) })); m.object.position.set(FX, (this.fy = seaY(FX, FZ)), FZ); this.root.add(m.object); m.object.traverse((o) => { o.castShadow = false; o.renderOrder = 8; });
    // Eiskiesel: Nester am Spülsaum, einzelne große Blöcke, einige halb im Methan
    const r = rng(12), items: RockItem[] = [], cl = (x: number, z: number) => 0.5 + 0.5 * Math.sin(x * 0.21 + 2 * Math.sin(z * 0.13)) * Math.sin(z * 0.27 + 1.5 * Math.sin(x * 0.11)); for (let i = 0; i < 16000 && items.length < 620; i++) {
      const v = r() < 0.6, x = v ? sx + (r() + r() - 1) * 22 : 20 + 95 * r(), z = v ? sz + (r() + r() - 1) * 22 : 25 - 105 * r(), h = this.ground(x, z) - y0; if (h < -0.35 || h > 0.9) continue; const band = Math.exp(-(((h - 0.1) / 0.3) ** 2)), q = r(); if (r() > (0.12 + 0.88 * band) * (0.12 + cl(x, z) ** 2)) continue; const size = 0.05 + 0.19 * q ** 2.2 + (q > 0.965 ? 0.35 + 0.5 * r() : 0); if (Math.hypot(x - sx, z - sz) < 1.3 + size && size > 0.12) continue; items.push({ x, z, size, rot: r() * 6.28, v: Math.floor(r() * 8), sink: 0.18 + 0.22 * r(), squash: 0.6 + 0.3 * r() }); }
    await this.rockField({ glb: 'props/titan_cobbles.glb', items, hiFrom: 0.3, solidFrom: 0.42, name: 'eiskiesel', mat: { tint: 0.85, dust: 0.45, gain: 1.05, foot: 0.03 } });
    this.big = items.filter((i) => i.size > 0.3).map((i) => ({ x: i.x, z: i.z, r: i.size * 0.6 })); this.setAnchor('landing', 0, 0); this.setAnchor('shore', sx, sz); this.setAnchorAt('film', FX, seaY(FX, FZ) + 0.15, FZ);
  }
  /** Fläche als Fächer um den Uferpunkt: fein am Spieler, bis 45 km. Tiefe je Punkt aus dem Gelände */
  private async sea(y0: number, seaY: (x: number, z: number) => number) {
    const CX = 72, CZ = -50, NS = 168, rad: number[] = [0]; for (let r = 0.9; r < 45000; r *= r < 60 ? 1.045 : r < 1500 ? 1.075 : 1.16) rad.push(r); rad.push(45000); const n = rad.length * (NS + 1), P = new Float32Array(n * 3), D = new Float32Array(n), I: number[] = []; let t = performance.now();
    for (let j = 0, i = 0; j < rad.length; j++) for (let k = 0; k <= NS; k++, i++) { const a = (k / NS) * Math.PI * 2, x = CX + Math.cos(a) * rad[j], z = CZ + Math.sin(a) * rad[j], y = seaY(x, z); P[i * 3] = x; P[i * 3 + 1] = y; P[i * 3 + 2] = z; if (k === NS) D[i] = D[i - NS]; else if (j === 0 && k) D[i] = D[0]; else D[i] = y - this.ground(x, z);
      if (j && k) { const v = i, q = [D[v], D[v - 1], D[v - NS - 1], D[v - NS - 2]]; if (Math.max(...q) > (rad[j] < 80 ? -0.4 : -4)) I.push(v - NS - 2, v, v - 1, v - NS - 2, v - NS - 1, v); } if (performance.now() - t > 7) { await new Promise((q) => setTimeout(q, 0)); t = performance.now(); if (!this.T) return; } }
    const g = this.own(new BufferGeometry()); g.setAttribute('position', new BufferAttribute(P, 3)); g.setAttribute('aD', new BufferAttribute(D, 1)); g.setIndex(I); g.computeBoundingSphere();
    this.u = { uT: { value: 0 }, uSw: { value: SW.map((s) => new Vector4(s.dir.x, s.dir.y, s.length, s.amp)) }, uSp: { value: SW.map((s) => s.speed) }, uF: { value: new Vector3(FX, FZ, 0) }, ...this.sky!.u, uBeat: { value: 0 }, ...SQ, uSt: { value: ST }, uWd: { value: new Vector2(1, 0) } };
    const m = this.own(new ShaderMaterial({ name: 'methan', transparent: true, depthWrite: true, blending: CustomBlending, blendSrc: OneFactor, blendDst: OneMinusSrcAlphaFactor, uniforms: { ...U, ...this.u }, vertexShader: `in float aD; out float vD; out vec3 vRel; out vec2 vP; uniform vec4 uSw[3]; uniform float uSp[3]; uniform float uT; uniform vec3 uF; uniform vec4 uSt[3]; uniform vec2 uWd; uniform vec3 uSqW; uniform vec4 uSqA; out float vW;
void main(){ vec3 p=position; vP=p.xz-uF.xy; vRel=(modelMatrix*vec4(p,1.)).xyz; float d=length(vRel); if(d<160.) for(int i=0;i<3;i++){ float k=6.28318/uSw[i].z; p.y+=uSw[i].w*sin(dot(uSw[i].xy,vP)*k-uT*uSp[i]*k)*smoothstep(160.,60.,d); }
 vW=uSqA.z>.002?uSqA.z*smoothstep(18.,-70.,uSqA.x+dot(vRel,uSqW))*smoothstep(-uSqA.w-130.,-uSqA.w+20.,uSqA.x+dot(vRel,uSqW)):0.; if(vW>.003&&d<220.) for(int i=0;i<3;i++){ float k=6.28318/uSt[i].y, c=cos(uSt[i].x), q=sin(uSt[i].x); p.y+=vW*uSt[i].z*smoothstep(.02,.8,aD)*sin(dot(mat2(c,q,-q,c)*uWd,vP)*k-uT*uSt[i].w*k)*smoothstep(220.,80.,d); } vD=aD; vRel=(modelMatrix*vec4(p,1.)).xyz; gl_Position=projectionMatrix*viewMatrix*vec4(vRel,1.); }`, fragmentShader: `in float vD; in vec3 vRel; in vec2 vP; uniform vec4 uSw[3]; uniform float uSp[3]; uniform float uT,uBeat; uniform vec3 uF,uSunDir,uSunColor,uAmbSky,uAmbGround,uUp; uniform vec4 uSt[3]; uniform vec2 uWd; in float vW;
${LAMP_GLSL}${NOISE_GLSL}${SKYMAP_GLSL}${SQUALL_GLSL}
vec2 rip(vec2 p, float px){ float w=smoothstep(.25,.05,px); if(w<=0.) return vec2(0.); vec2 e=vec2(.35,0.); float a=vn2(p); return vec2(vn2(p+e.xy)-a, vn2(p+e.yx)-a)*w/.35; }
void main(){ if(vD<-.05) discard; float dist=length(vRel); vec3 V=-vRel/dist; float px=fwidth(vP.x)+fwidth(vP.y);
 // Dünung wie im Netz, darüber Kapillarwellen; Windflecken lassen Teile des Spiegels matt werden
 vec2 s=vec2(0.); for(int i=0;i<3;i++){ float k=6.28318/uSw[i].z; s+=uSw[i].xy*uSw[i].w*k*cos(dot(uSw[i].xy,vP)*k-uT*uSp[i]*k)*smoothstep(uSw[i].z*.5,uSw[i].z*.12,px); }
 float gust=smoothstep(.42,.78,vn2(vP*.017+uT*.006)*.65+vn2(vP*vec2(.06,.021)-uT*.011)*.35), sig=mix(.0022,.022,gust);
 // hinter der Böenfront: raue See mit kurzen Wellen, Kämme brechen kaum (Methan ist dünnflüssig, die Schwere gering)
 if(vW>.003){ sig=mix(sig,.085,vW); for(int i=0;i<3;i++){ float k=6.28318/uSt[i].y, c=cos(uSt[i].x), q=sin(uSt[i].x); vec2 w=mat2(c,q,-q,c)*uWd; s+=w*vW*uSt[i].z*k*cos(dot(w,vP)*k-uT*uSt[i].w*k+.8*vn2(vP*.13))*smoothstep(uSt[i].y*.5,uSt[i].y*.12,px)*smoothstep(.02,.8,vD); } }
 s+=sig*(rip(vP*3.1+vec2(uT*.7,uT*.3),px*3.1)+rip(vP*7.3-vec2(uT*.5,uT*1.1),px*7.3)*.8);
 if(uF.z>.001){ float r=length(vP), q=r*5.2-uBeat*6.28318*2.; s+=normalize(vP+1e-4)*uF.z*.05*cos(q)*exp(-r/16.)*(.4+.6*pow(.5+.5*cos(r*.65-uBeat*6.28318),3.))*smoothstep(.6,.15,px); }
 vec3 N=normalize(uSkY-uSkX*s.x-uSkZ*s.y); float nv=max(dot(N,V),0.); nv=max(nv,.012+sig*.9); float F=.0142+.9858*pow(1.-nv,5.);
 vec3 L=reflect(-V,N); L=normalize(L+uSkY*(sig*.9)); vec3 sky=skyMap(L); if(uSqA.z>.002&&sqSide(vRel)>-20.){ vec4 q=squall(vRel,L,1e12); sky=sky*(1.-q.a)+q.rgb; } sky=mix(sky,uSqC*(.30+.35*clamp(dot(L,uSkY),0.,1.)),vW); // die dunkle Wand steht im Spiegel
 // Methan: klar in Millimetern, nach einem Meter tiefbraun
 float d=max(vD,0.), path=d*(1.+1./max(.25,sqrt(1.-(1.-nv*nv)/1.613))); vec3 T=exp(-vec3(.75,1.15,1.9)*path); float t=dot(T,vec3(.4,.4,.2));
 vec3 body=(uAmbSky+uSunColor*max(dot(uSunDir,uSkY),0.))/3.14159*vec3(.030,.017,.008)*(1.-T);
 vec3 col=sky*F+body*(1.-F); vec3 sd=L-uSunDir; float s2=dot(sd,sd); col+=uSunColor*F*(9.*exp(-s2*45000.)+.12*exp(-s2*500.)); // Sonnenscheibe, vom Dunst schon geschwächt
 for(int i=0;i<2;i++){ vec3 l; vec3 E=lampIrradiance(i,vRel,l); col+=E*(pow(max(dot(L,l),0.),700.)*28.*F+.004*(1.-T)); }
 float a=1.-(1.-F)*t, ed=smoothstep(-.012,.012,vD), far=smoothstep(44000.,26000.,length(vP)); gl_FragColor=vec4(col*ed*far,a*ed*far); }` }));
    const o = new Mesh(g, m); o.name = 'ligeia_mare'; o.renderOrder = 7; o.receiveShadow = false; this.root.add(o);
  }
  late(dt: number) {
    const f = this.film; if (!f || !this.u.uT) return; this.sky?.update(); const K = SQ.uSqA.value; if (K.z > 0.002) { this.dirToLocal(_c.copy(SQ.uSqW.value)); this.u.uWd.value.set(_c.x, _c.z).normalize(); } const c = this.ctx(f.object, 3), near = c.playerPos.lengthSq() < 2500 * 2500; /* im Sturm lassen sich die Filmtreiber unter die Wellen sinken */ this.under = damp(this.under, K.z > 0.002 && K.x + _c.copy(f.object.position).applyMatrix4(this.root.matrixWorld).dot(SQ.uSqW.value) < 60 ? K.z : 0, 0.45, dt); f.object.position.y = this.fy - 0.42 * this.under; f.object.visible = near; this.u.uT.value = c.time; this.k = damp(this.k, this.on ? 1 : 0, this.on ? 0.8 : 0.5, dt); this.beat += dt / 1.15; this.u.uBeat.value = this.beat % 64; this.u.uF.value.z = this.k;
    if (!near) return; const p = Math.pow(0.5 + 0.5 * Math.cos(this.beat * Math.PI * 2), 3); f.setAmp(1, SW[1].amp + this.k * (0.004 + 0.012 * p)); f.setAmp(2, SW[2].amp + this.k * (0.002 + 0.006 * p));
    const az = Math.atan2(-c.playerPos.x, c.playerPos.z); this.sky!.at(az, 0.9, f.sky.zenith); this.sky!.at(az, 0.05, f.sky.horizon); f.update(dt, c);
  }
  private beat = 0; private under = 0; private fy = 0;
}
/** Wellen hinter der Böenfront (Winkel zum Wind, Länge, Höhe, Tempo): in Titans dichter Luft und geringer Schwere höher und träger als auf der Erde */
const ST = [[0.0, 7.4, 0.075, 1.26], [0.52, 3.9, 0.04, 0.92], [-0.44, 2.1, 0.02, 0.67]].map((a) => new Vector4(...(a as [number, number, number, number])));
const _a = new Vector3(), _b = new Vector3(), _c = new Vector3();
