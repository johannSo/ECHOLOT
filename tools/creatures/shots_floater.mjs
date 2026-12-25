const S = {
  wide: { name: 'f_wide', t: 5.2, cam: [-90, -120, 620], look: [-60, -40, 0], fov: 60 },
  one: { name: 'f_one', cam: [150, -30, 190], look: [0, -30, 0], fov: 55 },
  full: { name: 'f_full', cam: [150, -110, 330], look: [0, -75, 0], fov: 62 },
  arms: { name: 'f_arms', cam: [60, -150, 110], look: [0, -130, 0], fov: 55 },
  back: { name: 'f_back', cam: [120, -20, 210], look: [0, -20, 0], fov: 45 },
  sunside: { name: 'f_sunside', cam: [-150, 60, -190], look: [0, -15, 0], fov: 50 },
  close: { name: 'f_close', cam: [70, 10, 95], look: [0, 15, 0], fov: 50 },
  below: { name: 'f_below', cam: [70, -200, 120], look: [0, -40, 0], fov: 60 },
};
console.log(JSON.stringify((process.argv[2] ? process.argv[2].split(',') : Object.keys(S)).map((k) => S[k])));
