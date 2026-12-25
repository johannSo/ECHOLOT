import { m0 } from './m0';
import { m1 } from './m1';
import { m2 } from './m2';
import { m3 } from './m3';
import { m4 } from './m4';
import { m5 } from './m5';
import { m6 } from './m6';
import { m7 } from './m7';
import { m8 } from './m8';
import { m9 } from './m9';
import { m10 } from './m10';
import type { CrewRun, CrewStages } from './ctx'; export { CrewCtx } from './ctx'; export type { CrewRun, CrewStages } from './ctx';
const BY: Record<string, CrewStages> = { m0, m1, m2, m3, m4, m5, m6, m7, m8, m9, m10 };
/** Ablauf jeder Etappe zu mehreren, Schlüssel „m3/posten“; alle 41 müssen da sein (tests/crewsim.mjs prüft es gegen MISSIONS) */
export const CREW: Readonly<Record<string, CrewRun>> = Object.fromEntries(Object.entries(BY).flatMap(([m, t]) => Object.entries(t).map(([s, run]) => [`${m}/${s}`, run])));
