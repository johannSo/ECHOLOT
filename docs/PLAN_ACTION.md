# ECHOLOT: plan for a bit of building, combat and tension

Status: built and tested in both languages (24 December 2026). What was changed while building is written into the sections; the interfaces are in `docs/ACTION.md`.

## 1. In short

Three short fights, three building tasks and one storm to beat, placed where the game is quiet or empty today. The story, both endings and the calm scenes stay as they are.

- **Fight:** abandoned mining machines that hammer the ground, and ice that hits your ship.
- **Build:** listening posts. You find the best spot by ear and set them up yourself.
- **Tension:** things can now go wrong, but you never lose progress and there is no game over.

The automated player needs 43 minutes for the story today. My estimate for afterwards is about 48.

## 2. Why this and not something bigger

I compared three complete designs: one led by the story, one by action, one by the smallest amount of new code.

| Design | Strength | Why not as it was |
|---|---|---|
| Story first: machines you beat by listening | Fits the theme; the player wins with the skill the game teaches | Too many extra rules (suit leak, radiation limit, a second fight on Enceladus where you can hardly dodge) |
| Action first: guns, two enemy types, waves, walls | Most exciting | 9 more minutes, a different genre, a wave battle one scene before the saddest news in the story |
| Least code: shoot down rocks with the scanner | Cheap and safe | The same beam exercise three times gets dull; no real opponent |

**Chosen:** the first design cut to about half, with the ice fight and the scanner idea from the third.

Rules that stay fixed:
- No fighting or scaring of creatures. The story asks you to love them.
- No fights, timers or building during the Europa dive, at Uranus, or on Triton during the story.
- No alien technology. Machines are human-made.
- Nothing you build or lose changes the choice at the end.
- No crafting, ammunition, health bar, upgrades or trading.

## 3. The opponent: the Schürfer

A six-wheeled prospecting robot, 1.7 m tall, with a hammer under its belly and a listening horn on top. Its company went bankrupt in 2071 and nobody switched the machines off. It strikes the ground and listens for water. A person is mostly water, so it comes to take a sample.

It is the opposite of the game's theme: a machine that hears only its own echo. LOT already says about the heartbeat signal: "Maschinen tun so etwas nicht."

**One verb for everything:** the scanner beam you already use. Hold **R** or, new, the **left mouse button** (gamepad X). Pointed at a machine or at ice, it overloads or cracks it.

**How a machine behaves** (all numbers in one table, easy to tune):

| Phase | Time | What you see | What you do |
|---|---|---|---|
| Drives | 2.5 s | rolls towards you at 0.9 m/s | keep your distance or get into position |
| Anchors | 1.0 s | feet press down, orange lamp | get ready |
| Hammers | 1.0 s | three blows; the third sends out a low dust ring (ankle height) at 9 m/s, up to 10 m | jump just before it reaches you, or step back out of range |
| Listens | 2.0 s | horn opens, lamp turns blue | hold the beam on the horn for 1.2 s: one hit |

If the ring reached nobody because you stepped back out of range, it listens 2.4 s longer (4.4 s instead of 2 s), so there is time to come back in. Stepping back is slower than jumping, but it wins as well.

- Three hits switch it off.
- The jump prompt comes in two steps: "Get ready to jump" without a key while it hammers, then "Jump now" with the key. Obeying the second one, at once or up to half a second later, always clears the ring. No other prompt is shown at that moment.
- While LOT explains the rule (Moon and Mars), the machine is awake but does not drive or strike yet.
- The beam reaches 8 m, the ring 10 m. You have to go in close to win, and that is where the danger comes from.
- Beaming it while it hammers locks your beam until you let go of the button, so simply holding it does not win.
- A hit throws you off your feet, breaks off your beam and costs 15 % oxygen. After three hits its listening pause grows from 2 to 3 s.
- At 0 % oxygen LOT brings you back to the ship, as today. Hits already landed on the machine stay.

## 4. What changes, mission by mission

| Mission | New | About |
|---|---|---|
| **Moon, before the signal** | **Build (lesson).** One antenna at the station has fallen over. Carry it and set it up where the carrier tone sounds clearest. The heartbeat itself is not heard yet, so the later signal scene keeps its surprise. | +30 s |
| **Moon, walk back** | **Fight (lesson, optional).** A broken Schürfer stands right beside your way back. It cannot drive and needs two hits. T still takes you straight to the ladder. Fills 42 s of silence and brings the first fight at about minute 5 instead of 11. | +20 s |
| **Mars, after the cave** | **The main fight, then a post.** Three dull blows come through the rock. Beat the machine, take its battery and set up a listening post by ear. The post is the second ground station: when LOT says "Die zweite Peilung steht" after the climb, you built it. | +2 min |
| **Jupiter, descent** | **Tension.** Two near lightning strikes: flash, jolt, cockpit dark for 1.5 s. Nothing to lose. Over well before the animals appear. | 0 |
| **Europa, walk to the capsule** | **Tension.** Quiet Geiger clicks, because LOT already warns about radiation. No limit, no display. | 0 |
| **Enceladus, fountains** | **Ship fight.** Ice flies at you while the collector fills (45 s). Each piece takes about 8 s to arrive. Small ones break after 0.5 s of beam, blocks after 1.2 s. The ice keeps coming until the collector is nearly full, with a third wave for anyone who still needs it; after the last piece the collector fills twice as fast. A hit shakes the ship and costs 10 % of the sample. Done after 75 s at the latest. | +45 s |
| **Titan, shore** | **Build against the clock.** Power source, mast and three ground anchors while a storm front rolls in: 40 s from the moment the mast stands, with the anchors 12 m apart from it. Running takes about 25 s, walking about 38 s. Once all three anchors hold, the front arrives 5 to 9 s later instead of making you wait out the clock. Too late: the mast tips over, you raise it (hold F for 2 s) and reset one anchor. Replaces today's single key press. | +60 s |
| Venus, Uranus, Triton, flight home | Unchanged | 0 |
| **After the story** | Listening posts on the remaining landable worlds, shown as "Horchposten n von 11", and one Schürfer each on Kallisto and Ganymed. Gives free roam a goal. | optional |

**Placing something:** a see-through preview stands in front of you, white if the spot works, orange with one word if not ("Zu steil"). Within 14 m of the ship there is no preview; the Listener panel says why. The receiver gets clearer as you approach the best spot. Hold F for 1.2 s to place, hold F on it to take it back. If you don't want to search, T walks you there. The best spot is always 15 to 35 m away.

**Setting "Gegenwehr":** *normal* or *ruhig*. With *ruhig* everything appears but cannot hurt you.

## 5. Build order

Each step can be played and tested on its own. After step 6 all three wishes are in the game, with subtitles instead of new voice lines.

1. **Measure first.** Triangles, draw calls and playing time today. In older checks the Moon station (1.5–1.8 million triangles), Mars (2.0–2.3) and Titan (1.7–1.9) were above the 1.2 million target, so I need current numbers. Where it is still over, I reduce rock detail by at least what I add.
2. **One Schürfer in a test area.** Model, movement, beam, dust ring, knockback, sound, left mouse button.
   *Done when:* automated tests show that three hits in the pause win, holding the beam constantly does not, and a jump clears the ring.
3. **Mars fight and the Moon lesson.** New Mars stage between cave and bearing.
   *Done when:* the automated player passes with all four playing styles, and saving and reloading mid-fight works. **You get a playable version here** to judge how the fight feels. I carry on with steps 4 to 6 meanwhile and tune the numbers when you tell me.
4. **Placing by ear.** Moon antenna and Mars post.
   *Done when:* a placed post stands in the same spot after saving, reloading and flying away and back; checked in screenshots on the real terrain.
5. **Ice fight at Enceladus.** *Done when:* it ends on its own even if you do nothing, and nobody has to climb to 14 km twice.
6. **Titan storm, Jupiter lightning, Geiger clicks, setting "Gegenwehr".** *Done when:* finishing in time and too late both continue the story.
7. **Voice.** About 12 new lines for LOT, in the same voice as before. None for Falk or Johanna.
8. **Free roam.** Posts on the other eight landable worlds with markers, two more machines.
9. **Finish.** Full playthroughs in all four styles and both endings on the final build, screenshots, README (it still says combat and building are deliberately missing), new packages and online version.

**If it has to be smaller:** drop step 8 first, then the Moon lesson fight, then the lightning.

## 6. What could go wrong

1. **The fight works but isn't fun.** My automated player aims perfectly and can't judge that, and there is no graphics card here. That is why you get a version after step 3. Fallback: longer pause, two hits instead of three.
2. **Uneven ground.** Machine or post could float or sink. Both stay on open, checked ground; invalid spots snap to the nearest valid one.
3. **It feels like nagging.** Every danger is short, announced and soft. If one annoys, "ruhig" removes the consequences and T still handles the walking and flying between fights.

## 7. Notes for the build

Playing times come from the automated player's last full run (2,579 s); added times are estimates. Physics figures are calculated from the code, not yet tried in the game.

- **New files:** `src/game/machines.ts` (Schürfer, numbers table on top), `src/game/ice.ts` (plume), `src/game/posts.ts` (preview, rules, saving), `tools/props/build_schuerfer.py` (at most 8,000 triangles, template `build_knocker.py`). Post parts exist: `rtg` in `lot_camp.glb`, `dipole_antenna.glb`.
- **Beam:** hostile targets are scan points with a flag. They must bypass `finish()` in `scan.ts`, which would mark them done, write a log entry and trigger LOT's scan remarks. `held()` in `input.ts` ignores mouse buttons today.
- **Goals:** use the existing kinds `scan`, `use`, `walk` and `fly`, so T and the automated player understand them. During the listening pause the goal is `scan` on the horn; outside it is `walk` to 5 m from the machine, otherwise the automated player is knocked out of range and stalls. Fights need their own loop: `c.scan()` waits for a mark that hostile points never get.
- **Beam penalty** needs its own angle check in `machines.ts`, because `scan.ts` skips targets without a position.
- **Ring:** hits only below 0.15 m foot height; visible dust at most 0.2 m. By calculation that gives 0.56 s of safe air on Mars and 1.25 s on the Moon.
- **Knockback:** 3 m/s sideways plus 1.2 m/s up. On the ground the suit's own control would cancel a push within about 1 m.
- **Moon machine** is placed at runtime, halfway between rack and ladder and 3 m off the line, because the ship may land up to 450 m away.
- **Placing by ear:** receiver level depends on viewing angle today. Use an `omni` source whose `strength` is set from the distance each frame; on the Moon a plain tone without pulse. Suppress the guide's "off course" message while placing.
- **Holds** never longer than 2 s: the automated player presses for 2.3 s, then lets go.
- **Timers** count `s.dt`, never `c.delay()`, which runs ten times faster while dialogue is skipped.
- **Ship fight** is simulated relative to the ship: pieces (4 m, blocks 8 m in radius) start 450 m ahead of the nose within ±25°. The beam follows your view in the cockpit and the ship's nose in the outside view, where the camera swings in behind the ship; a thin ring shows where it points. It never uses `crash()`, which would put the ship back at 3.5 km or lower. Goal `scan` with r = 100000 makes the automated player aim without flying off. Speed is capped at 180 m/s during the fight, so a tap of W does not throw you out; Shift lifts the cap. Beyond 3 km the waves pause and the goal returns to `fly`, which brings T back; they go on within 1.4 km. During the fight T and D-pad right switch the aiming help on and off, and the landing autopilot is off. Planets and moons are not scannable during the fight.
- **Titan:** mast at least 14 m inland, so no anchor lands in the methane.
- **Boarding** during a fight or the storm pauses it.
- **The Moon fight** keeps the goal `enter`, so T and the ladder jump keep working. It therefore needs its own test, because the automated player walks past it.
- **Saving:** `flags.posts` (body, latitude, longitude, heading) and `flags.machines` (the same plus hits and switched off). Saves already past Mars or Titan get those posts for free. `flags` is already saved whole, so old saves keep working. Existing stage names stay.
- **Moving machines** push the player with a simple cylinder; `eva.colliders` refreshes only when `origin` changes.
- **Keep-out:** 14 m around the ship and the automatic landing spot, because the ship does not collide with placed objects. If someone lands on a post by hand, it moves 14 m aside.
- **Music:** one more input for the existing danger layer in `score.ts`. No new tracks.
- **Free roam:** Moon, Mars and Titan count from the story, which leaves eight worlds. The route guide is off after the ending (`guide.ts`), so posts and machines need their own markers there.
