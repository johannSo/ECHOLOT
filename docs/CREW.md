# Contract: ECHOLOT for a crew (co-op, 2 to 4 players, tuned for 3)

Binding for all builders. Read this file and the code; the older design notes (`net.md`, `crew.md`, `story.md`) are superseded and must not be used where they differ.
`docs/ENGINE.md`, `docs/ACTION.md` and PLAN.md section 3 still apply (axes, `world.place`, `late()`, no new lights, emissives with `g.pipeline.refLum`, dense code, German comments, every visible text through `L('deutsch', 'english')`, check with `node tools/i18n.mjs`).
Texts below are written `Deutsch / English`. "Slot" = player number 0 to 3. "Active" = present and not away (section 7). "Out" = on foot or in a capsule.
Numbers marked (t) are first values, to be tuned; the owner of the file may change them by up to 30 % without asking. Everything else changes only through the core keeper (builder A), who edits this file first.

---
## 1. Goal and rules

A finished co-op of the whole story and of free roam, in German and English, voices and subtitles, for friends who start one spaceship together.

1. **Solo stays exactly as it is.** `g.crew` is `null` in solo. Existing files get only additive branches `if (g.crew) ...`. No crew system is in `g.systems`, no crew key does anything, no crew line can be requested, no crew save is read. Proof: test 13.1.
2. **Every client runs the story scripts itself.** There is no mirror and no op log. The host only decides *named keys* ("the rack is open"). All text, voice and scenery comes from the local script in the local language.
3. **Only state goes over the wire, never events that must arrive.** Every packet is the whole current truth, latest wins. A lost packet costs nothing.
4. **Each body has one writer: its player. The ship has one writer: whoever holds the pilot's seat. The rest has one writer: the host** (exception: machine simulation, section 4).
5. **The story goes with the first, never waits for the last.** Exceptions are listed in 6.1.
6. **Everybody has a job.** No active player goes longer than 20 s without a useful possible action, except in the scenes marked *quiet* in section 6. As built this holds while everyone plays; if one person does not (silent, wandering), the others wait up to 40 s at a few places, and the bench checks that number too.
7. **Extra jobs add, they never block.** Every required job can be done by any single player, so the story also ends if three of four people do nothing.
8. **Leaving, joining, lost connection, closed laptop: always allowed, never the end of the evening.** One limit: on a LAN the computer running `start.mjs` carries the connection. If it is closed for good, everyone flies on alone; the crew's journey is saved on every computer, and any of them can open a new ship with it.
9. **The world never pauses** in a crew.
10. No placeholder text, no dead button, no "coming soon".

---
## 2. Starting and joining

### 2.1 Ways to connect
| Way | When | Limits to state to the player |
|---|---|---|
| `hosted` | the page runs as a claude.ai artifact and `claude.use('room')` resolves to an object | only signed-in people who are invited to the page; from outside the owner's organization as Commenter or Editor, because the platform serves `.glb` and `.bin` to them only then (`main.ts` checks one file and says so) |
| `lan` | the page was served by `node start.mjs` | same network or an own VPN; **only one person needs the download and Node, the others open a link**. Behind an https proxy with `PUBLIC_URL` (3.7): anyone with the link, from anywhere |
| `tab` | `?dev` only (as a fallback for players it would offer a ship nobody can reach and hide the text "no way at all" of 2.3) | several tabs of one browser |
| `loop` | tests | |

`openNet()` tries hosted, then lan, then tab. It is started once after boot and never awaited by the menu.

### 2.2 Main menu
New item directly after `Neue Reise / New journey`: id `crew`, label `Gemeinsam fliegen / Fly together`, hint `Zu zweit, zu dritt oder zu viert auf der Kormoran. / Two, three or four of you aboard the Kormoran.`
If the address contains `#crew=AB3CD`, the game opens the join pane after boot with the code filled in; the player only enters a name.

### 2.3 Pane "Gemeinsam fliegen / Fly together" (before the lobby)
Top to bottom:
1. Field `Dein Name / Your name` (1 to 16 characters, remembered in `echolot.crew.name`).
2. Button `Schiff bereitstellen / Open a ship`.
3. Hosted only: list `Offene Schiffe / Open ships`, one button per ship: `Schiff AB3CD · 2 an Bord / Ship AB3CD · 2 aboard`. Empty: `Gerade wartet kein Schiff. / No ship is waiting right now.`
4. Field `Code / Code` (5 characters) with button `An Bord gehen / Go aboard`.
5. Text for the way in use:
 - hosted: `Eure Freunde brauchen ein Konto und eine Einladung zu dieser Seite. / Your friends need an account and an invitation to this page.`
 - lan on an https page (the game runs on a server): `Die anderen brauchen nur einen Link und öffnen ihn im Browser, egal wo sie sind. / The others only need a link and open it in their browser, wherever they are.` The hints about firewall, phone and leaving this computer on are left out there.
 - lan: `Nur eine Person braucht den Download und Node. Die anderen öffnen einfach einen Link im Browser. / Only one of you needs the download and Node. The others just open a link in the browser.`

States: checking `Verbindung wird geprüft … / Checking the connection …` · no way at all `Hier gibt es keine Verbindung zu anderen. Mit der heruntergeladenen Fassung geht es im eigenen Netz: node start.mjs / There is no connection to others here. With the downloaded version it works on your own network: node start.mjs` · nobody under the code for 8 s `Unter diesem Code wartet niemand. / Nobody is waiting under this code.` · full `Das Schiff ist voll. / The ship is full.` · locked (`refused: 'locked'`) `Das Schiff ist verschlossen. / The ship is locked.` · this player was removed (`refused: 'removed'`) `Du bist nicht mehr an Bord. / You are no longer on board.` · the host is silent for more than 3 s (`refused: 'asleep'`, goes away by itself) `Der Host antwortet gerade nicht. Du kommst an Bord, sobald er wieder da ist. / The host isn't answering right now. You'll come aboard as soon as they are back.` · versions differ `Ihr habt verschiedene Fassungen des Spiels. Alle laden die Seite neu, dann passt es. / You have different versions of the game. Everyone reload the page, then it will fit.`

**After a reload** the tab goes back aboard by itself. It remembers code, seat, whether it was host and whether the journey had begun (session storage `echolot.crew.tab`, rewritten at every change of host and when casting off, deleted by `Schiff verlassen`); it works without the code in the address too, because on claude.ai the game sits in a frame. While the ship is missing the page says `Euer Schiff ist gerade nicht da. / Your ship is not there right now.` If nobody opens it, whoever was host does so after 4 s + 1 s per seat, everyone else of a begun journey after 10 s + 3 s per seat; as long as others of the crew are in the room they get 14 s first, to choose a new host. So all can reload together: one opens, the others come aboard, and the lobby offers the saved journey.

### 2.4 Opening the ship on a LAN
`Schiff bereitstellen` sends `POST /__lan` (3.7). Then the lobby shows the link of the likeliest address in large selectable type with one button `Link kopieren / Copy link` (after a click `Kopiert / Copied`; without clipboard access the text is selected instead). `Weitere Adressen / More addresses` unfolds the rest with the interface names (a VPN shows up here by its name).
Below: `Probier den Link am Handy aus: Lädt die Seite, klappt es auch bei den anderen. / Try the link on your phone: if the page loads, it will work for the others too.`
Next to the link: `Dieser Computer trägt die Verbindung. Bitte nicht zuklappen. / This computer carries the connection. Please don't close it.`
After 60 s without a visitor: `Noch niemand da? Meist fragt die Firewall auf diesem Rechner nach: Node im privaten Netz erlauben. / Nobody here yet? Usually the firewall on this computer is asking: allow Node on private networks.`
Likeliest address: private IPv4 (192.168, then 10, then 172.16 to 31), interface name not matching `/vir|vbox|vmnet|docker|br-|wsl|hyper/i`.

### 2.5 The lobby (screen `LobbyScreen`)
Picture: the dark cockpit of the Kormoran seen from the bulkhead; one small lamp per seat, lit when someone is there. Left column:
- Title `Die Kormoran wartet / The Kormoran is waiting`, code `AB3CD`, copy button.
- Four cards, `Wer bist du? / Who are you?`: full name, one line of text (2.6), state `Frei / Free` or the player's name. A click takes a free card. First come first served: the host confirms.
- Seats in a row with name, language tag, `Bereit / Ready`, `Lädt … / Loading …`.
- Small lines: `Die Aufgaben an Bord könnt ihr jederzeit tauschen. Wer ihr seid, bleibt. / You can swap jobs on board at any time. Who you are stays the same.` · `Kopfhörer empfohlen: Manche Sätze hört nur eine Person. / Headphones recommended: some lines are heard by one person only.` · `Die Geschichte ist für drei gemacht und geht zu zweit und zu viert. / The story is made for three, and works for two and four.`
- Switch `Wir sitzen im selben Raum / We are in the same room` (off; on LAN the question is asked once when the second person arrives). On: private lines appear as subtitles only, without sound. Only the host sees the switch, because only the host's choice counts.
- Host only: `Schiff abschließen / Lock the ship` (switch) and the journey: `Neue Reise / New journey`, `Reise der Mannschaft fortsetzen / Continue the crew's journey` (with mission title and date, only if there is one; `lobby.journeys()` lists up to four, newest first, with date and the names of the crew, and `castOff('crew', id)` takes the chosen one), `Meine Reise mitnehmen / Bring my journey` (copies the solo save, the original stays).
- Everyone: `Bereit / Ready`. When every present player is ready: the host's button `Ablegen / Cast off` lights up; for a lone host `Link kopieren / Copy link` is the highlighted button instead, with the note `Schick den anderen den Link oder den Code. Dann erscheinen sie hier. / Send the others the link or the code. Then they appear here.` (on claude.ai it speaks of the list of ships), and the other button reads `Allein losfliegen / Fly alone`, below the note `Allein ist es die normale Reise, ohne dieses Schiff. / Alone, it is the normal journey, without this ship.` It starts solo: the page reloads without a crew and the main menu starts the normal journey by itself (a crew cannot be taken out of a running game). A crew's own journey can also be continued by one person, in crew mode. Before anything is set up, the menu looks into the room (`look` in `lobby.ts`): full, locked, other version or nobody there is said on the menu page and goes on by itself as soon as it changes.
Keyboard and gamepad: a guest starts on the first free card and moves on to `Bereit` after choosing. Addresses are set in the text font; in the monospaced one a dot looked like a dot and a space.
If the host vanishes while casting off and nobody has got its state yet, everybody is back in the lobby with the note `Der Host ist fort. Bitte neu ablegen. / The host has gone. Please cast off again.`
If nobody is Mika at the start, the host becomes Mika: `Mika muss an Bord sein: Das bist jetzt du. / Mika has to be on board: that's you now.`

### 2.6 Cards
| `who` | Name | Deutsch | English |
|---|---|---|---|
| `mika` | Mika Arndt | Fliegt die Kormoran. Die Mutter hat einmal eine Sonde nach Europa geschickt, die nie geantwortet hat. | Flies the Kormoran. Their mother once sent a probe to Europa, and it never answered. |
| `robin` | Robin Falk | Horcht. Die eigene Mutter sitzt in Darmstadt am Pult und verschweigt etwas. | Listens. Robin's own mother is at the desk in Darmstadt, and there is something she isn't saying. |
| `kim` | Kim Osei | Repariert. Hat früher bei Nordkolk Maschinen das Horchen beigebracht und eine Zeile offen gelassen. | Repairs. Once taught machines to listen at Nordkolk, and left one line unfinished. |
| `sascha` | Sascha Demir | Nimmt Proben. Eine Doktorarbeit über Leben auf der Venus, abgelehnt, weil nicht überprüfbar. | Takes samples. Wrote a thesis on life on Venus, rejected because it couldn't be tested. |

No pronouns for these four in any text. Who somebody is never changes during a journey and is saved. Who starts in the pilot's seat: Mika.

### 2.7 Joining a ship that is already under way
Same link. Pane, then the free cards, then a black screen with three sentences `Bisher / So far` for the current mission (text table `src/story/crew/sofar.ts`, 11 entries of three sentences each, builder F writes m0 to m5, G m6 to m10; content only from solo log and lines, no new facts) while the surface loads. Then the player is on board, or in an own capsule if the crew is diving. During a *quiet* scene, the choice or a rescue the black screen stays until it ends, at most 20 s. The others see `Kim ist an Bord. / Kim is aboard.`

---
## 3. Architecture

### 3.1 Directory
```
src/crew/            net/ (transport, hosted, lan, tab, loop, ticker.worker)   core: types session wire check clock keys card track body scale crew index
                     ship: heads seats finds mark          people: figures figure suit lamps cabincrew tags pings help capsules
                     fight: brawl icecrew ropes repair     ui/: lobby hud end crew.css
src/story/crew/      ctx (CrewCtx) · index (CREW table) · m0 ... m10 · mail · scans (id tables) · sofar · log.json
```

### 3.2 Hooks in existing files (complete list; nothing else is touched in solo)
| Place | Change |
|---|---|
| `core/game.ts` | `crew: Crew \| null = null;` |
| `Story.play` | uses `g.crew.gate(i, j)` before each stage and `CREW` table, see 3.5 |
| `Story.save`, `newGame`, `continueGame`, `hasSave` | `g.crew ? g.crew.keep(d) : storeSave(d)`; `clearSave()` and `loadSave()` only when `!g.crew` |
| missions | only the word `export` in front of `beside`, `LIE`, `lampOn`, `lampOff`, `mars`, `dryGround`, `chorus` |
| `Ctx` | `private` → `protected` for `alive`, `reach`, `off`, `items`, `markers` |
| `Story` | the type `Save` is exported (for `Crew.keep`) |
| `lines.ts`, `radio.ts` | the default export of `lines.ts` holds the solo lines only; `CREW_LINES` and `LINE_IDS` (all ids in file order, the index for `l` and `z`) are separate exports, and `Radio` finds a crew line only while `g.crew` is set |
| systems | the branches named in sections 4 to 6 |

`Crew.install(g, link, {code, name, open})` is async (it awaits `init` of the parts; the order of all crew systems stands only in `src/crew/index.ts`), creates the crew, sets `g.crew`, puts the crew system **first** into `g.systems` (received state is applied before anything moves; its `late` sends) and `Heads` directly **after** `shipView`. `Crew.leave()` = keep the crew save, `link.leave()`, `location.reload()`. There is no way back to solo without a reload.

### 3.3 Interfaces (`src/crew/types.ts`, written by the foundation, frozen at the gate)
Where the excerpt below and `src/crew/types.ts` differ, the file counts. It adds to the excerpt: `crew.lobby` (code, cards, ready, lock, cast off), `crew.at` (run, mission, stage, active mask, launch count), `crew.put(k, v)` and `crew.feed(k)` (how `u c o l i`, `storm` and `ice` get into and out of the packets without access to `link`), `crew.ship(state)`, the signal `course` (map suggestion of 5.4, which had no carrier), the unpacked packet shapes, and all parts of 14.4 as direct properties: `g.crew.heads`, `.seats`, `.finds`, `.mark`, `.figures`, `.cabin`, `.tags`, `.pings`, `.help`, `.capsules`, `.brawl`, `.icecrew`, `.ropes`, `.repair`, `.ui`, `.sound`, `.radio`.
```ts
export type Who = 'mika' | 'robin' | 'kim' | 'sascha'; export type Slot = 0 | 1 | 2 | 3;
export const PROTO = 2, MAX = 4, WHO: Who[], COLOR = ['#EDE6D6', '#C9875A', '#9DB08A', '#D8C27A'];   // by who, not by slot

// ---- transport (src/crew/net/transport.ts)
export interface PeerInfo { id: string; me: boolean; data: Readonly<Record<string, unknown>>; at: number /* own ms clock, last change */ }
export interface Link { readonly kind: 'hosted' | 'lan' | 'tab' | 'loop'; readonly me: string; set(patch: Record<string, unknown | null>): void; peers(): readonly PeerInfo[]; up(): boolean; onEnd(f: (why: 'refused' | 'lost') => void): void; leave(): void }
export interface OpenShip { code: string; n: number; step: number; hash: string }
export interface Net { readonly kind: Link['kind']; join(code: string): Promise<Link>; ships?(): readonly OpenShip[]; announce?(s: OpenShip | null): void; openLan?(): Promise<{ name: string; url: string }[]>; close(): void }
export function openNet(): Promise<Net | null>;
export function newCode(): string;   // 5 of ABCDEFGHJKMNPQRSTUVWXYZ23456789, crypto.getRandomValues; room = 'crew-' + code.toLowerCase()

// ---- people
export interface Member { slot: Slot; peer: string; me: boolean; name: string; who: Who; lang: 'de' | 'en'; color: string; ready: boolean; loading: boolean; menu: boolean; hidden: boolean; idle: number /* s without input */; away: boolean; lost: boolean; station: Station; body: Body | null /* null = aboard */; aim: { yaw: number; pitch: number }; beam: number; fill: number; o2: number; level: number; noise: number; carry: 0 | 1 | 2 | 3 }
export type Station = 'none' | 'pilot' | 'mast' | 'belly' | 'stern' | 'down';           // down = lying without air
export interface Body { pos: Vector3; vel: Vector3; up: Vector3; fwd: Vector3; face: Vector3; pitch: number; grounded: boolean; footH: number; lamp: boolean; visor: boolean; receiver: boolean; state: 'ground' | 'air' | 'slide' | 'ladder'; clip: string | null; clipT: number; gait: { phase: number; right: number; lope: number; move: number; speed: number; stride: number }; dive: boolean }

// ---- keys (src/crew/keys.ts)
export type Key = string;                                   // /^[a-z0-9_]{1,20}$/, unique within a stage
export type By = 'any' | 'all' | 'most';                    // most = more than half of the active
export interface Rec { slot: Slot; v: number[] }            // who settled it, up to 6 finite numbers

// ---- the crew
export interface Crew extends GameSystem {
  readonly me: Slot; readonly host: boolean; readonly pilot: boolean /* I hold the seat */; readonly n: number /* active */;
  readonly members: readonly Member[]; readonly active: readonly Member[]; who(w: Who): Member | null; my: Member;
  readonly scale: Scale; readonly quiet: boolean /* set by the script: no tags, pings, prompts */;
  now(): number;                                            // crew clock in s, same on all clients (+-40 ms; at 120 ± 80 ms one run in several hundred is 50 ms off for some seconds)
  claim(k: Key, v?: number[]): void; unclaim(k: Key): void; claims(k: Key): Slot[]; rec(k: Key): Rec | null; settle(k: Key, r: Rec): void /* host */; revoke(k: Key): void /* host */;
  signal(n: Signal, v: number | number[] | null): void; signals(n: Signal): Map<Slot, number[]>;   // skip, cruise, seat, rot, ready, launch
  event(kind: EventKind, ...v: number[]): void; onEvent(f: (from: Slot, kind: EventKind, v: number[]) => void): () => void;
  gate(i: number, j: number): Promise<[number, number] | null>; readonly fast: boolean;
  takeSeat(): void; leaveSeat(): void;
  anyOut(): boolean; within(p: Vector3, r: number): Member[]; nearest(p: Vector3): Member | null;  // out members, me included
  keep(d: Save): void; leave(): void;
}
export type Signal = 'skip' | 'cruise' | 'seat' | 'rot' | 'ready' | 'launch';
export type EventKind = 'ping' | 'phrase' | 'power' | 'help' | 'air' | 'sonar' | 'pulse' | 'crash' | 'sight';   // cosmetic or tolerant: may be missed by a late client
export interface Scale { mars: number; free: number; moon: number; ice: number; storm: number; ropes: number; beams: number[] }
```
`scale(n)`, n = active players, **may fall at once, rises only when the next fight begins**: hits moon 2/3/3/4, mars 3/4/5/5, free 3/4/5/5 · ice pieces 11/14/18/22 · storm warning 40/34/28/28 s · ropes that creak 0/2/3/3 · beams together ×1, 1.6, 2.1, 2.5.

### 3.4 The presence object
One JSON object per client, sent whole. Keys are one letter. **Hard cap 3900 bytes measured with TextEncoder**; if exceeded, leave out in this order until it fits `e`, the old keys of `s`, `z`, `i`, `s`, `m`, `o`, `w` for that send (members keep the last ones), never `h p u r` (a silent sender would be declared lost), and log it: it is a bug. Measured by `tests/crewunit.mjs` with a full card (552 bytes binary), storm, ice, two machines, eight claims and 12 + 12 keys: 3,093 bytes. Worst case, computed with filled fields before this was written: member 688, pilot 963, host 2,235, host who also flies, owns machines and has ice in the air 2,936 bytes.
Send rate: one `set` per tick with all changes, 10/s with 2 or 3 players, 8/s with 4; 2/s when nothing moves; never below 1/s.

| Key | Writer | Content | Max bytes |
|---|---|---|---|
| `h` | all | `[proto, hash6, lang, name, whoIndex or -1, bits, mark12, oldKey12?]` bits: 1 ready, 2 loading, 4 leaving right now, 8 too slow, gives up being host, 16 was here before and is about to prove it. `mark` = hash of the own rejoin key (`hash.ts`: 12 characters of SHA-256); the key itself (`oldKey`) is shown only by a player without a seat who wants an old one back, and is replaced by a new key once seated | 115 |
| `p` | all | figure, 66 bytes, base64 | 94 |
| `m` | all | `[run, {key: 1 \| number[]}, {signal: number \| number[]}, {key: [slot, ...numbers]}?, bits base64?]`; a claim is removed once the key is settled; element 4 = settled keys a new host does not know yet (at most 6 at a time, in turn), element 5 = scans and log entries the host's card lacks, so that everybody's count for all | 300 |
| `e` | all | ring of the last 6 events `[[seq, kind, ...≤4 numbers], ...]`; receiver keeps the last seq per slot; a ring already there at first sight of a sender is only stored | 265 |
| `a` | all | clock question `[n, ownMs]` | 25 |
| `u` | seat holder; while the seat is empty the host | ship, 80 bytes, base64 | 114 |
| `c` | seat holder | cruise start `[seq, body, place or 0, t0, seconds, jd0, fuel, px, py, pz, qx, qy, qz, qw, oldRef]` in the axes of the old ref; `seq` is at least the crew clock in whole seconds, so a pilot who never heard of the earlier flights still gives a new number; when the pilot stretches the arrival (terrain loading), `t0` moves and the others stretch with it; a pilot whose computer stood still for more than 1 s jumps ahead to `t0` instead | 200 |
| `o` | machine owner | array of machine blocks (48 bytes, base64), at most 2 | 140 |
| `r` | host | `[epoch, [peer or 0 ×4], pilotSlot, seatEpoch, bits]` bits: 1 locked, 2 started, 4 same room, then 3 bits per slot for the confirmed character (0 none, 1..4); then `[mark or 0 ×4]` and `[marks of the last 4 removed]`, so that every later host knows returning and removed players | 265 |
| `s` | host | `[run, missionIndex, stageIndex, bits, jd, activeMask, {key: [slot, ...numbers]}]` mission 11 = free roam; bits: 1 quiet, 2 rescue running, 4 launch count running; element 8 = moment of the launch (needed with bit 4), element 9 = settled keys of the previous run while somebody is still in it (≤ 10 s) | 700, more with many numbers |
| `l` | host | spoken line `[seq, lineIndex, startClock, bark 0/1]` | 35 |
| `w` | host | storm 20 bytes + ice 14 bytes, base64, only while one runs | 60 |
| `i` | host | live ice pieces, 6 × 28 bytes, base64, only during the ice | 235 |
| `z` | host | state card (3.6), base64, in every packet, read anew every second | 810 |
| `t` | all, before casting off | own seconds, rises once a second. On claude.ai only changed data counts as a new sign of life, and in a quiet lobby nothing else changes for seconds | 6 |
| `T` | host | clock answers `[[n, hostMs] or 0 ×4]`, hostMs = middle between hearing the question and sending | 85 |

**Figure `p`** (66 bytes, little endian): 0 u8 format 1 · 1 u8 ref index in `BODIES`, 255 aboard, 254 own capsule in dive coordinates · 2 u16 bits: 0-1 state, 2 lamp, 3 visor, 4 receiver, 5 scanning, 6 locked, 7 menu, 8 hidden, 9 still boarding (does not count as active yet), 10 backward, 11 third person, 12 holds F, 13 cabin view, 14 away, 15 out · 4 u32 crew clock ms · 8 f64×3 position · 32 i16×3 velocity cm/s · 38 i16×2 `fwd` octahedral · 42 i16×2 `face` octahedral · 46 i16 pitch 1e-4 rad · 48 u8×6 gait phase, right, lope, move, speed 0.05 m/s, stride 0.02 m · 54 u8 `footH` 2 cm · 55 u8×2 oxygen, gas · 57 u8 clip index · 58 u8 clip time 0.1 s · 59 u8 carry (0 none, 1 quelle, 2 antenne, 3 batterie) · 60 u8 station (index in `Station`) · 61 u8 beam target (0 none, 1..6 ice piece, 16, 17 machine) · 62 u16 own fill on that target · 64 u8×2 noise, hearing level. Aboard, `fwd` and pitch carry the aim of the head in ship axes.
**Ship `u`** (80): 0 u8 format · 1 u8 ref · 2 u16 bits (landed, lights, decoupled, autoland, gear, hatch, cockpit view, crashed, cruise) · 4 u32 clock · 8 u16 seat epoch · 10 u16 sequence · 12 f64×3 position · 36 f32×3 velocity · 48 i16×4 quaternion · 56 i16×3 rate 1e-4 rad/s · 62 u16 fuel · 64 u8×4 throttle, gear, thrMain, thrLift · 68 i8×3 rcs · 71 i8×3 rcsRot · 74 u8 shake · 75 u8 noise · 76 f32 autoland distance. In cruise the quaternion is the pilot's roll offset to the computed path.
**Machine** (48): 0 u8 index (0 moon, 1 mars, 2 callisto, 3 ganymede, 4 = second one of the site) · 1 u8 phase · 2 u8 bits awake, off, open, battery, held · 3 u8 hits · 4 u8 need · 5 u8 target slot · 6 u32 phase start · 10 u32 ring start (0 none) · 14 f64×3 position · 38 i16×2 `fwd` · 42 i16 horn yaw · 44 u8 fill · 45 u8 speed · 46 u16 length of this listening phase in ms.
**Storm** (20): u8 phase, u8 fixed bits, u8 loose (255 none), u8 state, u32 start clock, f32 lean, u16×2 fall direction, u8 creaking rope (255 none), u8 missed, u16 creak start offset 0.01 s. **Ice** (14): u8 state, u8 live bits, u16 t 0.01 s, u8 sample, u8 hits, u8×6 crack, u16 broken. **Ice piece** (28): u8 slot, u8 big, u16 seed, u32 t0, f32×3 offset, i16×3 velocity cm/s, u16 r cm.

**Checks (`check.ts`), everything received is hostile until checked:** object, only known keys, own properties only, never merged into live objects; exact base64 lengths; all numbers finite; ref coordinates between 0.9 R and 1e13 m, dive coordinates |x| ≤ 5000 m, speed ≤ 1e8; quaternion length 0.9 to 1.1, then normalised; keys match the regex; at most 8 open claims per member and 24 settled keys per stage; numbers per key ≤ 6, each at most 1e9 in size; a claim to be host may raise the epoch by at most 64 above the highest known one; body, place, line and stage by table; `u` and `c` only from the slot named in `r` with the current seat epoch (while that slot is empty, `u` from the host, `c` from nobody); `r s l w i z T` only from the host; `o` from any seated member, the host's block wins, then the lower slot (who owns a machine is decided in `brawl.ts`); a figure only for its own slot; names: control, format and direction characters removed, trimmed, 1 to 16 characters, shown only with `textContent`, never through `h({html})`, `tight`, `innerHTML`. Three bad packets within 10 s: that peer is ignored and a note is shown. **Keys a new host has not heard of** (element 4 of `m`) count only when its own script asks for that key within 10 s, more than half of the other members in this run report the same, and `crew.guard(k, ok)` finds the numbers possible (`decide` needs such a test for every key; without a match the host decides anew). A position claimed for a post must be 4 sane numbers near the place searched (`goodPost` in `src/story/crew/posts.ts`), and only the carrier's claim counts; if it is nonsense, the host puts the post at the best place after 3 s. The checks protect against crashes and nonsense, not against a determined cheat; that is accepted among friends.
**Content hash** `h[1]`: 6 hex digits over mission and stage ids, CREW keys, line ids, `NUM`, `ICE`, `STORM`, places and `PROTO`. Different hash = no joining (2.3).

### 3.5 Story in a crew
**`Story.play`** (the only structural change; solo path textually identical apart from `const` to `let`):
```ts
for each mission i, stage j:
  if (g.crew) { const at = await g.crew.gate(i, j); if (!at || tk !== this.token) return; [i, j] = at; /* m, st from at */ }
  ...as today (stage, save, event 'story')...
  const c = g.crew ? new CrewCtx(this, tk) : new Ctx(this, tk);  const run = g.crew ? CREW[m.id + '/' + st.id] : null;
  await (run ? run(c as CrewCtx) : st.run(c));
```
**`gate(i, j)`**: on the host: `run + 1`, new `[i, j]`, empty done set, new `activeMask`; resolves at once. On a member: waits until the host's stage is `(i, j)` or later and returns the host's stage. Token cancelled: `null`.
A claim to be host counts only from somebody in the own roster; an unknown one only for a player without a seat, or if nobody else has led for 3 s. `crew.at` is the host's stage; only `at.mask` belongs to the stage entered here.
**Drift repair** (member): host's `(run, i, j)` is ahead for more than 4 s (time counts a quarter while a line is still being spoken here, because an own bark may have delayed it; the backstop in `session.ts` waits 12 s), or the member sees a run it did not enter → `story.play(step, stage)`, which goes through `gate` and starts in **fast** mode.
**Fast mode** (`crew.fast`, set when a stage starts with a done set that is not empty or a rejoin): `delay` 0 s, `say/talk` count as heard without sound, no title, no cue sound, no fade, `cine` without letterbox, `later` changes nothing. It ends for this run at the first key that is not settled yet or at the line named by `l`, at the latest after 40 s, and also after 1.5 s of waiting for the ship itself (cruising to the target, landing): whoever catches up there sees the flight like everybody else. Free roam never starts in it. So late joining, reconnecting, a new host and drift use one path.

**`CrewCtx extends Ctx`** (`src/story/crew/ctx.ts`):
```ts
get crew(): Crew; get n(): number /* bits in activeMask of this run */; get rank(): number /* my place among them, 0.. */; get out(): boolean; get mika(): boolean;
confirm(k: Key, o?: { by?: By; timeout?: number; fallback?: () => number[] | null }): Promise<Rec>;   // waits until the host has settled k. Host settles by policy from claims; after timeout it settles itself (fallback numbers or [])
once(k: Key, cond: () => unknown, o?: { by?: By; timeout?: number; v?: () => number[] }): Promise<Rec>;   // local cond true → claim; then confirm
decide(k: Key, fn: () => number[] | null, ok: (v: number[]) => boolean /* possible? 3.4 */, timeout?: number): Promise<number[]>;    // host computes (retried until non-null), all get the same numbers
place(k: Key, fn: PosFn): Promise<PosFn>;   // decide() with [lat, lon, height above ground]; result: true position on the local terrain
stamp(k: Key, inSec?: number): Promise<number>;   // decide(now() + inSec): a moment for all. until(() => crew.now() >= t)
revoked(k: Key): boolean;                   // k was settled and is not any more
go(k, pid, pos, r, text, label?, hint?): Promise<Rec>;   // walking there: first one counts, then up to 3 s, 8 s if somebody is within 40 m (not in fast)
keep(k, cond, sec, label, o?: { by?: By; timeout?: number; decay?: number }): Promise<void>;   // hold: while cond is true the claim stands; every client counts for the bar, the host's count settles
par(tasks: Record<string, (t: CrewCtx) => Promise<unknown>>): Promise<void>;   // parallel tasks, each with its own objective, goal and marker; ends when all are done
role(de_en: string | null, hint?: string): void;   // second line under the objective for this player only
window(parts: { to: Who; ids: string[] }[]): Promise<void>;   // private lines, 3.8
quiet<T>(fn: () => Promise<T>): Promise<T>;  // crew.quiet = true
```
Overridden with the **same signature**, key derived from the id: `use` → `use_<id>`, `scan` → `scan_<id>`, `press` → `press_<id>` (everyone sees the prompt, first counts), `placeByEar` → `post_<id>` with `[lat, lon, h, y]`, `fight` → `off_<id>`, `listen(…, {key})` → key required, `onFoot`: resolves when **anyone** is out (member aboard: objective `Aussteigen / Step outside`, but the script goes on), `aboard`: 7.3, `later`: host changes `jd`, all show the text, `travel`: condition from replicated state, objective for non-pilots 5.4, `land`: as today, from the replicated ship. `goTo` and `hold` throw in a crew: use `go` and `keep`.
As built, `CrewCtx` also has: `track(done, {pid, goal, text, hint, mark})` (shows the task outside and the way out aboard until `done`; `go`, `use`, `scan`, `fight` rest on it) · `haul(pid, load, pick, doneKey, bring)` and `bear(…)` (one carries; if the carrier leaves or is away the host revokes `use_<id>`, the thing lies there again and the next one can take it) · `use(…, {only: key})` (only the carrier can) · `aside(k, cond, then)` (voluntary, never ends fast mode) · `outdoors(set)` (returns a function for every frame: calls `set` while outside, shows the way out while aboard) · `each(k, label, {after, limit, pos})` (everyone presses once) · `together(k, label, sec, {timeout})` (all hold F) · `climb`, `shared(machine, off)`, `split` (private lines by list instead of by character; `window` also takes `to: 'pilot'`), `job` (0 = pilot, then the others in order), `near(pos, r)`, `bg`. `receiverOn` is the key `horcher` (by all, LOT switches the rest on after 20 s). `later` writes the host's date also in fast mode.
`src/story/crew/bord.ts` (class `Bord`, `story.bord`) runs beside the stages: drift repair (`story.follow()`, which is also the entry for joining and rejoining), crash as seen by the others, launch count, map suggestions, cruise vote, offer of an empty seat, and scans made in passing (`body_*`, `ort_*`) for everyone under `fund_<index in SCANS>`, revoked by the host after 12 s so that the list stays short. In free roam the same way carries listening posts: `post_<body>` with `[lat, lon, h, y]` and `nimm_<body>` for taking one down; the host settles them, everyone applies them, and the state card has them for later joiners. While anyone is diving the ship does not lift off.
A settled `scan_<id>` puts the id into `scan.done` and unlocks the log on every client; a settled `use_<id>` lets every local script call the same `SiteRef.api` methods. Clips (`playClip`) and `carry.take` run only on the client of `rec(k).slot`.
`Goal`, `activeGoal`, T, map and bot work on the local script's values. In `par` the local `goal` is the nearest open task; T and the marker follow it; the HUD lists at most three tasks, done ones struck through.
**Rule for stage authors:** never branch on something only this client knows (own mode, own receiver, own scan set, `rx.on`, `P.has`) without turning it into a key first. Allowed for branching: `rec(k)`, `flags`, `radio.heard` of host lines, character, `n`, `rank`, replicated ship and date.
**Every one of the 41 stages has an entry in `CREW`.** Pure talk stages may be `(c) => original.run(c)` if they contain no `goTo` and no `hold`.
Two retries per stage as today; an exception in a crew stage is a bug, test 13.3 fails on it.

### 3.6 State card `z` (`card.ts`, ≤ 600 bytes binary)
Eight characters id of the journey, posts (index, lat, lon as i32 1e-7°, h f32, y f32, k), machines (index, lat, lon, heading, hits, bits), standing props (index, lat, lon, h, wire), storm record, flag bits (`bearing, ring_ok, silent, branch, done_m0..m10, seen_*, bark_struck, bark_jam, free_b1, free_b2`), `voices`, `probe`, log as bits over the order of `log.json` + crew log, scanned as bits over a fixed table `SCANS` (`src/story/crew/scans.ts`), heard as bits over the order of `lines.json` (append only), four characters with name hash, `hands`, shared letters, play time, fuel, receiver.
Followers read it at a run start and when joining; `card.apply(flags)` writes only whitelisted flags with type and range check (`ring_ok` counts the own jumps and is only filled in when missing). A post this client has set up but the host has not settled for it is left out of its card. Together with `s`, `u`, `r` it is the complete save: **no snapshot channel exists.**
Everyone writes it with `keep()` to `echolot.coop.v1` = `{v: 1, id, at, key, save: Save & {crew: {who, names, hands, shared}}}`. Any member can be host next evening. Joining another crew does not overwrite the own journey: the newest one is in `echolot.coop.v1`, up to three others (by `id`; the one with the shortest play time goes first) in `echolot.coop.v1.alt` as an array. In the `window.name` fallback the co-op save stays in memory only and the lobby says so: `Dieser Browser merkt sich hier nichts. Die Reise geht nur bis zum Schließen. / This browser can't store anything here. The journey lasts until you close it.`

### 3.7 Transports
**hosted**: `claude.use('room')` (null or 60 s = not available), `room.join('crew-' + code)`, `presence(patch)`, `peers()`; ignore every peer whose `kind` is not `viewer`; no `emit`. Lobby room presence `{ship: {c, n, s, v}}` by the host only while unlocked, no names in it. `connected()` false under 3 s: nothing happens; after 15 s the client leaves and joins the room again by itself. The page needs `capabilities: { room: {} }`; the person who publishes sets it, write it into README and into the output of `tools/hosted.mjs`. `ships()` returns only checked entries and never the own ship; `join` rejects with `refused` (full or not allowed) or `lost` (no answer), in every transport.
**lan**: `GET /__crew` upgrade in `start.mjs`, WebSocket without a library: SHA-1 handshake, masked text frames only, no fragments, frame ≤ 6 KiB, ping 15 s, dropped after 40 s. Client → `{"j": room}`, `{"p": {whole object}}`, `{"l": 1}`; server → `{"w": id}`, `{"s": {peer: object | null}}`, coalesced to 30/s per receiver, newest object only; newcomers get all; whoever has connected but not sent yet appears as `{}`, which `Session.read` takes as present without a new state (read as a state it had no claim, and slot 0 took over from a host whose line had only blinked). As built: `j` carries a client key `k`, the id is its hash, so a reconnecting client keeps its id even after `start.mjs` was restarted; the welcome is `{"w": id, "s": all}`; the server sends `{}` every 5 s so that the page notices a dead line after 13 s; it takes a burst of 300 messages (a stalled Wi-Fi delivers late ones at once) and then 60/s; close codes 4001 room full, 4002 same key connected again. `link.up()` turns false only after a gap of 3 s, meanwhile and until `onEnd('lost')` (about two minutes of attempts) `peers()` keeps the last state, so nobody else may be declared lost while `up()` is false.
Security: `Host` must be `localhost`, `127.0.0.1` or one of this machine's own addresses with the right port; `Origin` must be present and equal `http://` + `Host`; room `^crew-[a-z0-9]{5}$`; 8 peers per room, 32 sockets, of these at most 8 from one other computer and 4 kept free for this one, 60 messages/s, then close; an object that grows beyond 6 KiB when written out again closes with 1009. Default stays 127.0.0.1; `LISTEN` names another address (the Dockerfile sets 0.0.0.0). `PUBLIC_URL=https://…` additionally accepts that `Host` with exactly that `Origin`, for a proxy that ends https; such requests never get the token, and the limit per computer counts the last entry of `X-Forwarded-For`. `POST /__lan` opens one more listener per private IPv4 on the same port; accepted only from loopback, with `Host` localhost or 127.0.0.1, matching `Origin` and header `X-Echolot-Token` equal to a random token that `start.mjs` puts into the served `index.html` for loopback requests only (`<meta name="echolot-crew" content="token">`; LAN visitors get it empty, and `lan()` looks only for this tag, so solo sends no request). `--lan` opens at start, `--lan=ADDRESS` names an own address outside the private ranges; Tailscale (100.64/10), Hamachi and Radmin count as private. `openLan()` returns the likeliest address first, each URL ends with `/`. Friends open `http://<address>:<port>/#crew=AB3CD`. Insecure origin: use `crypto.getRandomValues`, never `subtle`, `randomUUID`, clipboard without fallback.
**tab**: `BroadcastChannel('echolot-crew-' + code)`, whole object on change and every 1 s, gone after 5 s. **loop**: in-process hub with seeded delay 50 to 250 ms, loss 3 %, cut-off on command, runs on game time.
**Hidden tab**: `ticker.worker.ts` sends every 50 ms; while `document.hidden && g.crew` the page answers with `g.tick(now, min(0.1, elapsed))` and `g.headless = true`. If ticks stay slower than 5/s for 6 s, a host hands over (7.4); 3 s were too short, an arrival with fresh terrain stalls that long and then goes on. Built as `keepRunning(g, slow)` in `transport.ts`; the core calls it once after `g.crew` is set.

### 3.8 Clock, movement, radio
**Clock:** `a` every 2 s, answers in `T`, fastest way there and fastest way back of 16 (measured: 30 ms at 120 ± 80 ms), slewed 5 ms/s, jump over 250 ms. It never runs back: if the host's computer slept, the host adds the time it missed (`Date.now()` against its own time), and if the clock does fall by more than 0.5 s, all tracks are emptied. A question still open when the host changes is dropped: the new host hears it only once it leads, and the wait would count as distance. `g.time` stays local. Rhythm input (tapping, repairs) is judged on the player's own client against its own beat; only the result is claimed.
**Track:** ring of 24 samples, shown 120 to 350 ms in the past, Hermite with velocity, slerp, at most 250 ms extrapolation, correction blended over 200 ms, jump over 30 m = cut. Doubles until `world.place`. Ref change when the shown time passes the first sample with the new ref. Landed: last sample exactly.
**Ship on non-pilots:** `Flight.update` in a crew without the seat: look, camera and zoom only; the track writes `ShipState`; `telemetry` and `camera` run as today; `auto` is a stand-in `{target: null, phase: 'align', remote: true}` when the bit is set.
**Cruise (`c`):** everybody computes the same flight from the pilot's packet. Whoever started one alone during a gap in the line takes over the start time and also the length of the common one, at the same point of the path, and slows down so that both arrive together (`trip()` can differ by some seconds between computers). A pilot always reports the flight that is running, never one from an earlier turn at the controls.
**Radio:** each script queues its lines itself. Host: `begin` publishes `l`. Member: a queued line starts when `l` names it, at the latest 1.5 s after it is due. The slot lasts the longest recording among the languages and variants present (`src/story/durations.json`, `{id: [de, en]}`, seconds, made by `tools/voice/durations.mjs`: measured from the recording, estimated only where none exists), at most 3 s longer than the own one. Subtitles in the player's own language. `hurry` is off in a crew.
Line choice: fields `for`, `to`, `not`, `enVoice` in `lines.json`. `Radio.say(id)` picks for this player: an entry with `for: id` whose `to/not` fits, else the base line. `say:end`, `heard`, `l` and all checks use the **base id**. A line about a character who is not on board is skipped by the script (`crew.who('kim')`).
Skip: Enter is `signal('skip', lineSeq)`; more than half of the active end the line; at once the prompt `1 von 2 · Enter / 1 of 2 · Enter`. Never skippable the first time: `m5_12` to `m5_17`, `m9_06`.
`window(parts)`: every client plays only its own part; all wait for `stamp + longest part` from the durations table. Skipping there concerns only the player, the wait stays.
Barks: **pilot** `bark_fast bark_slope bark_gear bark_gas bark_venus bark_sun bark_earth bark_fuel` · **own headset, local** `bark_scan bark_scan2 bark_scan_life bark_far bark_o2 bark_hatch bark_eva bark_jump bark_photo bark_struck bark_jam` · **all** (host decides, publishes in `l`) everything else.

---
## 4. Authority

| Thing | Writer | Others get it from |
|---|---|---|
| Own figure, capsule, oxygen, gas, lamp, visor, receiver, camera, being knocked over, jumping the ring | each player | `p` |
| Ship pose, speed, lights, gear, autoland, fuel burn, crash | seat holder; while nobody sits there (all outside, pilot gone) the host, so that late joiners find the ship | `u` |
| Refuelling on ice (`Barks.update`) | seat holder | `u` |
| Rescue after a crash | seat holder runs `Story.crash`; others see its fade and text, their scripts wait while `s` bit 2 or `u` bit crashed is set | `u`, `s` |
| Cruise start, end | seat holder; every client runs `Cruise` from `c` with `t = now() - t0`; end is the common `seconds` | `c` |
| Cruise skip | vote (more than half); all jump to 0.93 | `m` signal `cruise` |
| Stage, done keys, date `jd`, active mask, launch count | host | `s` |
| Spoken story line, shared barks | host | `l` |
| Pilot's seat, slots, lock | host | `r` |
| Scan of a creature or thing | first client that finishes claims it; the host checks existence only | key `scan_*` |
| Machine: place, phase, target, hits | the machine owner: host if the host is out within 130 m, else the nearest out member; fixed when it wakes; new owner only if the old one leaves | `o` |
| Beam on a machine or a piece of ice | shooter's client fills its own 0..1; owner adds the fills with `scale.beams`; accepts up to 300 ms after a phase closed | `p` |
| Battery taken, hits after the fight, machine asleep | host through keys | `s`, `z` |
| Ice: pieces, breaking, sample, end | host | `i`, `w` |
| Storm: clock, anchors, creaking, fall | host | `w`; anchor set = key |
| Lightning on Jupiter | host: `decide('blitz1', () => [now + 4, direction])` | keys |
| Best spots, machine places, storm anchors, capsule places | host once through `place` or `decide` | keys, `z` |
| Posts, standing props | host through keys, stored in flags | keys, `z` |
| Things in the hand | the player who settled the pick-up key | key, `p` |
| The choice on Triton | rule in section 9 | keys |
| Settings, subtitles, map, logbook, photo mode, quality | each player | nobody |

Machines as built (`brawl.ts`): the owner sends `o` also while the machine sleeps, a free one is taken over after 0.35 s; a member who wakes it claims `wach_<id>`, the owner wakes it; everybody runs drive, anchor and hammer from the common clock, so blows and ring come at the same moment on every computer; whoever holds it claims `halt_<id>` (once per round, 1.6 s longer open, a second hit in the same round is then possible). `crew.boss` is the host's slot, `crew.rivals(id)` the machines others claim to own. The beam code `Member.beam` is 16 for the first, 17 for a second machine; 1 to 6 belong to the ice. The second machine for four is not built (cut list 14.1).

Ice as built (`icecrew.ts`): pieces come in volleys, one for every awake player, placed where that player's head can see it (`heads.sees`), one of them a block; paths run from the common clock, a shooter sees his piece burst at once, the host waits 0.3 s after impact for a late beam; if the crew shrinks, the ice thins out at once. T works at a head too (`heads.chase`). A pilot who turns the ship away does not move the pieces.

In the ice fight the line under the order names the sky of the head you really sit at (`icecrew.sky`). If someone with a lower seat already sits at your head and another one is empty, it names that one and its key instead (`icecrew.free`). On screen the gauge above a machine's horn says whom it hears; the goal marker steps back within 12 m, as in solo.

Friends on foot never stand inside each other: whoever is closer than 0.75 m is eased aside, each computer moves only its own player (`brawl.apart`). While another player is outside within 150 m, whoever carries hears at 0.4 of the strength (`posts.aided`); the place where a post may stand stays the same.

Storm as built (`ropes.ts`): the clock runs while anyone is outside and only on the host; the others follow `w`, and whoever becomes host carries on. A creaking rope lasts 4 s, longer if nobody is near (walking time, at most 9.5 s) and 1.5 s longer while someone holds the foot of the mast; the countdown pauses while a player's line is silent, and waits up to 1 s for one who is already pulling. The keys are `seil_0..2`, one per rope. The lying mast is raised in 2.6 s divided by the hands on it. With one active player nothing creaks and the storm is the solo one. The host's `resist` "ruhig" keeps the mast up.

`resist` ("Ruhig"): personal for everything that hits a body; the **host's** setting for the ice sample and the mast.

---
## 5. Stations and controls

### 5.1 Seats
One **pilot**, everyone else sits at an identical **sensor head**. Three heads exist: mast (2), belly (3), stern (4). They differ only in position, free directions and the ship parts in view. Several players may use the same head, each has their own picture, own beam, own targets.
| Key | Action | Port (ship axes) | Range |
|---|---|---|---|
| 1 | Pilot's seat | cockpit | |
| 2 | Mast | (-1.02, 3.09, 6.38), just above `ext.mastHead()` with the light mast raised to `RAISED` = 0.257, so that it clears hull and fins | yaw 360°, pitch -25..+90° |
| 3 | Belly | (0, -1.62, -8.2), 0.26 m below the hull between the landing lights (the lights' own height lies inside the hull) | yaw 360°, pitch -90..+15° |
| 4 | Stern | (0, 2.3, 7.35), on the centre line above the engines, 0.76 m clear of the hull; numbers and the table of what the hull hides: `node tools/ship/heads.mjs` | yaw ±150° around aft, pitch ±60° |

Start of a flight: first non-pilot mast, second belly, third stern. With two players, pressing 2 again toggles mast and belly. Sinking below 4000 m over land the mast player sees once `3  Zum Bauchkopf: Landeplatz suchen / 3  Belly head: find a landing spot`.
**1 for a non-pilot** = wish for the pilot's seat (5.6).
Gamepad: D-pad right steps through the heads while flying as a non-pilot (left stays the Listener).

### 5.2 The head (`heads.ts`, system `heads`, only non-pilots, only modes `flight` and `cruise`)
- View: writes `g.view` in one place, after `ShipView`. Sets `flight.cam = 'chase'` for this client so that the outside of the ship is drawn; own hull stays visible. Aim is **stabilised in space**: rolling and turning of the ship do not move the picture; the limits of the port slide with the ship. What stands within 8° of the centre (the wished target, a scan target) is followed, ice and machines are not.
- Mouse or right stick aims (`settings.sensitivity`, slower with zoom), wheel or W/S zooms 62° to 18°. V switches head picture and own cabin seat.
- **R or left mouse button**: beam and measuring, as everywhere. **N**: Listener. In a crew it is switched on for a head player when a task needs it.
- **Space: give power** (5.3). **K, middle mouse button, right stick pressed: mark** (5.5). **F**: only what the story or a repair offers. E and Q turn the picture by 45°.
- Picture: thin frame, bearing strip, zoom, the reading of the Listener as the existing wave, small ship silhouette with the aim. All drawn in the DOM, colours `INK`, `EAR` for Listener values only. No scan lines, no green screen.
- `Scan.update` allows mode `cruise` for heads. `Receiver` gets one local field `extra: Source | null` (used if `source` is null) so finds never overwrite story sources.
- **Keys of the head**, a list at the lower left above the outline of the ship, so it never shares a place with subtitles, prompts or the cruise bar and stays while the radio talks: `Mausrad  näher / Mouse wheel  zoom` · `R  messen / scan` · `Leertaste  Kraft geben / Space  give power` · `K  markieren / mark` · `2 3 4  anderer Kopf / other head` · `V  Sitzplatz / seat view`. A row goes away once that player has done it; the whole list comes back for 12 s after more than a minute away from the heads; rows never used go after 240 s on screen. With a gamepad in hand it names buttons (`padTap`: D-pad right = next head). Sinking below 4 km over land the mast shows only `3  Zum Bauchkopf: Landeplatz suchen / 3  Belly head: find a landing spot`. First time at a head, once: `Du schaust jetzt durch eine Kamera auf dem Rumpf. Es gibt drei: Mast, Bauch und Heck. / You are now looking through a camera on the hull. There are three: mast, belly and stern.` F1 lists the crew's keys and the crew's gamepad buttons.

### 5.3 Give power
Space at a head, held 0.4 s, lasts 6 s, own pause 10 s (ring on screen). Goes to whatever the crew needs, in this order: a friend whose beam is on a target (measuring and breaking ×1.6), cooling when the hull is above 60 % heat (cools ×3, shaking -40 %), otherwise the pilot (speed limit ×1.25, no extra fuel; never acceleration, never autoland). Receiver sees `Kim gibt dir Kraft / Kim gives you power`. Two gifts at once do not add up, they extend. Several free heads are asked in turn: the offer passes on every 6 s.

### 5.4 The pilot
Everything as in solo. Additionally: digits show who sits where; marks and calls of the heads appear in the window. In cruise the pilot rolls the hull (Q/E, ±180°, the computed path stays) and sees one ring per head that wants a free line of sight (event `sight`, from `heads.target`): dashed = the hull is in the way, filled = free. The roll angle travels in `u.rate.z` while `u.cruise` is set.
Travel: any player can pick a target on the map → `Kim schlägt vor: Venus / Kim suggests: Venus`; the pilot starts with T. For others the objective reads `Der Pilotensitz startet den Reiseflug / The pilot starts the cruise`. If the pilot does not start within 45 s, T works for everyone.

### 5.5 Marks, phrases, help
- **Mark** (`pings.ts`): ray against terrain, colliders, scan points, machines, ice pieces, ship; named automatically `Kim: Horchposten / Kim: Listening post`; in space a direction. 6 s, two per person, 1.5 s apart. Through `ui.marker` with crew colour. Without a name for the place it reads `Kim zeigt hierher / Kim points here`, so nobody takes it for a second Kim; labels of marks rise above name tags. At the right edge every marker takes the nearest free height beside the crew list with its notes, the Listener panel and the prompts, if need be one column further in; a label whose point lies under the list hangs below it (`ui/markers.ts`, only in a crew; checked in `crewunit`). Name tags of friends who fade out of the picture fade with them.
- **Landing mark**: during a `land` goal a mark from a head on the ground becomes the landing target for `startAuto` and the pilot's marker. Judged at once from `terrain.normalAt`: `Flach genug / Flat enough`, `Zu steil / Too steep`, `Zu nah an der Station / Too close to the site` (keep-off rules of posts and sites, 14 m; 24 m from the place where the work after landing begins, also while the site is still loading) or `Zu weit weg / Too far` (more than 160 m from the site's landing point). After touchdown: `4 m neben der Marke / 4 m from the mark`.
- **Phrase wheel**: hold U (pad: Back held), eight phrases, sent as a number, shown in the reader's language over the head and in the subtitle strip (`tags.say`; while the wheel is open `input.still` holds the look): `Hier! / Here!` · `Hört ihr das? / Do you hear that?` · `Leise! / Quiet!` · `Ich mache das / I've got it` · `Hilfe! / Help!` · `Danke / Thanks` · `Bereit / Ready` · `Seht euch das an / Look at that`. No free text chat.
- **To the group**: I, on foot or in a capsule, more than 60 m from the group, no awake machine within 25 m: black 1 s, then 3 m behind the nearest friend.
- **Help up**: F 0.6 s at a friend who was knocked over. **Share air**: below 25 % the name tag shows it; F 2 s, both get the average. **Air at zero**: 25 s lying (station `down`), F 3 s by a friend gives a third of theirs; nobody comes: the rescue of today, only for that player.

### 5.6 Changing seats
Allowed: landed, in cruise, or higher than 300 m above ground, not during rescue, not within 6 s after an ice hit; always when the pilot is lost.
- Pilot away or lost: the first wish gets the seat at once. Otherwise the pilot sees `Kim möchte fliegen · F halten: tauschen / Kim would like to fly · Hold F: swap`, 8 s, no answer = no.
- Pilot outside while the ship stands: whoever is aboard and wishes gets the seat at once. The ship gets no closer to the story goal for 75 s (nobody talking, all aboard; about 47 s if it stands or hovers; every new pilot starts from zero): the others are offered the controls in turn, 20 s each, `Lea fliegt gerade nicht. Übernehmen / Lea isn't flying right now. Take over`, key 1; from 90 s on, no answer from the pilot = yes (`bord.stuck`).
- After each finished mission: `Tauschen? Kim fliegt weiter. / Swap round? Kim flies next.` The next slot becomes pilot after 8 s unless one player presses F (`F  So lassen / F  Keep it as it is`).
- New holder starts from the newest received sample extrapolated to now, picture blended over 300 ms; old packets are ignored by the seat epoch.
- Pilot lost in flight: after 3 s the host's client takes the seat and brakes; under 400 m above ground it starts autoland. The host only keeps the controls (30 s, given at once to the first wish). Values of `signal('seat')`: 0 up, 1 wish, 2 the pilot offers the controls (2, 3 or 4 pressed at the controls, 20 s), 3 the host keeps them for a lost pilot; `signal('rot')`: [1, next] proposal, [2] keep, [3, next] now. `seats.ts` starts the rotation itself when a mission ends. Everyone else gets an offer for as long as the controls are kept (`crew.ui.offer`, id `seat_free`): `1  Der Pilotensitz ist frei: Steuer übernehmen / 1  The pilot's seat is free: take the controls`; it goes when somebody sits there.

### 5.7 Finds
One find per long cruise (m0, m2, m3, m4, m6, m8, m9), text only, never while someone speaks; the cruise is lengthened to talk + 9 s per find + 9 s if needed. Sequence: heads hear it faintly (`receiver.extra`), the pilot gets a ring, a head measures 2 s, a sentence appears for all, log table `Funde 5 / 7 / Finds 5 of 7`. The second and third head get the same target with their own beam (fills add up). Missed ones: offered again in free roam. All targets exist in `BODIES`.
| id | cruise, target | Deutsch | English |
|---|---|---|---|
| `find_erde` | m0, earth | Die Polarlichter der Erde senden, stärker als jeder Radiosender. Am Boden merkt man nichts davon, die Lufthülle hält es ab. | Earth's auroras transmit, more strongly than any radio station. On the ground you never notice, because the upper atmosphere blocks it. |
| `find_sonne` | m2, sun | Das Radiorauschen der Sonne wurde 1942 entdeckt. Man hielt es zuerst für einen Störsender. | The Sun's radio noise was discovered in 1942. At first it was taken for enemy jamming. |
| `find_luecke` | m3, earth | Erde und Mond. In die Lücke dazwischen passen im Mittel alle anderen Planeten, nebeneinander. Knapp. | Earth and the Moon. On average, all the other planets would fit into the gap between them, side by side. Just about. |
| `find_jupiter` | m4, jupiter | Jupiters Radioausbrüche wurden 1955 zufällig entdeckt. Der Mond Io löst viele davon aus. | Jupiter's radio bursts were discovered by accident in 1955. Many of them are set off by its moon Io. |
| `find_saturn` | m6, saturn | Saturns Radiotakt sollte verraten, wie lang ein Tag dort dauert. Dann änderte sich der Takt. Der Tag nicht. | Saturn's radio pulse was supposed to tell us how long a day lasts there. Then the pulse changed. The day didn't. |
| `find_uranus` | m8, uranus | William Herschel fand Uranus 1781 von seinem Garten aus. Er hielt ihn für einen Kometen. | William Herschel found Uranus in 1781, from his garden. He took it for a comet. |
| `find_neptun` | m9, neptune | Neptun wurde 1846 erst berechnet und dann gesehen. Seitdem hat er die Sonne noch keine zwei Mal umrundet. | In 1846, Neptune was calculated first and seen afterwards. It hasn't been round the Sun twice since. |

Second job in every cruise: **hold the line**. During a radio talk with Falk one head keeps Earth in the centre (`Leitung halten: Erde in der Mitte / Hold the line: keep Earth centred`). Off centre, Falk only gets noisier; text and progress stay. Third job: Listener and beam on the find. Repairs (5.8) fill the rest.

### 5.8 Small repairs (`repair.ts`)
After lightning, an ice hit, a hard landing or a crash one thing in the cabin or on the hull blinks for everyone who is not flying. Hold F, a mark runs along a line in heartbeat time, let go on the beat (±0.35 s): done. Missed: again. Effect: brings instruments back 1 s sooner, stops a rattle, clears ice from the head's window. Unrepaired things repair themselves after 25 s. Never two at once per player, never during talk that is marked quiet.
As built: everybody repairs their own thing; a tap shorter than 0.6 s counts as nothing. Lightning disturbs the own head picture and the first to finish brings the ship's power back 1 s sooner for all (event `repair`, value = kind); ice frosts the window only of those who were looking where the piece hit; after a landing faster than 4.5 m/s or a crash something rattles. F belongs to an offer, the ignition, a story step or an interaction first (the way out only while the story wants you outside); the repair waits hidden and its 25 s go on.

---
## 6. The missions: who does what

### 6.1 Rules for all stages
- **One is enough**: `go`, `use`, `scan`, `fight`, `post_*` count for the first who does it. Waiting for others only: `go` 3 s (8 s if somebody is within 40 m); *all still*, *all dark*, *common ignition*, the ascent in m5, the choice. In these only active players count, and each has a time limit.
- **Discoveries**: the first may look and measure at once. The line that names the discovery starts when more than half of those outside are within 25 m, at the latest after 25 s.
- **Own work** (`src/story/crew/jobs.ts`, m6 to m10 also `neben.ts`): `jobs(c, …)` offers each player small voluntary things of their own while the script talks or somebody else flies. A job has a place (`pilot`, `head`, `foot`, `dive`), a preferred head number `nr`, an own goal, objective, mark and bar; it shows only while `c.free` (or `over: true`), vanishes the moment the script wants something, and never uses keys. Building blocks: `look key power line fix sights survey landing tapping find`. What must reach everyone goes through `c.aside`. Goal kinds `key` (press or hold action `id`, after aiming at `pos`) and `tap` (F in heartbeat time) exist for this; bot and idle meter know them. `c.travel(…, { find, talk })` lengthens the cruise and starts the find once nobody speaks. An `over` job that stands above the script's own objective gives way after 45 s. Pilot jobs also run in cruise and on the ground: there the mouse turns the pilot's head, and `sees()` drops targets the windscreen or the heads cannot show. The lightning of m4 is set by the host 4 s ahead (`blitz1`, `blitz2`: time and heading) and struck on every machine by `jolts.hit(place, dark)`; `ab_1`, `ab_2` = charge drained. `schicht_0..2` = one cloud layer each, measured by one head at a time. The herd stands where the pilot's machine placed it (`herde_0..2`, `cloudlife` api `where`/`put`).
- **When nothing else is left** (`src/story/crew/sterne.ts`, called by `jobs` itself): `stars` offers one of 34 real stars with a true sentence about it, never the same twice in a session, only under a black sky and only as the `last` choice (job field `last`). `umsehen` lets those already aboard look for the ones still outside and says how far they have to go; the way to the launch countdown stays on the pilot's screen meanwhile (`c.asksHow`). `neighbour` = a look at the nearest companion on foot or in the capsules. On the three long dives of m5 every rank has work of its own (floor, light, neighbour, call, count, tap along, rear guard). A head job is only offered for places one of the ports can show, and nobody turns a head straight down well, so `voraus` aims ahead and down. `sky(c)` decides whether planets, course sightings and stars can be seen at all: in cruise, without an atmosphere, or high enough above it; never through clouds or daylight.
- Machine roles (texts, no assignment): `Krach machen: hüpfen / Make a racket: hop` · `Auf den Trichter zielen / Aim for the horn` · `Von hinten festhalten: F / Hold it from behind: F`. The machine goes for the loudest player: noise standing 0, walking 0.35, running 0.7, landing 1.0, fading over 1.5 s, divided by (6 m + distance); target changes only between phases and only for 30 % more. Holding the anchor 1.2 s from behind (≤ 2 m) makes the listening phase 1.6 s longer, once per cycle.
- Carrying: the carrier hears worse (`level` ×0.4), so somebody without a load finds the spot: every name tag shows that player's hearing as a small arc. If the carrier leaves, the host revokes the pick-up key and the thing lies at its first place again for everyone.
- "Longest gap" = longest time (estimate, 3 players) in which one player has no useful possible action. Test 13.4 measures it.

### 6.2 Table (P pilot; H1, H2, H3 heads; A, B, C, D anyone outside)
| Stage | 2 players | 3 players | 4 players | Keys, special rules | Gap s |
|---|---|---|---|---|---|
| **m0 boot** | everyone in the seat, dark; each holds F 1.3 s for an own part: P main bus, H1 sensor head | + H2 pumps | + H3 lights and hatches | `press_boot_0..3`; each lights a quarter of the cabin (`power`), LOT does the missing ones 20 s after the first. Lines `m0_01_c`, `m0_c1`, `m0_02_c`, `m0_03`, `m0_04_c`. **Heads work from the moment the power is on, also during the talk**; first target: Earth's lights | 12 |
| m0 lage | P Earth into the window (as solo), marker and bar only for P, the others read `Lea dreht das Schiff zur Erde / Lea is turning the ship towards Earth`; the heads search the sky, each something else: the Sun, daybreak, Venus, Mars, Jupiter (the Moon and Darmstadt are behind the Earth at that moment) | same | same | `keep erde`; private lines `m0_r m0_k m0_s` start with `m0_05` (pilot only) | 8 |
| m0 schub | common ignition, then P thrust 2.2 s, H1 first *give power* | same, all heads | same | `ignite`: all hold F while `m0_c3` runs; ignition at the end of the recording + 0; missing ones filled in by LOT; seats shake, everyone sees everyone. Then `m0_06` to P | 6 |
| m0 kurs | P starts cruise; H1 `find_erde` | + H2 holds the line | + H3 beam on the find | `m0_07`, `m0_08_c` | 14 |
| **m1 anflug** | P flies, H1 belly: landing mark | + H2 mast: calls the station, power for the last 200 m | + H3 stern: watches the dust, second mark | `m1_01..04` | 10 |
| m1 station | A antenna, B cabinet; whoever is done listens ahead | A carries, B listens ahead, C cabinet | D listens ahead too | `par`: `use_post_antenne` → `post_moon`; `go_rack` → `use_rack_door` → `use_rack_core`. Any order. `m1_06` at the cabinet, `m1_b2` when it stands, `m1_c1` 2 s after the pick-up. Done one: helps with marks, `Vorausgehen und hinhören / Go ahead and listen` | 15 |
| m1 signal | all hear it for the first time together; everyone taps the rhythm with F | same | same | tapping: 4 hits ±0.35 s of the 2.4 s beat, each hit lights the own Listener lamp and the friends' tags; no condition, ends with the lines; the prompt stands over the letterbox picture (`ui.prompt` with `film`), and F does nothing else meanwhile, not even at the ladder. Text at the end: `Drei Paar Ohren. Das ist die beste Antenne, die ich je hatte. / Three pairs of ears. That's the best antenna I've ever had.` (number of players in words) | 8 |
| m1 bericht | whoever is aboard first: lights on for the others, line, course checks; optional machine: racket + beam; then P climbs, H1 holds the line | + third role; H2 finds the relay satellite (Listener target straight up) | + second beam; H3 repairs | `off_moon` optional; machine asleep again 5 s into a launch count; `m1_f1 f2 10 11 12_c` | 14 |
| **m2 anflug** | private window `m1_r m1_k m1_s` (Mika: `Die anderen haben Post. / The others have mail.` and holds Venus in the window), then `find_sonne` | + line | + beam | `window` | 12 |
| m2 wolken | P holds 51 to 55 km for 8 s; H1 looks for dark streaks and marks | + H2 power as cooling, repairs | + H3 second mark | `keep hoehe`; the hull really gets hot here | 10 |
| m2 probe | P flies the marked streak, 7 s, then takes a second sample and climbs 1 km to see how high the threads live; H1 measures threads (own picture shows them large) | + H2 power into the collector (×1.6) | + H3 next streak ahead | `keep sammler`; `m2_03 04 05 07` | 12 |
| **m3 anflug** | cruise: `m2_06_c`, `m2_s`, `find_luecke`, line; landing as m1 | same | same | cruise long enough for both lines | 14 |
| m3 hoehle | A lights the wall from the side, B measures | + C second lamp from the other side: the colour comes out | + D third spot | `go_ueberhang`, `lampe` (any), `go_film`, `scan_rostschleier`; three film spots, one is enough for the story, all three for a log line | 12 |
| m3 schuerfer | racket + beam, 4 hits | three roles, 5 hits | with quality medium or high on the host a second machine wakes after hit 2 (needs 2), otherwise two horns open in turn | `off_mars`, `use_batterie`; lines `m3_f1 f2 f3`, then `m3_k` if Kim is on board; roles text: `Er geht auf das lauteste Geräusch los. / It goes for the loudest noise.` | 6 |
| m3 posten | A carries, B listens ahead | + C looks for the second-best place, marks | + D keeps the lamp on the ground ahead | `post_mars` | 14 |
| m3 peilung | P climbs; H1 searches Jupiter **while climbing** and then holds 4 s | + H2 line to Earth | + H3 Phobos as a second bearing | time jump before the bearing only if Jupiter is under the horizon; `keep peilung`, any head or the pilot's nose | 12 |
| **m4 anflug** | `m3_06`, `m3_08_c`, `find_jupiter`, line | same | + beam | | 14 |
| m4 wolken | P descends; the heads measure three layers of cloud below on the way (own work); H1 sees the charge 4 s before the strike and marks it; beam on it for 1 s: blackout 0.5 s instead of 1.6 s | + H2 same with the second strike, repairs | + H3 power | `blitz1`, `blitz2` by `decide`; `m4_l1` after the second | 14 |
| m4 schweber | P under 1900 m for 9 s; H1 measures | + H2 records its own animal | + H3 the young one | each head has an own recording of 9 s; the story needs one (`keep aufnahme`), all of them → log line | 10 |
| **m5 anflug** | `m4_07_c`; on the way **the radiation belt**: H1 finds the stream, P rolls the belly into it; landing as m1, Geiger ticks | both heads look for the stream | same | `guertel` (time and side, 10 s ahead), `strom`, `schild`; notes below | 14 |
| m5 kapsel | everyone to an own capsule, 4 m apart; who climbs in sits in it, and the friends see the dome close | same | same | `m5_c1` when the first is within 34 m (so it is over before the dive starts); whoever sits already checks the seals of the others from the seat; during the melt everyone equalises the pressure (hold F, let go on the beat); the first one in starts 15 s, others are then put in; `Dive.begin` when all loaded, at the latest 25 s | 12 |
| m5 wasser: grazers | one lights, one measures; ping E for all | + third keeps the motor off and listens (hears three times as far) | + second lamp | light only brings the colour out; pings show for everyone; `scan_eisweider` | 10 |
| m5 wasser: singer | each hears an own singer and pings it: it comes closer | same | same | gather within 60 m (≤ 20 s, then short black); all still 7 s, `keep still by all`, progress only pauses, 25 s at most; `m5_08_c 09`, `scan_saenger` | 12 |
| m5 wasser: Nereus **quiet** | capsules drift onto an arc of radius 5 to 7 m round the wreck, lamps dim | same | same | from `m5_11` to `m5_17`: no tasks, tags, pings. Split `m5_13 / m5_13_c`, `m5_17 / m5_17_c`; at the word "Mika." the view of all others turns to Mika's capsule for about 3 s, their lamps turn with it and its own lights rise (in the arc a neighbour is about 75° beside the wreck, so nobody would see it otherwise); Mika keeps looking at the wreck. Never replayed once `m5_13` was heard. Then `Auftauchen, wenn alle so weit sind / Surface when everyone is ready`: all F, or 40 s after the first | quiet 95 |
| m5 oben | aboard, 2 hours later, `m5_19 20`; P finds Jupiter overhead and lifts off early; H1 line to Earth | + H2 the crack they dived through | + H3 Saturn, the next course | own work only, no keys | 12 |
| **m6 ringe** | view; `find_saturn` first, then rings 10 s | + line | + beam | | 14 |
| m6 fontaene | P stays in the dense part, front beam; H1 upper half | + H2 lower half | + H3 stern | pieces from ±25° (solo), ±70° for 2, ±110° for 3 and 4, still 8 s warning, 6 at once; label `Steuerbord, oben / Starboard, high`; fill 45 s; hits hurt the sample 15 %; afterwards there is work above the south pole until the landing | 4 |
| m6 spalte | each measures an own fan | same | + light | `go_spalte`, `scan_faecher` (first), others for the log; then all still 6 s; one player who listens hears the third beat 6 s before LOT says it | 14 |
| m6 zurueck | aboard | same | same | | 10 |
| **m7 anflug** | P sees nothing in the haze, H1 belly calls the ground (haze does not affect the head below 8 km) | + H2 power, line | + H3 second mark | as m1 | 12 |
| m7 ufer | A carries the source, B goes to the shore and measures | + C finds dry ground | + D light | `par`: `use_quelle` → `use_quelle_ab`; `go_ufer` → `scan_filmtreiber` | 14 |
| m7 mast | 3 anchors for two, 34 s | one anchor each, 28 s; then each tightens the rope that creaks | + D holds the foot of the mast (sways half as much) | `post_titan`, `anker_0..2`, `seil_<n>`; F 0.8 s at the creaking rope within 4 s; two missed: the mast falls as in solo, everyone raises it | 6 |
| m7 mast, after the night | each stands at an own rope and hears one of the three voices; who walks to a friend hears theirs | same | same | `later` 22 h; `m7_05` | 14 |
| m7 nachricht **quiet** | stand together | same | same | figures turned to each other | quiet 40 |
| **m8 anflug** | `find_uranus`; then 24 s of ice out of the rings, as m6 but it costs nothing; the other head measures the moons ahead (body scans as in solo) | same | + beam | | 14 |
| m8 horchen | everyone switches off an own thing (F): P engines and lights, H1 head motor | + H2 pumps | + H3 cabin light | then each headset holds one of four voices with free look, 16 s in the own cone 0.22; the voice of each who holds joins for everyone; missing voices LOT holds. `keep` per rank, 130 s at most | 10 |
| m8 brief **quiet** | the mail, 6.3 | same | same | | one key |
| **m9 neptun** | `find_neptun`, `m9_01` | + H2 measures Triton | + beam | | 14 |
| m9 landung | landing in the dark: belly lamp, mark | + mast looks for the ice field | + stern | as m1 | 12 |
| m9 eis **quiet** | all lamps out (`keep dunkel by all`, 90 s at most), everyone finds their own voice in the ice and stands on it | same | same | voices on positions 6 m around `klareis`; the echo: `m9_06 / m9_06_c`, not skippable | quiet 90 |
| m9 wahl | section 9 | | | | talk |
| m9 folge | own pulse, listening, or folding up the knocker | same | same | section 9 | 14 |
| **m10 aufbruch** | common ignition without a count: all hold F within 2 s of each other (≤ 6 s, then LOT helps); cruise: heads turn to the listening posts one by one, F sends the beat back, **the pilot too** | same, each other posts | same | `ignite2`; `ship_exit` blocked until then; `m10_01_c 02 c1 s k r1 r2 03` over it; posts answer under the voices | 12 |
| m10 erde | view, `m10_a_c / b_c 04 05_c`, credits, end screen | same | same | everyone closes the end screen alone; free roam starts for all when more than half did, 60 s at most | quiet 60 |
| **free roam** | posts, sleeping machines (Callisto, Ganymede), finds missed | roles as above | two teams at one site | `Posts.offer` for whoever climbs out first; destination 5.4 | open |

As built, m6 to free roam (where it differs from the table, this counts):
- Own work on cruises, in orbit and on foot comes from `jobs.ts` and `neben.ts` (`hear`, `lausche`, `senden`, `netz`); it needs at most one key and never blocks the story. `senden` belongs to a head, because Earth is nearly always astern and out of the pilot's sight; the pilot gets it only while Earth is in front of the window, and once is enough for everyone (key `gesendet`).
- m6: `strahl` = somebody has found the densest jet, `mess` = each measures an own fan (`eachScan`), `aufnahme` = the recording everyone holds together.
- m7: a third player taps the ground for a dry spot (`klopf_0..2`); the carrier waits for it 45 s at most. After the night each stands at an own rope, key `seile`.
- m8 horchen: `aus` (each switches off an own thing), `stille`, then `stimme_1..4`: which voices a player gets, and in which order, follows from the character, Mika has the heart. After 100 s LOT holds the missing ones.
- Voices of a source: `voices < 0` is a bit mask, minus the sum of 1 heart, 2 Enceladus, 4 Titan, 8 Uranus, 16 Triton. Solo uses only the counts 1 to 5 as before.
- m8 brief: a kept letter leaves Mika's computer in no form, neither in the state card nor in the save of the others (`book.shared` must contain `m8_05`).
- m9 eis: key `platz`, each stands on the place of the own voice. m9 wahl: the rings are visible while LOT speaks `m9_08_c`, but standing in one counts only 5 s after it.
- m5 anflug, the belt: the host settles `guertel` = [crew time, roll angle of the stream] 10 s ahead, [0, 0] if the rest of the trip is too short. A head that finds the marker settles `strom`; from then on the pilot sees it and rolls (Q, E) until it lies at the bottom, `schild`. Shielded: a sentence. Not shielded: the heads are blind for a moment and one thing breaks (small repair, 5.8). Nothing is lost for the story.
- m5 kapsel: site api of `conamara` `spare(n)` shows n more capsules (built only in a crew), `shut(i)` closes a dome, `seat(i)` gives eye point and view, anchors `capsule_1..3` (where to board) and `dicht_0..3` (seals). Who has boarded sits there with clip `sit`; after the dive each stands again where they climbed in (`dive.begin(from)`).
- m8 anflug, the rings: key `ringe` = the hits. `ice.begin({ shield: 24 })` is the ice of m6 as a mere obstacle: no sample, hits only count and shake. It runs in the stage's own background, the course to Uranus goes on.
- **Cross bearing** (`jobs.ts cross`): twice per trip everyone at a head, and the pilot with a look, holds a different planet at the same time; `kreuz_1`, `kreuz_2` hold body and angle per player. The host closes it 2 s after the last one holds, or after 10 s with two. Result as one sentence for all. Stars come only every 20 s in cruise and only after 5 s without own work (job field `lull`), rolling every 20 s: the same gesture used to come far too often in one evening.
- A job that already runs is kept for 14 s or once it has begun to fill; only a `first` job (danger, somebody waits for you) takes its place.
- m9 eis: on the way out everyone can tap the ice (`eis_klopf_0..2`), each spot sounds a little deeper. m9 wahl: whoever steps into a ring reads at once `Du stehst bei Antworten. / You are standing at Answer.` with a bar that fills, and everybody sees who stands where.
- The walk back to the ship after everything is done and said (m6 zurueck, m7 nachricht, m10 aufbruch) lasts 22 s at most (`BACK`, last argument of `c.aboard`), then everyone is aboard. m10 aufbruch: the line home comes when Earth is a disc (2.2 million km), `c.travel({ within, trip, close })`; before it all own work stops. m10 erde: everyone is put into the cabin view (`heads.seat(true)`), so nobody watches the end through the mast head.
- m9 folge, answer: first everyone at the knocker puts a hand on it, key `hand`; whoever wanted to listen walks out onto the clear ice instead. The time limit runs at half speed until all have arrived, 45 s at most; once the first hand is down, whoever is still far away is waited for 16 s at most, and those who are done get the job `fehlt` (look out for the missing one and hear how far it is), as with the capsules in m5.
- m10 aufbruch: one key `gruss_<post>` per listening post; when all are greeted, F taps the beat, which the others hear. A post somebody has already reached is not offered again; the count is shared.
- In a cine, a friend who stands within 3.5 m in front of the camera fades out (`figures.ts blocks`): nobody can step aside then.
- Both quiet scenes after the choice end at one shared moment (`c.stamp` + `c.endAt(end, least)`), and their recordings are fetched beforehand (`radio.ready(ids)`): every line that loads late pushes back what follows, and from 4 s on the late player would start the next stage anew. The quiet scenes of m1 `signal` and m5 `wasser` do the same with a shared moment before nearly every line: a late player only gets shorter pauses. Check: `--suite faelle --only "stille Szene"` (one line needs 3 s per recording; all start within 1.2 s).
- Recordings where everybody should be silent (`c.hush`): signs stay, LOT reports who left or came back only afterwards.
- Free roam (`src/story/crew/frei.ts`): each player gets a different suggestion of what is still open (sleeping machine, world without a post, long trip with a find) for 25 s, a new one after 90 s; F sends it to the pilot. LOT's line `free_b1` is heard by all as soon as the first one stands on a world without a post.
- Places settled by the host (`c.place`) carry the body as fourth number (index in `BODIES`): someone who has just come back still stands where their save was.
- Posts: if two place one while no host decides, the claim of the lowest seat holds on every computer until there is a decision; if a new host decides differently, everyone's post moves there (`posts.shift`, event `post` / `moved` with `alone: true`, things on its cable stay). Check: `--suite trouble --only "Fahrt 4 +5" --stoerung starr --from m7/ufer --until m7/nachricht`.
- The ship is stuck (`bord.stuck`): counted on the goal of the stage (`ctx.asks`), not on somebody's own work; at half speed while anyone is outside.
- A cruise started alone while the line was cut is dropped 1.2 s after the return if the others' pilot is not in cruise (`cruise.ts drop`).
- Calls (barks) never fall into a quiet scene, not even for someone who runs behind the host.

### 6.3 m8, the mail (`mail.ts`)
`m8_c1` for all → `window`: Mika `m8_04`, Robin `m8_r1 m8_r2`, Kim `m8_k1 m8_k2`, Sascha `m8_s1 m8_s2`. Then Mika hears `m8_06_c`, `m8_c2` with the prompt `F halten: nur für mich / Hold F: keep it to myself` (12 s in all). Not held: `m8_05` for everyone. Held: `m8_05` only for Mika, at the same time as the others decide.
Others, 12 s: Robin and Sascha `F halten: allen vorspielen / Hold F: play it for everyone`, Kim `Halten: die anderen mithören lassen / Hold: let the others listen in`. Default: private.
Shared ones play in the order `m8_05`, `m8_r2`, `m8_k2`, `m8_s2`; with four players at most two of the last three at once, the rest is laid into the friends' log with a play key. Private: `Robin behält es für sich. / Robin is keeping it private.`, for Kim `Kim hat etwas gesendet und sagt nicht, was. / Kim has sent something and isn't saying what.` Kim's instruction is sent in any case at the end of the stage. Whoever joins during the letters waits with the others and hears their own if there is time left. Whole stage: 60 to 110 s. During it everyone sees the others in their seats.

---
## 7. Scaling, waiting, leaving

### 7.1 Who counts
**Away** = 90 s without any input; the player sees `Noch da? / Still there?` with a key after 75 s. In quiet scenes, cine and the choice only a hidden tab, an open menu (5 s) or a lost connection counts as away. Away players do not count for *all*, *most*, `scale`; machines ignore them; they use no air; LOT does their part. An empty set never fulfils *all*: then the host's own player counts.
### 7.2 Menus
Esc opens the same menu, title `Menü / Menu`, line `Die anderen fliegen weiter. / The others carry on.`; tag `im Menü / in the menu`. `UI.syncPause` never sets `paused` in a crew. Losing the mouse pointer does not open the menu: only `Klicken zum Weiterspielen / Click to continue`. Photo mode does not stop the world. If the pilot opens the menu in flight the ship brakes; autoland and cruise go on.
Menu entries in a crew: Weiter · Karte · Logbuch · Foto · `Mannschaft / Crew` (names, code, link, seats, lock, `Entfernen / Remove` for the host) · Einstellungen · Steuerung · `Schiff verlassen / Leave the ship`. Changing the language reloads and rejoins with the same key.
### 7.3 Aboard, launch in 10
`aboard` is fulfilled when the pilot's seat is taken by someone aboard and all active players are aboard. Pilot aboard and at least one missing: Space on the ground starts `Start in 10 / Launch in 10` for all (`signal launch`, host clock in `s`), `bark_c_launch` once. At 5 s awake machines go to sleep. At 0 those outside get a short black screen and sit in their seat. Everyone aboard: starts at once. On the ladder and right below it companions standing in one's own camera are not drawn. If nobody aboard holds the seat for 20 s while someone else is aboard, the seat is offered. Away and lost players are fetched silently. Cruise needs all aboard, same count.
### 7.4 Losing people
| What | After | Then |
|---|---|---|
| packets missing | 3 s | tag grey, figure stands still |
| still missing | 8 s gone from `peers()` or 20 s silent | lost: `bark_c_leave`, slot, colour, character kept for the evening (by the mark in `r`), carried thing returned (6.1), numbers fall at once. Until then nobody stands still at a stage change: a host silent for 3 s is skipped by whoever finished the stage, as soon as another player is heard exactly one run ahead; a ship whose pilot went silent during touchdown is set down locally; a cruise waits for its own ground |
| `loading` was set before | up to 60 s, 20 s if gone from `peers()` | not counted as lost |
| own line down | 3 s | plays on alone as a host with epoch 0, which yields to every other claim; the others are lost without messages; after 8 s back without another host it claims `epoch + 1`; if another host is there and one key was settled differently meanwhile, the stage starts again from the host's keys and the host's card replaces posts and flags. Who follows a host with epoch 0 on the way back says nothing yet; the change is announced only for a real claim, and only if it is somebody else than before |
| own line back after less than 20 s | | silence counts anew from that moment, because after a restart of `start.mjs` the others reconnect one after another: no messages, same host; if the host took over the ship only because of its own gap, the pilot gets the seat back |
| comes back | | same slot (by the old key, checked against the marks in `r`, also by a host that joined later; a player with the same name but without the key gets that slot only when it is free for everyone after 60 s; whoever was let in by a stand-in host that the returning old host does not know keeps playing and proves the key again, up to 12 s), black screen, catch-up, `bark_c_back` |
| **host** lost | same times | lowest remaining slot that is not away: `epoch + 1`, keeps `run`, `s`, `jd`, takes over machines, ice, storm from the last `o`, `w`, `i`; its script is already at the same place. The next ones wait 3 s longer per rank, a new host listens 1 s before it decides, and for 10 s it accepts keys the old one had settled. Two claims: higher epoch, then lower slot; but whoever sits in a ship stays with the host it hears, as long as nobody shows a higher epoch, and takes a seated player's seat from its own list, not from the claim. Old host back: joins as member; if it had already opened the ship again, it gives that empty ship up as soon as the running one appears and proves its old seat with the stored key (the new key is stored only once somebody else is aboard). Somebody missing from the new host's list is told so after about 12 s (until then it tries to prove its seat). Text `Lea hält jetzt die Verbindung. / Lea is holding the connection now.` |
| host leaves by menu or tab becomes too slow | at once | same path, without waiting |
| pilot reloads, or holds the seat but says nothing about the ship for 5 s | at once | the seat goes to nobody, the host sends the ship; the pilot gets the seat back once in the current run. Nobody ever enters with an own untouched ship: joiners wait for the first `u` |
| pilot cut off during a cruise | | travels on alone; if the new pilot stretches the end because the ground is still loading, the old one joins the trip again and arrives with the others |
| pilot lost | 3 s | 5.6 |
| **Mika** gone | 120 s (30 s at the choice) | the first other active player takes the role "Mika's word" for the choice; the character stays Mika's, no line is changed |
| only one left | | goes on alone in crew mode with the numbers for 1; the code stays open |
| removed by the host | at once | stays out, also under every later host (the last 4) |

---
## 8. Story changes

### 8.1 Principles
- Existing recordings stay. 53 lines are new: 19 replace a solo line in a crew, 34 are additional. 4 of the 19 reuse the English recording. All must work as subtitles alone: a missing recording is not a blocker, a missing text is.
- LOT explains once (`m0_c1`) that "Du" means the listener and "Mika" means Mika. Around 60 solo lines become right by that.
- Everyone has a thread with a hint (m0, m2), a letter (m8) and a payoff (m10). A character who is not on board is never mentioned. The core story stays Mika's.
- `Radio` log shows what the player heard; shared letters are added for all.
- Order of recording if time is short: `m0_c1`, `m0_c3`, then the 15 replacements that need a German and an English take and the 4 German-only ones, then `m9_*`, then the threads, then barks.
- Voice direction: split pairs (`m5_13/_c`, `m5_17/_c`, `m9_06/_c`, `m9_a1/_c`) must match the original in distance, loudness and pace; if `m5_13_c` cannot be matched, everybody hears `m5_13_c`. `m0_c3`: even count, one number per second, ignition at the end of the file. Falk to Robin: closer to the microphone, half as loud, no radio pips. `m10_r1`: Johanna's working voice as in `m5_14`. `m8_k2`: quoted report in LOT's voice, slower, no robot effect. `m8_s2`: Falk reads, she does not act. English "Lenz" as "Lents".
- Solo lines only for the pilot: `m0_05 m0_06`. Only for Mika at first: `m8_04 m8_05`.

### 8.2 The 53 lines: id, speaker, trigger, audience
| id | who | trigger | audience |
|---|---|---|---|
| `m0_01_c` | lot | m0/boot, same place as m0_01 | all |
| `m0_02_c` | falk | m0/boot, as m0_02 | all |
| `m0_04_c` | falk | m0/boot, as m0_04 | all |
| `m0_08_c` | falk | m0/kurs, cruise starts, as m0_08 | all |
| `m1_12_c` | falk | m1/bericht, as m1_12 | all |
| `m2_06_c` | falk | m3/anflug, cruise starts, as m2_06 | all |
| `m3_08_c` | falk | m4/anflug, cruise starts, as m3_08 | all |
| `m4_07_c` | falk | m5/anflug, cruise starts, as m4_07 | all |
| `m5_08_c` | lot | m5/wasser, singer arrives, as m5_08 | all |
| `m5_13_c` | lot | m5/wasser, turning point; Mika hears m5_13 at the same moment | all but Mika |
| `m5_17_c` | lot | m5/wasser, after Johanna; Mika hears m5_17 | all but Mika |
| `m8_06_c` | falk | m8/brief, after m8_04, before m8_c2; emits the base id for all | Mika |
| `m9_06_c` | lot | m9/eis, the echo; Mika hears m9_06 | all but Mika |
| `m9_08_c` | lot | m9/wahl, first person at the knocker, as m9_08 | all |
| `m9_a1_c` | lot | m9/folge, answer; Mika hears m9_a1 | all but Mika |
| `m10_01_c` | falk | m10/aufbruch, as m10_01 | all |
| `m10_a_c` | falk | m10/erde, answer, as m10_a | all |
| `m10_b_c` | falk | m10/erde, listen, as m10_b | all |
| `m10_05_c` | lot | m10/erde, as m10_05 | all |
| `m0_c1` | lot | m0/boot, right after the power is on, before m0_02_c | all |
| `m0_c3` | lot | m0/schub, common ignition. Ignition falls on "Eins / One" | all |
| `m1_c1` | lot | m1/station, 2 s after somebody has picked up the antenna, never over m1_06 | all |
| `m5_c1` | lot | m5/kapsel, first person within 15 m of the capsules, after m5_03 | all |
| `m8_c1` | lot | m8/brief, start | all |
| `m8_c2` | lot | m8/brief, after m8_06_c | Mika |
| `m9_c1` | lot | m9/wahl, everyone stands on the same side for 3 s | all |
| `m9_c2` | lot | m9/wahl, everyone has chosen, not the same side | all |
| `m9_c3` | lot | m9/folge, answer, after m9_a1; only if somebody besides Mika stands at the knocker | everyone at the knocker |
| `m9_c4` | lot | m9/folge, answer, same moment as m9_c3 | everyone who stood on the clear ice |
| `m9_c5` | lot | m9/folge, listen, before the long silence | everyone who stood at the knocker |
| `m10_c1` | lot | m10/aufbruch, everyone aboard, before the second common ignition | all |
| `bark_c_down` | lot | somebody lies on the ground (knocked over in a fight, or air at zero); cooldown 120 s | everyone else within 60 m |
| `bark_c_launch` | lot | pilot starts the launch count while somebody is outside; cooldown 400 s | all |
| `bark_c_leave` | lot | a player is lost (7.4) or leaves | all |
| `bark_c_back` | lot | a player joins or comes back | all |
| `m0_r` | falk | m0/lage, start (parallel with m0_05 for the pilot, m0_k, m0_s) | Robin |
| `m1_r` | falk | m2/anflug, cruise starts (parallel with m1_k, m1_s) | Robin |
| `m8_r1` | falk | m8/brief, letter part 1 (parallel with m8_04) | Robin |
| `m8_r2` | falk | m8/brief, letter part 2, right after m8_r1 | Robin, then all if Robin passes it on |
| `m10_r1` | johanna | m10/aufbruch, cruise home, after m10_k; only if Robin is on board | all |
| `m10_r2` | falk | right after m10_r1 | all |
| `m0_k` | lot | m0/lage, start | Kim |
| `m1_k` | lot | m2/anflug, cruise starts | Kim |
| `m3_k` | lot | m3/schuerfer, battery is out, after m3_f3; only if Kim is on board | all |
| `m8_k1` | lot | m8/brief, letter part 1 | Kim |
| `m8_k2` | lot | m8/brief, letter part 2, right after m8_k1 | Kim, then all if Kim passes it on |
| `m10_k` | lot | m10/aufbruch, cruise home, after m10_s; only if Kim is on board | all |
| `m0_s` | lot | m0/lage, start | Sascha |
| `m1_s` | lot | m2/anflug, cruise starts | Sascha |
| `m2_s` | falk | m3/anflug, right after m2_06_c; only if Sascha is on board | all |
| `m8_s1` | falk | m8/brief, letter part 1 | Sascha |
| `m8_s2` | falk | m8/brief, letter part 2, right after m8_s1 | Sascha, then all if Sascha passes it on |
| `m10_s` | falk | m10/aufbruch, cruise home, after m10_02; only if Sascha is on board | all |

### 8.3 The 53 lines: texts, ready for `lines.json`
Append at the end of the file in this order; never change the order of older lines. `crew: 1` = never requested in solo. `for` = base id. `to` = only this character. `not` = everyone except. `enVoice` = English recording to reuse. Lines whose audience depends on the moment (`m9_c3 c4 c5`, `bark_c_down`) are chosen by the script.
```json
[
  {"id": "m0_01_c", "who": "lot", "text": "Guten Morgen, Mika. Guten Morgen, Besatzung. Bordzeit sechs Uhr zwölf, erster März 2080. Die Kormoran ist wach. Ihr offenbar auch.", "en": "Good morning, Mika. Good morning, crew. Ship's time is twelve minutes past six, the first of March, 2080. The Kormoran is awake. So are you, by the look of it.", "crew": 1, "for": "m0_01"},
  {"id": "m0_02_c", "who": "falk", "text": "Kormoran, hier Darmstadt. Ines Falk am Pult. Schön, eure Werte zu sehen. Mika hat den ruhigsten Puls an Bord. Meinen verrate ich euch nicht.", "en": "Kormoran, this is Darmstadt. Ines Falk at the desk. Good to see your readings. Mika has the calmest pulse on board. I'm not telling you mine.", "crew": 1, "for": "m0_02"},
  {"id": "m0_04_c", "who": "falk", "text": "Die Station Daedalus ist unbemannt, und die Datenrate ist ein Witz. Wir brauchen den Speicherkern. Ihr seid am nächsten dran.", "en": "Daedalus station is unmanned, and its data rate is a joke. We need the memory core. You're the closest.", "crew": 1, "for": "m0_04", "enVoice": "m0_04"},
  {"id": "m0_08_c", "who": "falk", "text": "Darmstadt an Kormoran: Freigabe für Transfer. Guten Flug, euch allen. Und grüßt mir die Rückseite.", "en": "Darmstadt to Kormoran, you are cleared for transfer. Safe flight, all of you. And say hello to the far side for me.", "crew": 1, "for": "m0_08"},
  {"id": "m1_12_c", "who": "falk", "text": "Ihr bekommt grünes Licht für das ganze System. Unterwegs brauchen wir Vergleichsmessungen. Erst Venus, dann Mars. Hört überall hin.", "en": "You have a green light for the whole system. We'll need comparison readings on the way. Venus first, then Mars. Listen everywhere.", "crew": 1, "for": "m1_12", "enVoice": "m1_12"},
  {"id": "m2_06_c", "who": "falk", "text": "Wir haben die Bilder. Hier weint gerade ein Mikrobiologe auf meine Tastatur. Ihr seid die ersten Menschen, die das sehen. Merkt euch, wer neben euch sitzt.", "en": "We have the pictures. There's a microbiologist crying on my keyboard. You're the first human beings ever to see this. Remember who was sitting next to you.", "crew": 1, "for": "m2_06"},
  {"id": "m3_08_c", "who": "falk", "text": "Ab jetzt wird die Leitung lang. Wenn ihr bei Jupiter seid, ist mein Guten Morgen eine Dreiviertelstunde alt. Passt aufeinander auf, so lange kann ich es nicht.", "en": "From here on, it's a long line. By the time you reach Jupiter, my good morning will be three quarters of an hour old. Look after each other, because for that long I can't.", "crew": 1, "for": "m3_08"},
  {"id": "m4_07_c", "who": "falk", "text": "Kormoran, Darmstadt. Wenn das ankommt, seid ihr wohl schon unterwegs nach Europa. Wir haben eure Aufnahmen auf die große Wand gelegt. Niemand geht nach Hause.", "en": "Kormoran, Darmstadt. By the time this arrives, you're probably on your way to Europa. We've put your pictures up on the big wall. Nobody is going home.", "crew": 1, "for": "m4_07", "enVoice": "m4_07"},
  {"id": "m5_08_c", "who": "lot", "text": "Alle still. Etwas Großes. Es hat keine Augen, aber es weiß, dass ihr da seid. Es liest das Feld eurer Kapseln.", "en": "Everyone, hold still. Something big. It has no eyes, but it knows you're here. It's reading the field around your capsules.", "crew": 1, "for": "m5_08"},
  {"id": "m5_13_c", "who": "lot", "text": "Es ist ein Herz. Ein sehr junges, vierundzwanzigste Woche. Verlangsamt, damit es im Wasser weit trägt. In der Datei steht ein Name. Mika.", "en": "It's a heart. A very young one, twenty-fourth week. Slowed down, so it carries a long way in water. There's a name in the file. Mika.", "crew": 1, "for": "m5_13", "not": "mika"},
  {"id": "m5_17_c", "who": "lot", "text": "Es war nie eine Nachricht an uns. Es ist eine Antwort. Sie singen seit sechsundzwanzig Jahren Mikas Herz zurück.", "en": "It was never a message to us. It's an answer. For twenty-six years they've been singing Mika's heart back.", "crew": 1, "for": "m5_17", "not": "mika"},
  {"id": "m8_06_c", "who": "falk", "text": "Das lag in ihrem Nachlass. Ich wollte warten, bis du weit genug draußen bist, um es in Ruhe zu hören. Weiter draußen als ihr war noch niemand.", "en": "That was among her things. I wanted to wait until you were far enough out to hear it in peace. No one has ever been further out than you.", "crew": 1, "for": "m8_06", "to": "mika", "enVoice": "m8_06"},
  {"id": "m9_06_c", "who": "lot", "text": "Jetzt. Das ist es. Mikas Herz, Europa, Enceladus, Titan, Uranus. Und Triton. Es ist ein Lied geworden.", "en": "Now. This is it. Mika's heart, Europa, Enceladus, Titan, Uranus. And Triton. It has become a song.", "crew": 1, "for": "m9_06", "not": "mika"},
  {"id": "m9_08_c", "who": "lot", "text": "Der Klopfer steht auf dem Eis. Ihr könnt antworten. Oder wir packen ihn ein und hören zu, was sie ohne uns tun. Jeder für sich zuerst, dann zusammen. Ich habe dazu eine Meinung, aber es ist nicht mein Herz.", "en": "The knocker is standing on the ice. You can answer. Or we pack it up and listen to what they do without us. Each of you first, then together. I do have an opinion, but it isn't my heart.", "crew": 1, "for": "m9_08"},
  {"id": "m9_a1_c", "who": "lot", "text": "Das ist Mikas Puls. Jetzt, in diesem Moment. Er ist langsamer geworden als damals. Das ist normal, sagt die Medizin.", "en": "That's Mika's pulse. Now, in this very moment. It's slower than it was back then. That's normal, says medicine.", "crew": 1, "for": "m9_a1", "not": "mika"},
  {"id": "m10_01_c", "who": "falk", "text": "Kormoran. Es ist vier Uhr früh hier, und der Raum ist voll. Alle haben es gehört. Kommt nach Hause.", "en": "Kormoran. It's four in the morning here, and the room is full. Everybody heard it. Come home, all of you.", "crew": 1, "for": "m10_01"},
  {"id": "m10_a_c", "who": "falk", "text": "Europa sendet wieder. Seit gestern Nacht. Zwei Schläge, eine Pause und dahinter all die anderen. Wir haben nichts getan. Das wart ihr.", "en": "Europa is transmitting again. Since last night. Two beats, a pause, and behind it all the others. We didn't do anything. That was you, all of you.", "crew": 1, "for": "m10_a"},
  {"id": "m10_b_c", "who": "falk", "text": "Von Europa kommt ein neues Muster. Es hat nichts mehr mit uns zu tun. Die Leute hier streiten, ob man darüber traurig sein darf. Ich glaube, Johanna wäre stolz gewesen. Auf jeden von euch.", "en": "There's a new pattern coming from Europa. It has nothing to do with us any more. People here are arguing about whether it's all right to be sad about that. I think Johanna would have been proud. Of every one of you.", "crew": 1, "for": "m10_b"},
  {"id": "m10_05_c", "who": "lot", "text": "Willkommen zu Hause, ihr alle. Wohin als Nächstes?", "en": "Welcome home, all of you. Where to next?", "crew": 1, "for": "m10_05"},
  {"id": "m0_c1", "who": "lot", "text": "Wenn ich du sage, meine ich dich. Wenn ich Mika sage, meine ich Mika.", "en": "When I say you, I mean you. When I say Mika, I mean Mika.", "crew": 1},
  {"id": "m0_c3", "who": "lot", "text": "Zündung, und zwar gemeinsam. Alle halten, bis ich fertig gezählt habe. Drei. Zwei. Eins.", "en": "Ignition, and we do it together. Everyone hold until I've finished counting. Three. Two. One.", "crew": 1},
  {"id": "m1_c1", "who": "lot", "text": "Wer trägt, hört schlecht. Wer die Hände frei hat, geht voraus und sagt, wo es klarer wird.", "en": "Whoever is carrying can't hear well. If your hands are free, go ahead and say where it gets clearer.", "crew": 1},
  {"id": "m5_c1", "who": "lot", "text": "Johanna Arndt hat damals mehr Kapseln bestellt als nötig. In der Begründung steht: falls jemand mitkommt.", "en": "Johanna Arndt ordered more capsules back then than she needed. The reason given on the form is: in case somebody comes along.", "crew": 1},
  {"id": "m8_c1", "who": "lot", "text": "Es ist Post da, für jeden an Bord etwas. Ich lege sie jedem einzeln aufs Ohr. Was ihr davon weitergebt, ist eure Sache.", "en": "There's mail, something for everyone on board. I'm putting it on your headsets, one by one. What you pass on is up to you.", "crew": 1},
  {"id": "m8_c2", "who": "lot", "text": "Den zweiten Teil würde ich gern für alle spielen. Er gehört aber dir. Halt F, und er bleibt bei uns.", "en": "I'd like to play the second part for everyone. But it belongs to you. Hold F, and it stays between us.", "crew": 1, "to": "mika"},
  {"id": "m9_c1", "who": "lot", "text": "Einstimmig. Ich hatte mich auf eine Diskussion vorbereitet.", "en": "Unanimous. I had prepared for a discussion.", "crew": 1},
  {"id": "m9_c2", "who": "lot", "text": "Ihr seid euch nicht einig. Das ist kein Fehler. Redet darüber. Das letzte Wort hat Mika, denn mit Mikas Herz hat es angefangen.", "en": "You don't agree. That isn't an error. Talk it over. Mika has the last word, because it began with Mika's heart.", "crew": 1},
  {"id": "m9_c3", "who": "lot", "text": "Und jetzt, wer mag. Jeder, der es weitergibt, fügt etwas hinzu.", "en": "And now, anyone who wants to. Everyone who passes it on adds something.", "crew": 1},
  {"id": "m9_c4", "who": "lot", "text": "Du wolltest lauschen. Gut. Dann hör für uns alle hin, und sag Bescheid, wenn etwas kommt.", "en": "You wanted to listen. Good. Then listen for all of us, and tell us when something comes.", "crew": 1},
  {"id": "m9_c5", "who": "lot", "text": "Deinen Puls habe ich aufgehoben. Falls ihn hier einmal jemand braucht, weiß ich, wo er liegt.", "en": "I've kept your pulse. If anyone here ever needs it, I know where it is.", "crew": 1},
  {"id": "m10_c1", "who": "lot", "text": "Zündung. Diesmal zähle ich nicht. Ihr könnt das.", "en": "Ignition. I won't count this time. You know how.", "crew": 1},
  {"id": "bark_c_down", "who": "lot", "text": "Da liegt jemand. Hingehen, F halten, keine klugen Bemerkungen. Die übernehme ich.", "en": "Someone's down. Go over, hold F, no clever remarks. I'll handle those.", "crew": 1},
  {"id": "bark_c_launch", "who": "lot", "text": "Start in zehn Sekunden. Wer noch draußen steht, sitzt gleich drinnen. Fragt nicht, wie.", "en": "Launch in ten seconds. Anyone still outside will be sitting inside in a moment. Don't ask how.", "crew": 1},
  {"id": "bark_c_leave", "who": "lot", "text": "Ein Platz ist leer. Ich halte ihn warm und mache solange die Arbeit. Schlechter, aber pünktlich.", "en": "One seat is empty. I'll keep it warm and do the work in the meantime. Less well, but on time.", "crew": 1},
  {"id": "bark_c_back", "who": "lot", "text": "Wieder jemand mehr. Ich hatte mich gerade an die Ruhe gewöhnt.", "en": "One more on board again. I was just getting used to the quiet.", "crew": 1},
  {"id": "m0_r", "who": "falk", "text": "Robin, das hier ist der zweite Kanal. Auf dem ersten bin ich die Flugleitung, auf dem hier bin ich deine Mutter. Iss etwas.", "en": "Robin, this is the second channel. On the first one I'm flight control. On this one I'm your mother. Eat something.", "crew": 1, "to": "robin"},
  {"id": "m1_r", "who": "falk", "text": "Robin, nur für dich. Als Nereus verstummte, saß ich am Pult. Der letzte Eintrag im Protokoll ist von mir. Sag Mika noch nichts davon.", "en": "Robin, only for you. When Nereus went silent, I was at the desk. The last entry in the log is mine. Don't tell Mika yet.", "crew": 1, "to": "robin"},
  {"id": "m8_r1", "who": "falk", "text": "Robin. Ganz am Ende, in den letzten Daten von Nereus, ist der Ping zweimal zu hören. Einmal laut, und gleich danach noch einmal, leise. Ich habe ins Protokoll geschrieben: Echo vom Eis.", "en": "Robin. Right at the end, in the last data from Nereus, you can hear the ping twice. Once loud, and then straight after it once more, soft. I wrote in the log: echo off the ice.", "crew": 1, "to": "robin"},
  {"id": "m8_r2", "who": "falk", "text": "Ein Echo vom Eis braucht immer gleich lang. Dieses nicht. Das ist mir damals aufgefallen, und ich habe es niemandem gesagt, auch Johanna nicht. Es war die erste Antwort, Robin. Erzähl es Mika. Ich bekomme es nicht heraus, wenn der ganze Raum zuhört.", "en": "An echo off the ice always takes the same time. This one didn't. I noticed it then, and I never told anyone, not even Johanna. It was the first answer, Robin. Tell Mika. I can't get it out with the whole room listening.", "crew": 1, "to": "robin"},
  {"id": "m10_r1", "who": "johanna", "text": "Technisches Protokoll Nereus, letzter Eintrag, 2054. Die Kollegin Falk hat notiert: Echo vom Eis. Sie hat dabei gezögert. Ich habe nicht nachgefragt. Ab heute richten wir jeden Abend eine Antenne auf Europa, zehn Minuten. Offiziell zur Kalibrierung.", "en": "Technical log, Nereus, final entry, 2054. My colleague Falk has noted: echo off the ice. She hesitated as she wrote it. I didn't ask. From today we point an antenna at Europa every evening, for ten minutes. Officially, for calibration.", "crew": 1},
  {"id": "m10_r2", "who": "falk", "text": "Das stand im Archiv, eine Zeile unter meiner. Sechsundzwanzig Jahre, und ich habe nie weitergelesen. Meinen Eintrag habe ich berichtigt. Da steht jetzt: Antwort.", "en": "That was in the archive, one line below mine. Twenty-six years, and I never read on. I've corrected my entry. It now says: answer.", "crew": 1},
  {"id": "m0_k", "who": "lot", "text": "Kim. In deinem Vertrag steht, du reparierst alles, was hier kaputtgeht. Ich führe eine Liste. Sie ist lang.", "en": "Kim. Your contract says you fix whatever breaks around here. I'm keeping a list. It's a long one.", "crew": 1, "to": "kim"},
  {"id": "m1_k", "who": "lot", "text": "Kim. Ich habe den Quelltext der Schürfer gelesen. In Zeile vierhundert steht: Abschalten kommt später. Unterschrieben hast du. Ich sage es nur dir.", "en": "Kim. I've read the prospectors' source code. Line four hundred says: shutdown to follow. It's signed by you. I'm only telling you.", "crew": 1, "to": "kim"},
  {"id": "m3_k", "who": "lot", "text": "Übrigens hat er jeden Abend einen Bericht geschickt, über dreitausend Stück. Immer derselbe: kein Wasser, suche weiter. An Kims altes Postfach. Das gibt es seit der Pleite nicht mehr.", "en": "By the way, it sent a report every evening, more than three thousand of them. Always the same one: no water, still searching. To Kim's old mailbox. That hasn't existed since the bankruptcy.", "crew": 1},
  {"id": "m8_k1", "who": "lot", "text": "Kim. Von Menschen ist nichts für dich dabei, tut mir leid. Aber im Speicher des Schürfers vom Mars lag noch ein Bericht. Der letzte. Er ist von dem Tag, an dem wir dort waren.", "en": "Kim. There's nothing from people for you, I'm sorry. But there was one more report in the memory of the prospector on Mars. The last one. It's from the day we were there.", "crew": 1, "to": "kim"},
  {"id": "m8_k2", "who": "lot", "text": "Zitat: Wasser gefunden. Geringe Menge. Bewegt sich. Erbitte Anweisung. Neun Jahre hat er gesucht, und dann kam es zu Fuß. Die anderen von seiner Sorte warten auch noch auf eine Anweisung. Du könntest ihnen eine geben.", "en": "Quote: water found. Small amount. It is moving. Requesting instructions. Nine years of searching, and then it came on foot. The others like it are still waiting for instructions too. You could give them some.", "crew": 1, "to": "kim"},
  {"id": "m10_k", "who": "lot", "text": "Kim. Die Anweisung ist angekommen. Einundvierzig Schürfer haben sich abgemeldet. Zwei fehlen noch, auf Kallisto und Ganymed. Ich glaube, die wollen es persönlich hören.", "en": "Kim. The instruction got through. Forty-one prospectors have signed off. Two are still missing, on Callisto and Ganymede. I think they want to hear it in person.", "crew": 1},
  {"id": "m0_s", "who": "lot", "text": "Sascha. Dein Formular hat ein Feld für Lebenszeichen. Es ist das kleinste auf der ganzen Seite.", "en": "Sascha. Your form has a box for signs of life. It's the smallest one on the whole page.", "crew": 1, "to": "sascha"},
  {"id": "m1_s", "who": "lot", "text": "Sascha. Deine Doktorarbeit hieß: Leben in den Wolken der Venus. Abgelehnt, weil nicht überprüfbar. Ich erwähne es, weil wir jetzt dort hinfliegen.", "en": "Sascha. Your thesis was called: Life in the Clouds of Venus. Rejected, because it couldn't be tested. I mention it because that's where we're going now.", "crew": 1, "to": "sascha"},
  {"id": "m2_s", "who": "falk", "text": "Noch etwas, Sascha. Der Mikrobiologe auf meiner Tastatur ist Professor Lenz. Er lässt fragen, ob du die Arbeit noch hast.", "en": "One more thing, Sascha. The microbiologist on my keyboard is Professor Lenz. He'd like to know whether you still have that thesis.", "crew": 1},
  {"id": "m8_s1", "who": "falk", "text": "Sascha, ich lese dir etwas von Lenz vor. Er traut seiner Stimme nicht. Er schreibt: Ich saß damals mit am Tisch, als es um den Ping ging. Ich war der mit den Primzahlen.", "en": "Sascha, I'm reading you something from Lenz. He doesn't trust his voice. He writes: I was at the table back then, when we talked about the ping. I was the one with the prime numbers.", "crew": 1, "to": "sascha"},
  {"id": "m8_s2", "who": "falk", "text": "Ich wollte etwas, das niemand für Zufall hält. Johanna wollte etwas, das man gern hört. Für den Unterschied habe ich dreißig Jahre gebraucht. Schreiben Sie das in die Arbeit. Auf Seite eins.", "en": "I wanted something nobody could mistake for chance. Johanna wanted something you'd love to hear. It took me thirty years to understand the difference. Put that in your thesis. On page one.", "crew": 1, "to": "sascha"},
  {"id": "m10_s", "who": "falk", "text": "Sascha, die Arbeit ist angenommen. Lenz hat nur eine Anmerkung an den Rand geschrieben: Zwei ist auch eine Primzahl.", "en": "Sascha, your thesis has been accepted. Lenz wrote just one note in the margin: two is a prime number as well.", "crew": 1}
]
```

### 8.4 Log entries (crew runs only)
File `src/story/crew/log.json`, format as `log.json`. They do not count in the solo total; the crew counter counts only entries of characters on board. Facts line for all: `Erfunden / Invented`.
| id | kind | Deutsch: title, text | English: title, text | Unlocked |
|---|---|---|---|---|
| `pers_mika` | person | **Mika Arndt.** Fliegt die Kormoran. Geboren im Spätsommer 2049, wenige Wochen vor dem Start von Nereus. Hat das Fliegen gelernt, sobald es erlaubt war. | **Mika Arndt.** Flies the Kormoran. Born in late summer 2049, a few weeks before Nereus was launched. Learned to fly as soon as it was allowed. | m0 |
| `pers_robin` | person | **Robin Falk.** Funk und Gehör. Kann am Rauschen erkennen, welche Antenne sendet. Das liegt in der Familie, sagt Ines Falk. Robin sagt, es liegt an der Übung. | **Robin Falk.** Radio and hearing. Can tell by the noise which antenna is transmitting. It runs in the family, says Ines Falk. Robin says it's practice. | m0 |
| `pers_kim` | person | **Kim Osei.** Bordtechnik. Hat vor zehn Jahren für die Firma Nordkolk das Horchprogramm der Schürfer geschrieben. Es war die erste Stelle und die letzte in dieser Branche. | **Kim Osei.** Engineering. Ten years ago, wrote the prospectors' listening program for the Nordkolk company. It was Kim's first job in the business, and the last. | m0 |
| `pers_sascha` | person | **Sascha Demir.** Biologie. Hat drei Jahre über Leben in den Wolken der Venus geschrieben und danach vier Jahre lang Kläranlagen untersucht. Beides, sagt Sascha, sei Mikrobiologie. | **Sascha Demir.** Biology. Spent three years writing about life in the clouds of Venus, and then four years testing sewage plants. Both, says Sascha, are microbiology. | m0 |
| `brief_robin` | technik | **Letzter Eintrag, 2054.** „Echo vom Eis.“ Durchgestrichen im Jahr 2080, daneben in derselben Handschrift: „Antwort.“ | **Final entry, 2054.** "Echo off the ice." Crossed out in 2080, and next to it, in the same handwriting: "Answer." | `m10_r2` |
| `brief_kim` | technik | **Der letzte Bericht.** Schürfer, Mars, Tag 3.412: Wasser gefunden. Geringe Menge. Bewegt sich. Erbitte Anweisung. Antwort: Auftrag beendet. | **The last report.** Prospector, Mars, day 3,412: Water found. Small amount. It is moving. Requesting instructions. Reply: Assignment complete. | `m10_k` |
| `brief_sascha` | technik | **Seite eins.** „Ich wollte etwas, das niemand für Zufall hält. Johanna Arndt wollte etwas, das man gern hört.“ Randnotiz: Zwei ist auch eine Primzahl. | **Page one.** "I wanted something nobody could mistake for chance. Johanna Arndt wanted something you'd love to hear." Note in the margin: Two is a prime number as well. | `m10_s` |
`brief_sascha` has a second facts line: `Real: Primzahlen wurden tatsächlich als Erkennungszeichen vorgeschlagen, etwa von Carl Sagan in „Contact“ (1985). / Real: prime numbers really have been proposed as a sign of intelligence, for example by Carl Sagan in "Contact" (1985).`
Shown instead of the solo text in a crew: `tech_kormoran` begins `Expeditionsschiff, 2077 für eine Person in Dienst gestellt. Der zweite Sitz war für einen Ersatzanzug gedacht. Seit März 2080 sitzen dort Leute. / Expedition ship, commissioned in 2077 for a crew of one. The second seat was meant for a spare suit. Since March 2080 there have been people sitting there.` (rest unchanged) · `tech_lot_kapsel` = `Druckkugeln mit Schmelzkopf, jede für eine Person. Eine Frachtlandung hat sie vor Jahren am Spalt abgesetzt, mehr davon, als irgendjemand gebraucht hat. Sie haben gewartet. / Pressure spheres with a melting head, each built for one. Their name is German for a sounding line, the weighted cord that sailors let down to measure depth. A cargo lander set them down by the crack years ago, more of them than anyone needed. They have been waiting ever since.`

---
## 9. The ending

1. `m9_08_c` starts when the first player is at the knocker. A panel without buttons: `Der Klopfer ist bereit. / The knocker is ready.` · `Antworten: zum Klopfer stellen. / Answer: stand by the knocker.` · `Lauschen: hinaus auf das klare Eis. / Listen: go out onto the clear ice.`
2. Two rings of light on the ice: at `klopfer` (answer) and at `klareis` (listen), **radius 3 m**. The real anchors are 13.6 m apart, the fallback points only about 8.5 m, so the stage waits up to 10 s for the real site (`SiteRef.site`), then takes the fallback; with 3 m the rings never touch. Standing in a ring is the answer, leaving takes it back: each client keeps `ja_answer` or `ja_listen` claimed.
3. The first **5 s** after the line do not count. Whoever already stood in a ring then has said nothing yet: staying there counts as an answer only after 12 s; stepping in counts after 1.5 s, and nobody has chosen before the line is over on their own computer (at most 20 s more).
4. **All active players in the same ring for 3 s**: `m9_c1`, it happens. (With one active player: no `m9_c1`.)
5. **All have chosen, not the same**: `m9_c2` once. They talk. If they come together afterwards, it happens at once.
6. **Mika's last word**: 16 s after the recording length of `m9_c2` Mika sees in either ring `F halten: So machen wir es. / Hold F: This is what we do.` (1.5 s). Mika's ring decides.
7. Someone chooses nothing: after 60 s they are not waited for; they read `Die anderen entscheiden gerade. Du kannst jederzeit dazukommen. / The others are deciding. You can join them at any time.`
8. Mika chooses nothing: after 120 s `Alle warten auf dich. Es eilt nicht. / Everyone is waiting for you. There's no hurry.` No timer decides, but if Mika stands in neither ring for 180 s, the last word passes to the first other active player who stands in a ring (if nobody does, the first other active one) until Mika steps into one. Mika away 30 s: the same player gets rule 6 (not the host's: the host may be the one who is away). Sitting still for 90 s counts as away here too, otherwise one sleeping Mika would hold everyone forever.
9. The host settles key `wahl` with `[0 answer | 1 listen, handsBits]`. `flags.branch` as today; the hands go to `crew.book.hands` (`{who: 'answer' | 'listen'}`, crew part of the save), not to `flags`, because the state card carries only numbers and texts as flags. `v` has a third number, 1 = unanimous with more than one player: then `m9_c1`. Save `folge`.

**Answer (`folge`).** Knocker starts. Mika hears `m9_a1`, the others `m9_a1_c`. Then for 14 s: people at the knocker hear `m9_c3` (only if somebody besides Mika stands there), kneel and press F: their own pulse goes out, one wave each, the knocker gets one more soft beat per person. People on the clear ice hear `m9_c4` and hear the reply **3 s before** the others (local source). Then `m9_a2`, horizon, 16 s.
**Listen.** Everyone at the knocker folds a leg (F 0.8 s, LOT does the rest after 10 s). Those who had stood at the knocker when it was decided hear `m9_c5`. `m9_b1`, 13 s of silence in which pings, phrases and steps make no sound. `m9_b2`, 15 s.
Everyone's own choice stays true for themselves and is shown on the end screen.

**End screen** (after the credits): `Zeit an Bord / Time on board` · `Ihr habt geantwortet. / You answered.` or `Ihr habt gelauscht. / You listened.` · one row per person `Lea als Robin Falk / Lea as Robin Falk`, `wollte antworten / wanted to answer` or `wollte lauschen / wanted to listen` (nothing for those who chose nothing). No scores.
**Credits**, first block in a crew: `An Bord der Kormoran / Aboard the Kormoran`, character left, name right. With Sascha one more line in the voices block: `Professor Lenz · auf Ines Falks Tastatur / Professor Lenz · on Ines Falk's keyboard`.

---
## 10. Interface list

| Part | Content | Owner |
|---|---|---|
| Main menu item, pane, lobby | 2.2 to 2.5 | H |
| Crew strip (HUD, top right, 4 rows at most) | crew colour, name, station sign (pilot, mast, belly, stern, on foot, capsule), air below 25 %, tags `lädt / loading`, `im Menü / in the menu`, `kurz weg / away`, `keine Verbindung / no connection` | H |
| Second objective line and task list (≤ 3) | from `role` and `par` | H |
| Head picture frame, key line, power ring, cooldown | 5.2, 5.3 | C |
| Pilot rings for free sight, landing mark with judgement | 5.4, 5.5 | C |
| Votes and offers, one place above the subtitles, one at a time: skip `1 von 2 · Enter / 1 of 2 · Enter`, seat, rotation, `Noch da? / Still there?`, launch count | large digit for the count | H |
| Name tags | off below 8 m, small above, dimmed behind walls, hearing arc while a post is being placed, air arc below 25 %; off in cine, quiet, photo | D |
| Phrase wheel, marks | 5.5 | D |
| Lying without air | dark edge, own breath, `Kim kommt / Kim is coming` when someone is within 15 m and moving closer, seconds | D |
| Crew page in the menu | 7.2 | H |
| Logbook: threads, finds, `gefunden von Kim / found by Kim` (names from `crew.ui.whoDid`, known only for the current sitting), passed-on letters with play key | | H (data G) |
| Map: suggestion marks of the others, posts with `Aufgestellt von Kim / Set up by Kim` (current sitting only, `crew.ui.whoDid`) | | H |
| Controls pane: section `Mannschaft / Crew`, only in a crew | 1 to 4, V, LEER, K, U, I, F at friends | H |
| End screen, credits block | section 9 | H |
| Black joining screen with three sentences | 2.7 | H (text F, G) |

Style: exactly the existing one (`src/ui/style.css`: Barlow, B612 Mono for values, `INK` on near black, signal orange only for goals, blue only for the Listener). Keyboard and gamepad reach everything. Crew colours are never the only sign: always with a name or symbol. No layout may break at 1280×720 or with 16 wide letters in a name.
New input actions in `core/input.ts` (all without effect in solo): `seat1..seat4` Digit1..4 · `mark` KeyK, Mouse1, pad right stick · `phrase` KeyU, pad Back held (short press stays the map) · `group` KeyI. Key names in texts come from `keyOf`.

---
## 11. Sound

No new music. All through the existing engine, volumes below the voice.
- **Procedural or from existing files** (B builds, others call `sound.crew(name, pos?)`): join and leave (two soft tones of the heartbeat scale), mark, eight phrase tones, vote tick, ready, offer, launch count tick and last second, power given and received, repair hit and miss, creaking rope with direction (existing creak, pitched), line noise for *hold the line*, tapped beat and own pulse (existing heart, one voice per person), help up, shared air.
- **Others in the world**: steps, jumps and landings of the others at their position (existing foley, -6 dB, at most 8 at once, only within 60 m in an atmosphere; in vacuum only through the ground within 6 m, dull), hammer and beam as in solo, other capsules' motor and ping.
- **As built** (`src/crew/sound.ts`): the call is `sound.crew(name, pos?, from?)`; `from` is the slot whose beat it is (`pulse`, `tap`). Joining, leaving and the pings of other capsules sound by themselves; `line_noise` stays on until `line_clear` and is heard only while Falk speaks; the engines rumble while people hold `ignite` or `ignite2`; interface signs are silent in quiet scenes and in fast mode, `sound.hush` (listening on Triton) also silences steps. Unlike solo, the sound goes on while the tab is hidden, because the game does too.
- **Radio side**: private line = one quiet click before it, so the player knows it is only for them.
- **Common ignition**: existing engine start, deeper layer per person who holds (volume grows with the number).
- **Voices**: 53 lines German, 49 English new (4 reused) with the pipeline in `tools/voice`, checked with `verify.py`; `durations.json` contains all lines, old and new, both languages; estimated from text length for lines without a file (`length / 14 + 1.1`).
- Quiet scenes: no interface sound at all.

---
## 12. Pictures

- **Figures on foot** (`figures.ts`, class `Figure`, never a second `Eva` or `Astronaut`): `SkeletonUtils.clone` of `astronaut_lod1.glb` (10,454 triangles, 7 meshes), own cloned materials, own `AnimationMixer`. Clips by state: `idle`, `walk_mars`/`lope_moon`/`hop_micro` by gravity as in `astronaut.ts`, speed-matched to `gait`, `jump_start`, `air`, `land`, `climb_ladder`, one-shot clip by index, `kneel_scan` for help and pulse. Upper body turns by up to 60° to `fwd` and pitch; beam arm with exported `solve()`; feet on the ground by height only. No shadow beyond the near cascade. Carried thing in the left hand as in `Carry.hand`. Lying figure for `down`: `idle` turned onto the back, visor lit. *As built:* the body itself is `figure.ts` (pose, feet, one cached model per game), its colours are `suit.ts`, `figures.ts` keeps one per friend; every footfall comes out as the local event `crew:step`; on a slope the lying body takes its tilt from the ground under the back.
- **Telling the suits apart**: crew colour on both upper arms, a band on the backpack and the chest display (name initial, colour), thin emissive line at the helmet rim; whole suit stays white-grey. Colour by character: Mika warm white, Robin #C9875A, Kim #9DB08A, Sascha #D8C27A. Recognisable at 40 m at night by the rim line. The own figure gets the same marks.
- **Lamps of others**: lens glow, soft cone sprite, bright spot on the ground. No `SpotLight`, the two in `g.lamps` stay with the own player. *As built* (`lamps.ts`): no decal and no sprite but one screen pass that lights the real surfaces in the picture, at most 3 lamps and 6 halos, order -20 on land and 6 under the ice.
- **In the cabin** (`cabincrew.ts`): seated figures (clip `sit`) in the cockpit view: pilot at the eye point (hidden for the pilot), second seat (0.74, 0.02, 0.92) from the pilot's eye with the strapped spare suit removed for crews (triangles of `cabin_canvas` with x 0.55..0.93, y -0.81..-0.53, z 0.62..0.97), third mirrored (-0.74, 0.02, 0.92), fourth sitting on a jump seat in the middle (0, 0.05, 1.27), because there is only about 1.8 m of headroom at the back; nobody wears the backpack in the cabin (`CockpitRig.person`). The hard suit parts there are finer than outside: `astronaut_seat.glb`, 112 KB, no textures, built by `tools/astronaut/seat.mjs` from `astronaut.glb` (run it again whenever that file changes). The case `Figuren` in `tests/crewsim.mjs` measures the real model without a browser: feet that hold, nothing that jumps, bodies that lie on a slope (`tests/figur.mjs`). Outside, one coarse mesh per figure casts the shadow (`astronaut_shade.glb`, `tools/astronaut/shade.mjs`), and only in the cascade that needs it (`wants` in `src/render/csm.ts`). Own cabin view = pilot's eye plus this offset, look limits so that no missing wall shows. Heads and hands follow aim; lit by instruments only. Check clipping at all four eyes by picture before anything else.
- **Head on the hull**: the existing mast head turns with the mast player's aim; belly and stern show a small moving lens (existing material `suit_hard`), visible for the others from outside.
- **Beams of others**: existing beam look, thinner, crew brightness, from head or scanner to the target.
- **Capsules** (`capsules.ts`): `Cabin.outside` cloned per friend, lens emissive, cone sprite, name tag, wake of bubbles from the existing snow system. Own light bill unchanged. *As built:* a light in the crew colour on top of every capsule tells them apart; `dive.berth`, `dive.put` and `dive.clear` place the own capsule on an arc around the wreck; `capsules.ahead` says how close a friend's hull is in the beam, so headlights dim instead of burning it white. Positions in packets are the true ones, y counts from Europa's centre (`RY`), and `check.ts` measures them from there.
- **Budget**: with 3 friends in view at most +45,000 triangles, +25 draw calls, +2.0 ms on the reference setting `mittel`; second machine only at `mittel` and `hoch` (host).
- Night, dust, haze: tags carry on when figures disappear; nothing is outlined through walls.

---
## 13. Tests and acceptance

Several runs at once need their own build folder: `STORYSIM_OUT`, `CREWSIM_OUT` (a folder below `node_modules/`).
Node (`tests/crewsim.mjs`, several `makeGame` in one process on `loop`; every client loads its own copy of the bundle with its own `localStorage`, clock, frame rate and `LANG`, so mixed languages run in one process, see `tests/baseline/env.mjs`):
1. **Solo unchanged**: `node tests/baseline/solo.mjs --root <checkout> --out <file>` records any checkout, `--root <checkout> --compare <file>` finds the first difference; the coordinator saves `tests/baseline/solo.json` (both endings in one file) after merging. Recorded are all events `story`, `say`, `goal`, `objective`, `cue` with times, seeded `Math.random`, for both endings, plus checksums of every event, of the ship, figure and camera every 10 s and of every save. After every merge: identical. Also: no id with `crew` requested, `g.systems` identical, `localStorage` keys identical.
2. **Whole story**, 2, 3 and 4 clients, delay 120 ± 80 ms, loss 3 %, one bot each: reaches free roam; after each stage equal on all: stage, flags, log, scanned, `heard` (base ids), posts within 1 cm, ship pose within 0.5 m landed. No exception, no drift repair in a quiet network.
3. **Trouble**, at every stage start and 5 s into it: member leaves, joins, rejoins; host leaves; host freezes 20 s and returns; pilot leaves in flight, in autoland, in cruise; carrier leaves; Mika leaves. The story always reaches the next stage. `--suite trouble` (28 tours over all stages, each run in its own process; members vanish in turn with and without saying goodbye; then the 24 single cases of `--suite faelle`: pilot reloads, host gone while casting off, sleeping computers, several journeys, free-roam posts, hostile members) and `--suite tor` (gate of 14.2) do this.
4. **Idle meter**: per player the longest time without a useful possible action (open interact, scan, beam, mark or steering target from `goal`, `par`, `role`, find, repair; exact rules in `useful()` of `tests/crewsim.ts`: possibilities count, not whether they are taken; giving power, walking about, phrases and the map do not count). Over 20 s outside *quiet* = failure. Second run: one bot does nothing at all; the story still ends.
5. **Characters**: Mika with every subset of the others (7 crews), both endings: no line of an absent person, every `_c` fires its base id once, private lines only in windows.
6. **Wire**: 100,000 random and mutated packets into `check`: no exception, no state change; presence never above 3,900 bytes in runs 2 and 3; highest value printed.
7. **Relay** (`tests/relay.mjs`): normal exchange, wrong Origin, wrong Host, no token, `/__lan` from a non-loopback address, unmasked, fragmented, 7 KiB frame, 9th peer, flood.
8. `node tools/i18n.mjs`, `npx tsc --noEmit`, `npm run build`, `tools/hosted.mjs` without new warnings.

Browser (`tests/crew.mjs`, 3 pages in one context over `tab`, once over the relay in separate contexts; `?dev` with the real start and menu; for the story all pages move in lockstep on a common clock that stands still while pictures are taken; run alone, never beside another browser test):
9. Lobby from link to `Ablegen`; m0 ignition; Moon station with three outside; machine fight; mast in the storm; capsules at Nereus; choice; end screen. One picture per page and moment, both languages; no page error.
10. Real time, 60 s each on Moon and Mars with three figures: frame time against solo within the budget of section 12; one page hidden for 60 s and back.
11. By eye: seats and cabin from all four eyes; three figures at 10, 40, 100 m, day and night; tags never cover the subtitle.

**Accepted when** 1 to 11 pass, and these hold: a friend is on board at most 60 s after opening the link (loading aside); nobody ever has to reload to go on; no text is missing in either language; every German text was read by someone other than its author; README tells how to play together in both languages.
**To be said openly to the player, because it cannot be tested here:** a hosted room with real accounts, LAN from a second computer, and how it feels with three people. The hosted way needs signed-in, invited people, and publishing a new version throws everyone out of a running journey (the saved state stays).

---
## 14. Who builds what

### 14.1 Order
0. **Freeze**: nobody else changes `src` any more; solo suite green; baseline (13.1) saved.
1. **Foundation, one person (builder A), nobody else works meanwhile.** Then the gate.
2. **A to H in parallel**, each only in own files. A keeps core and merges.
3. **Together**: order of integration C+D (Moon playable for 3) → E → F → G → H → B voices. Then tests 2 to 11, fixes by file owner.

If time runs short, cut in this order: second machine for four, small repairs, stern head picture extras, finds after m4, phrase gestures. **Never cut:** common ignition, heads with give power, parallel tasks on the Moon and Titan, machine roles, ropes, own capsules, the mail, the choice with three, late joining and host change, both languages.

### 14.2 Foundation: exact list
1. `src/crew/types.ts` complete; every new file of 14.3 exists as a stub with its final export signature and an empty effect, so that everything compiles and nobody has to touch another person's index.
2. `wire`, `check`, `clock`, `track`, `keys`, `session` (slots, roster, host and seat epochs, away, lost, host change), `card`, `body`, `scale`; `net/transport`, `net/tab`, `net/loop`.
3. `CrewCtx` with all primitives of 3.5; `CREW` with a working entry for each of the 41 stages (first version: solo logic with `go`, `keep`, `use`); `Story.play`, `gate`, fast mode, drift repair, `keep`.
4. Hooks: `game.ts`, `main.ts`, `settings.ts`, `input.ts`, `ctx.ts`, `story.ts`, `missions/*` (`export` only), first version of the ship track in `flight.ts`, of cruise from `c`, of figures as `Body` without a model, `syncPause`.
5. `Radio` with `l`, base ids, `for/to/not`; `window`; all 53 lines appended to `lines.json`; `durations.json` with estimates.
6. `tests/baseline`, `tests/crewsim.*`.
**Gate:** m0 and m1 with 3 clients run stable in Node including one late joiner and one host change; solo log identical; `tsc` clean. A then hands `radio.ts`, `lines.json`, `flight.ts`, `cruise.ts`, `ui.ts`, mission exports to their owners.

### 14.3 Files (each file has exactly one owner after the gate)
| Builder | New files | Existing files |
|---|---|---|
| **A** core, integration | `src/crew/index.ts` `src/crew/types.ts` `src/crew/session.ts` `src/crew/wire.ts` `src/crew/check.ts` `src/crew/clock.ts` `src/crew/keys.ts` `src/crew/card.ts` `src/crew/track.ts` `src/crew/body.ts` `src/crew/scale.ts` `src/story/crew/ctx.ts` `src/story/crew/bord.ts` `src/story/crew/index.ts` `src/story/crew/scans.ts` `tests/crewsim.mjs` `tests/crewsim.ts` `tests/baseline/*` `docs/CREW.md` (this file) | `src/main.ts` `src/core/game.ts` `src/core/settings.ts` `src/core/input.ts` `src/story/story.ts` `src/story/ctx.ts` `src/story/autoplay.ts` (the bot learns `par`, keys, heads) `tests/storysim.ts` `tests/storysim.mjs` |
| **B** connection, voice, sound | `src/crew/net/transport.ts` `src/crew/net/hosted.ts` `src/crew/net/lan.ts` `src/crew/net/tab.ts` `src/crew/net/loop.ts` `src/crew/net/ticker.worker.ts` `src/crew/sound.ts` `src/story/durations.json` `tools/voice/durations.mjs` `tests/relay.mjs` `tests/net-browser.mjs` `tests/chrome.mjs` | `start.mjs` `tools/hosted.mjs` `tools/voice/style.py` `tools/voice/ttstext.py` `src/story/radio.ts` `src/story/lines.ts` `src/story/lines.json` `src/story/barks.ts` `src/audio/director.ts` `public/assets/voice/*` `public/assets/voice-en/*` |
| **C** ship | `src/crew/heads.ts` `src/crew/seats.ts` `src/crew/finds.ts` `src/crew/mark.ts` `src/crew/ui/head.css` | `src/game/flight.ts` `src/game/cruise.ts` `src/game/guide.ts` `src/game/scan.ts` `src/game/receiver.ts` `src/game/interact.ts` `src/entities/shipView.ts` `src/entities/ship/exterior.ts` |
| **D** people | `src/crew/figures.ts` `src/crew/cabincrew.ts` `src/crew/tags.ts` `src/crew/pings.ts` `src/crew/help.ts` `src/crew/capsules.ts` `src/crew/ui/people.css` | `src/game/eva.ts` `src/game/dive.ts` `src/entities/astronaut.ts` `src/entities/footprints.ts` `src/entities/ship/cockpit.ts` `src/entities/dive/cabin.ts` `src/ui/markers.ts` |
| **E** fights and building | `src/crew/brawl.ts` `src/crew/icecrew.ts` `src/crew/ropes.ts` `src/crew/repair.ts` | `src/game/machines.ts` `src/game/ice.ts` `src/game/storm.ts` `src/game/jolts.ts` `src/game/posts.ts` `src/entities/schuerfer.ts` `src/story/schuerfer.ts` `src/story/carry.ts` |
| **F** story m0 to m5 | `src/story/crew/m0.ts` `src/story/crew/m1.ts` `src/story/crew/m2.ts` `src/story/crew/m3.ts` `src/story/crew/m4.ts` `src/story/crew/m5.ts` `src/story/crew/sofar.ts` | `src/story/missions/mond.ts` `src/story/missions/inneres.ts` `src/story/missions/jupiter.ts` |
| **G** story m6 to m10, threads, free roam | `src/story/crew/m6.ts` `src/story/crew/m7.ts` `src/story/crew/m8.ts` `src/story/crew/m9.ts` `src/story/crew/m10.ts` `src/story/crew/mail.ts` `src/story/crew/log.json` | `src/story/missions/saturn.ts` `src/story/missions/aussen.ts` `src/story/free.ts` `src/story/log.ts` `src/story/logbook.ts` |
| **H** screens, texts, browser tests | `src/crew/ui/lobby.ts` `src/crew/ui/hud.ts` `src/crew/ui/end.ts` `src/crew/ui/crew.css` `tests/crew.mjs` | `src/ui/ui.ts` `src/ui/menus.ts` `src/ui/hud.ts` `src/ui/credits.ts` `src/ui/keys.ts` `src/ui/logbook.ts` `src/ui/map.ts` `src/ui/photo.ts` `src/ui/style.css` `README.md` `README.en.md` `PLAN.md` |

`sofar.ts`: F creates the file and writes m0 to m5; G sends the text for m6 to m10 to F. Everything not listed stays untouched; whoever needs a change in someone else's file asks its owner, small and by exact line.
README: a second sentence at the top `Oder ihr seid zu zweit, zu dritt oder zu viert an Bord. / Or there are two, three or four of you on board.`, a chapter on playing together, and `Mehrspieler / multiplayer` leaves the list of missing things (README.md line 73, the English twin, PLAN.md if listed there).

### 14.4 What each builder may rely on after the gate
Everything here is reached through `g.crew.<part>`; `ui` means `g.crew.ui` (`src/crew/ui/hud.ts`), not the solo system `ui`, and `radio` is `story.radio`. `brawl.target` returns `null` when the machine hunts nobody.
- C: `crew.my.station`, `crew.takeSeat()`, `Member.aim`, `crew.event('power', slot)`; delivers `heads.pose(slot, out)` (true position and orientation of any head), `mark.landing(): PosFn | null`, `finds.start(id, seconds)`, `cruiseSeconds(ids[], finds)`.
- D: `Member.body` (already interpolated, true position); delivers `figures.at(slot): Object3D | null`, `tags.level(slot)`, `help` interactions, `capsules.arc(center, radius)`. *As built also:* `help.fall()` and `help.fallen(slot)`, `eva.lie`, `eva.knocked`, `scan.all()` (every scan point in reach, for marks), marker kind `crew` with `color`. Event values: `help` `[0, seconds]` = I was knocked over, `[1, slot]` = I helped that slot up; `air` `[slot, amount, 0 shared | 1 woken]`; helpers and helped both have to stand within 12 m or it does not count.
- E: `Member.noise, beam, fill, body`; delivers `brawl.target(id): Slot`, `ropes.creak(): number | null`, `repair.offer(kind, forSlots)`, same public surface of `machines`, `ice`, `storm`, `posts` as in `docs/ACTION.md`.
- F, G: only `CrewCtx`, the deliveries above and `docs/ACTION.md`; no direct access to `link`, `peers()` or packets.
- H: `Crew`, `Net`, `Member`; delivers `ui.offer({id, text, key, sec}): Promise<boolean>`, `ui.role(text, hint)`, `ui.tasks(list)`, `ui.count(sec | null)`, `ui.join(step)`.
- B: delivers `radio.pick(id): Line`, `radio.length(id): number`, `sound.crew(name, pos?, from?)`, `sound.ignition(n)`, `sound.hush`.

---
## 15. Not built

Engineering station with a power triangle · slope colours or radar on the ground · density bands and line reader · canon under water · a second machine for three players · two people carrying one thing · watching over others from the landed ship · walkable ship interior · ropes and towing between players · free text chat and voice chat · seat changes in flight below 300 m · mirror of the story from the host, op log, bulk snapshots, acknowledgements · majority vote at the end · more than four players · playing with strangers, public links, ranking, scores · splitting up onto different worlds · new music, new models, new worlds.

---
## 16. Riskiest points, first the worst

1. **Scripts drift apart.** One branch on local knowledge and a client hangs. Protection: the rule in 3.5, named keys, drift repair, tests 2 and 3. If a stage shows repairs in a quiet network it is not finished.
2. **Solo breaks unnoticed**, the files are dense and just rebuilt. Protection: baseline before the first change, comparison after every merge.
3. **Amount of work.** The cut list in 14.1 is there to be used early.
4. **Host's tab hidden or computer slow**: worker ticker and host change; not proven until test 10.
5. **`m5_13_c`** must sound like `m5_13`. Fallback in 8.1.
6. **Performance** with three figures on Moon, Mars, Titan.
7. **Combinations of joining and leaving** nobody has seen; test 3 checks that the story goes on, not that it feels good.
8. **Real networks**: only simulated here.

---
## 17. How to write a crew stage and how to test it

**The picture to keep in mind.** Your stage function runs once on *every* computer, at the same time, each with its own `g`, its own text language and its own delay of 50 to 200 ms. Nobody sends "now do this". The only thing all of them share is a list of named keys that the host decides. Everything between two keys must run through on each computer without help.

**Skeleton** (file `src/story/crew/mX.ts`, entry by stage id; the table `CREW` picks it up by itself):
```ts
async station(c) {
  const S = c.site('daedalus'), rack = S.at('rack', 22, 14), C = c.crew;
  await c.onFoot('daedalus');                                    // goes on as soon as anyone is out
  await c.par({ links: async (t) => { await t.go('go_links', 'daedalus', a, 6, L('…', '…')); await t.scan({ … }, Infinity, 'daedalus'); },
                rechts: async (t) => { await t.use('daedalus', 'rack_door', rack, L('…', '…')); S.api('openRack'); } });
  if ((await c.cast())('kim')) await c.say('m3_k');              // lines about a character only if on board
  await c.keep('peilung', () => aimed(), 4, L('Peilung', 'Bearing'), { timeout: 150 });
  c.flags.voices = 2;                                            // same value on all, only after a key
}
```
**Which tool**
- One does it, all have it: `go use scan press fight placeByEar climb keep once`. Pass the place id (`pid`) wherever there is one: then somebody who is aboard, or comes back in the middle, is sent out first. For a loop of your own outside `track` call `const show = c.outdoors(() => { goal, objective })` and `show()` in every frame.
- Carrying: `haul` (pick up, bring) and `bear` (already in the hand). Never `carry.take` without `c.mine(key)`.
- Everyone does it: `each` (press once), `together` (hold), `once(k, cond, { by: 'all', timeout })`. **Every `by: 'all'` needs a timeout.**
- Same number, place or moment for all: `decide place stamp`. Random numbers, `best()`, `Date`, the own position never go straight into `flags`.
- Voluntary extras: `aside(k, cond, then)`. Only for one person's headset: `window split role`.
- Quiet scene: `c.quiet(() => c.cine(…))`; there nobody counts as idle and nobody gets prompts.

**Rules that have already cost a hang or a difference**
1. Branch only on `C.rec(k)`, `flags`, `radio.heard`, character, `c.n`, `c.rank`, `await c.cast()`, replicated ship and date. Not on `c.out`, `rx.on`, `scan.has`, `eva.lamp`, `C.pilot`, except for text, goal and marker.
2. A key has one meaning in one stage: 1 to 20 characters of `a-z 0-9 _`, at most 24 settled per stage and 8 open claims per player, at most 6 numbers.
3. `C.rec(k)` of an undecided key ends the catching up (`fast`). Ask only where you would wait anyway.
4. The stage is started again in the middle for late joiners, returning players and after a split. So: every effect comes *after* its key (`if` the key is there, do it at once), nothing is done twice (`P.has`, `carry.has`), no wait without a way out if `c.fast`.
5. Host, pilot or carrier can disappear in any frame. Never keep "I am the host" or "I carry" in a variable; ask `C.host`, `C.pilot`, `c.mine(k)` each time. A key may be taken back: `c.revoked(k)`.
6. Whoever is host settles; `if (C.host) C.settle(…)` stands inside the waiting loop that runs on all computers, never in front of it.
7. Prompts, markers, interact items: remove them in `finally`. `c.notify`, titles, sounds are skipped in `fast` by themselves; own effects need `if (!c.fast)`.
8. Text for one player says what *this* player can do (`C.pilot ? … : …`); names come from `member.name`, never into `innerHTML`.

**Testing** (Node only, own build folder: `export CREWSIM_OUT=$PWD/node_modules/.mine`; one run at a time on a shared machine)
```sh
npx tsc --noEmit && node tools/i18n.mjs
node tests/crewsim.mjs                                                      # tables, lines, one person: 10 s
node tests/crewsim.mjs --suite lauf --n 3 --from m3/posten --until m4       # your stage, about 10 s; also --n 2, --n 4, --who mika,kim
node tests/crewsim.mjs --suite sitz --n 3       # seats, heads, power, finds, landing marks: 15 cases played by hand (style `hand`: g.hand.keys, g.hand.look)
node tests/crewsim.mjs --suite lauf --n 3 --from m3/posten --until m4 --style normal,faul,stumm     # sleeping and silent players
node tests/crewsim.mjs --suite trouble --only "Fahrt 2 +5" --stoerung traeger,host --from m3/posten --until m4 --notes
node tests/crewsim.mjs --suite kampf                                        # machine fight for 2, 3, 4: sleepers, 350 ms delay, host and owner leave; compares blow and ring times
node tests/crewsim.mjs --suite eis                                          # ice fight: same comparisons, plus beams switched off for 18 s, autopilot only
node tests/crewsim.mjs --suite sturm                                        # mast: creaking, missed, fallen and raised the same everywhere; also nobody pulling, host changes
node tests/crewsim.mjs --suite takt                                         # small repairs: done, everyone told, pilot left alone, gone by themselves
node tests/crewsim.mjs --suite tor                                          # m0 and m1 with late joiner and host change
node tests/crewsim.mjs --suite story --n 3                                  # whole story, both endings: 2 min
npm run build && node tests/net-browser.mjs --suite lan                     # real pages, real start.mjs: hidden tabs, reload, server gone; also tab, hosted (a copy of the room), absage
node tests/baseline/solo.mjs --compare <recording>                          # solo must stay "identisch"
```
- `--suite trouble` has 11 tours: at the *s*-th stage (both counted from 1) tour *k* uses entry `(s + k - 2) mod 11` of the list `TROUBLE`; `--stoerung` shortens that list. A tour goes on by itself after a hang.
- `--tagebuch <file>` writes down per stage and player what stood on the screen and for how long. Read it as each single player from start to end: that shows what is dull or done twice, the idle meter does not.
- The dive has no real water in the bench: `deep()` in `tests/crewsim.ts` gives the stand-in the speed of `src/game/dive.ts` (4.6 to 14 m/s) and five singers that swim ahead. Keep both in step.
- `tests/crew.mjs --suite lauf --jede 40` takes a picture of every page each 40 s of game time, `--alle` one per stage.
- `--spur` prints every change of goal, own work and radio line per player with the time: the quickest way to see where a gap comes from.
- Output: `Abgleich` = two computers differ for longer than allowed (key missing or a branch on local knowledge) · `Nachholen` = drift repair in a quiet network (a script got stuck for 4 s) · `Hängt` = with it comes what each player sees, which keys are claimed and settled: the first claimed but unsettled key is usually the culprit · `Leerlauf` (`--idle`) = more than 20 s without anything useful to do.
- `ERSATZ` lines name parts that are still stubs and what the bench does in their place. They disappear when the part gets an `update`.
- Same `--seed`, same run. Before you call a stage finished: 2, 3, 4 players, one of them asleep, and all 11 disturbances at +0 and +5 s.
