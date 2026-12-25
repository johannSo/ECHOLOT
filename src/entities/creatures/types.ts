import type { Vector3, Object3D } from 'three';

/** Per-frame input for every creature. All vectors are in the local space of `creature.object`. */
export interface CreatureCtx {
  /** Seconds, monotonically increasing. */
  time: number;
  /** 0..1 envelope of the current heartbeat (see rhythm.ts). Used for body reactions without a travelling delay. */
  pulse: number;
  /** 0..1 position inside the current beat (rhythm.ts beatPhase). Drives travelling waves. */
  beatPhase: number;
  playerPos: Vector3;
  lampPos: Vector3;
  lampDir: Vector3;
  lampOn: boolean;
  mood?: 'calm' | 'silent' | 'answer';
}

export interface Creature {
  readonly object: Object3D;
  update(dt: number, ctx: CreatureCtx): void;
  dispose(): void;
}

/** Deterministic small PRNG (mulberry32). */
export function rng(seed: number): () => number {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}
