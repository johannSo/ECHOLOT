import { Vector3 } from 'three'; import { latLonToDir } from '../../core/math'; import { BODY } from '../../world/bodies';
/** Welten, auf denen im freien Erkunden ein Horchposten stehen kann (wie in game/posts.ts) */ export const FREE_POSTS: readonly string[] = ['moon', 'mercury', 'mars', 'io', 'europa', 'ganymede', 'callisto', 'enceladus', 'titan', 'miranda', 'triton'];
/** Kann dort ein Posten stehen? Breite, Länge, Kurs, Höhe über dem Gelände; mit `at` höchstens `r` Meter davon entfernt. Die Zahlen kommen von einem Mitspieler */
export function goodPost(v: readonly number[], body: string, at?: Vector3 | { lat: number; lon: number } | null, r = Infinity): boolean {
  if (v.length !== 4 || !v.every((x) => Number.isFinite(x)) || Math.abs(v[0]) > 90 || Math.abs(v[1]) > 180.000001 || Math.abs(v[2]) > 7 || Math.abs(v[3]) > 500) return false; if (!at) return true; const d = at instanceof Vector3 ? at.clone().normalize() : latLonToDir(at.lat, at.lon); return latLonToDir(v[0], v[1]).angleTo(d) * BODY[body].R < r;
}
