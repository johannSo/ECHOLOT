// frames relative to the singer's body: [node, right, up, forward]
const at = (cam, look, k = 0) => `const a=kit.creature.individuals[${k}];const f=(n,r,u,w)=>{const p=a.spine[n],q=a.spine[Math.min(n+1,31)],o=n<31?p:a.spine[30];const F=new THREE.Vector3(o.x-q.x,o.y-q.y,o.z-q.z).normalize();const R=F.clone().cross(new THREE.Vector3(0,1,0)).normalize();const U=R.clone().cross(F);return new THREE.Vector3(p.x,p.y,p.z).addScaledVector(R,r).addScaledVector(U,u).addScaledVector(F,w).toArray()};return {cam:f(${cam}),look:f(${look})}`;
const S = {
  warm: { name: '_', t: 12.2 },
  side3m: { name: 's_side3m', js: at([8, 3.6, 0.5, 0.3], [8, 0, -0.05, 0]), fov: 55 },
  hero: { name: 's_hero', js: at([3, 6.2, 1.6, 4.2], [11, 0, 0, 0]), fov: 55 },
  front: { name: 's_front', js: at([0, 2.4, 0.9, 3.4], [5, 0, 0, 0]), fov: 50 },
  top: { name: 's_top', js: at([12, 2.5, 6.5, 2], [12, 0, 0, 0]), fov: 60 },
  macro: { name: 's_macro', js: at([10, 1.7, 0.5, 0.2], [10, 0.3, -0.05, 0]), fov: 45 },
  belly: { name: 's_belly', js: at([9, 2.6, -2.6, 1.4], [11, 0, 0, 0]), fov: 60 },
  ref: { name: 's_ref', js: at([13, 2.6, 0.3, -1.2], [12, 0, -0.1, 0]), fov: 48 },
  frontc: { name: 's_frontc', js: at([0, 1.5, 0.35, 1.6], [2, 0, 0, 0]), fov: 55 },
  dark: { name: 's_dark', js: at([8, 5.6, 0.7, 2.5], [11, 0, 0, 0]), fov: 55, lamp: false },
};
console.log(JSON.stringify((process.argv[2] ? process.argv[2].split(',') : Object.keys(S)).map((k) => S[k])));
