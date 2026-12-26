# Phase G: co-op

**State: in progress.** Finished: G2b, the relay of G2 and its client. In progress: G1 (branch state in the commits "Godot port G1: …"). Not begun: G3.
To continue: the same prompt again; the open points are at the end of every section.

## G1: shared state without a network

**Built:** `core/Crew/*` (session, packets, check, clock, keys, cards, tracks, seats, heads, finds, marks, phrases, help, capsules, cabin, machine fight, ice, ropes, repairs, sound), `core/Crew/Net/LoopHub.cs`, `core/Story/Coop/*` (the shared story: frame, m0 to m10, mail, catching up, free exploring).

**How it was tested**
- *Goldens from the browser code:* `tools/goldens/{crew,crewparts,crewsound}.ts` record packets, cards, hashes, sensor heads, capsules and sounds of `src/crew` (`node tools/goldens/run.mjs crew crewparts crewsound`).
- *Tables and texts of the missions* are read from `src/story/crew/m0…m10.ts` itself and compared entry by entry.
- *Whole crews:* `tests/Crew/{CrewBench*,Round*}.cs` let 2 to 4 complete games play over `LoopHub`, the counterpart of `tests/crewsim.mjs`.

@@G1TESTS@@

**Decisions and deviations**
- Numbers of journeys, stages and events are limited to 31 bits (the browser version took any whole number). The stage number wraps at 2^30 instead of 2^39.
- A packet with the same key twice or with half a character (`\ud800`) counts as nothing. The browser version could not see the first and cleaned the second.
- Names are normalised (NFC) with a table of our own (`core/Crew/Data/nfc.txt`, made by `tools/nfc.py`): .NET does nothing there with the setting `InvariantGlobalization`, which the port uses.
- Unknown fields of save games of a crew are dropped when saving. A broken record of the storm in a card is left out instead of refusing the card.
- The storage of a tab and reloading the page do not exist here. `CrewMemory` lives as long as the program and keeps seat, way and open connection when the game starts anew. If the program itself is closed, the key for coming back lies in the save folder, as before.
- `StorySystem.Reset`, `Radio.Vote` and a counter in the launch differ in form only: the interface is told on change instead of in every frame.
- The sensor head sits at the hull without the small movement of the suspension.
- `Round.Settle` (tests) compares once more before it judges a difference: a comparison could fall into the very frame in which a value was on its way.

## G2: network

**Built:** `core/Crew/Net/{Relay,Relay.Client,RelayOptions,HttpRequest,RelayLink,Nets}.cs`. One class `Relay`, used inside the game of whoever opens a ship at home and in `godot/relay`.

**Decisions and deviations**
- "At home" uses port 4280 like the browser version (or the next free one up to 4299), and the address field also takes a link of the browser version including its code.
- At home the relay lives in the game of whoever opened the ship. If that person leaves, the line of the others ends too; their journey is saved. The browser version had `start.mjs` as a program of its own there. Letting it go on would have meant an open port during solo play.
- The relay passes a state on exactly as it came (`start.mjs` writes it anew). A packet can therefore not grow on the way, and the check "inflated packet" has no counterpart. A state with the same key twice counts at the receiver as "is there, but shows nothing".
- A connection that ends because the relay ends is not reported as "has left".
- After 10 joins into rooms that do not exist, an address gets no new seat for the rest of the minute, not even with a right code (otherwise guessing would go on). Whoever comes back to their own seat is let in.
- IPv6 addresses count per /64, otherwise one household would have any number of addresses.
- Unencrypted relay addresses (`ws://`) are only accepted in the own network.

## G2b: relay as a container

**Built:** `godot/relay/{Echolot.Relay.csproj,Program.cs,Dockerfile,Dockerfile.dockerignore,compose.yaml,README.md,load.mjs}`. Nothing was deployed.

**Tests:** Docker works in the cloud machine once the daemon has been started by hand. The image was built (147 MB) and run with the settings of `compose.yaml` (user 1654, health check "healthy"). Load test with 16 crews of four, everybody 10 states a second of 3900 bytes, the largest size allowed, 40 s:

| | memory at most | CPU | states passed on | delay (median, 99 %, longest) |
|---|---|---|---|---|
| limit | 128 MB | 25 % of a core | 1920/s | |
| published program | 56 MB | 15.2 % | 1916/s | 26, 37, 44 ms |
| container | 55 MB (17.6 MB as Docker counts) | 12.7 % | 1915/s | 5, 38, 96 ms |

Other programs were running on the machine at the same time.

**Not tested:** the README with a real reverse proxy and https.

## G3: pictures and interface

**Built**
- *Interface:* `core/Crew/Ui/*` (logic without Godot) and `game/Ui/{CrewParts,TagsPart,HeadParts,CallParts,RepairParts,BoardingBlock,LobbyParts,LobbyScreen,CrewBlocks}.cs`: "Fly together" with all refusals, lobby, cards, list of players, second objective line and list of tasks, votes and offers, name plates, marks and phrases, picture of the sensor heads, repairs, crew page of the menu, section "Crew" of the keys, log entries, votes at the end, end picture and credits.
- *Pictures:* `game/Entities/Crew/*` (figures on foot, colours and chest display, people in the cabin, capsules), lamps of the friends (`game/Render/Post/FriendLampStage.cs`), moving sensor heads on the hull, capsules, seats and light circles in Conamara.
- *Sound:* `core/Crew/CrewSound*.cs`, `CrewTones.cs`.
- *Tools:* `tools/crew.sh`, `tools/crewgame.py`, the development window `game/dev/CrewWindow.cs`.

@@G3TESTS@@

**Decisions and deviations**
- The relay address is a setting. The built-in one is empty (`Nets.BuiltInRelay`), and "Fly together" says so and leads to "At home".
- *Versions:* `Check.Editions` lists the content hashes of all published editions, oldest first. With it the game can say whether the other side or this one has to update. A test demands that the last entry is the hash of this game, so a new edition cannot be forgotten.
- Whoever joins with a wrong code waits, as in the browser version, and is told that nobody answers there. The ship may still be opened.
- The gold visor leaves out the factor 1.25 for the surroundings, and people in the cabin mirror the sky from the direction of the canopy instead of an environment map.
- Shadows of friends are only drawn in the finer shadow maps (half edge up to 100 m).
- `Sound`: the pitch of steps comes from the sound's own random numbers, not from those of the game.

### To look at and listen to with a graphics card

Nothing of this was seen or heard here: the machine has no graphics card and no loudspeaker. `tools/crew.sh 3` opens three windows that are already aboard one ship and in the lobby; press "Cast off" in the first one. `--from <stage>` starts later in the story, `SOUND=all` lets every window play sound. Keys go to the window in front, the other players stand still meanwhile.

| Command | Where | What should be seen or heard |
|---|---|---|
| `tools/crew.sh 4` | main menu, lobby | Four cards with colour, name and rings; ready marks; count of three with tones, the last one higher. The same page in German and English |
| `tools/crew.sh 3` | first minutes (m0), cabin | Look around: the others sit to the right, to the left and behind, in suits without backpack, and turn their heads. The spare suit on the seat is gone |
| the same | keys 1 to 4 | Black lid for a moment, then the picture of the sensor head with its name, zoom and outline of the ship; no part of the hull closer than in the browser version |
| `tools/crew.sh 2 --from m1/station` | Moon, on foot | The friend walks with steps that hold on the ground, upper body turned to where they look; coloured bands on both arms and the backpack, initial and air on the chest, thin light at the rim of the helmet; name above the head from 8 m on. Lamp at night: light on the ground in front of them, halo around the lens. Steps dull and only within about 6 m |
| `tools/crew.sh 3 --from m3/schuerfer` | Mars, machine | The machine turns to whoever it hears; two scanners at once on one spot; a downed friend lies on the back, the picture of the downed player gets dark at the edge |
| `tools/crew.sh 3 --from m5/kapsel` | Europa | Row of capsules, each with its circle of light, open domes and one seat each; below the ice the friends' capsules with a light in their colour on top, their headlights on ice and wreck, motors of slightly different pitch |
| `tools/crew.sh 3 --from m6` | ring of Saturn | Beams of the friends from their sensor heads to the ice: thinner than the own one, blue-white |
| `tools/crew.sh 3 --from m7` | Titan, storm | Ropes creak at different pitches and from their direction, the creaking one flaps |
| `tools/crew.sh 2 --from m10` | ending | Votes in front of the choice, all look back together, credits with the names of the crew, end picture |

Frame rate: with three friends in view the browser version allowed 2 ms more on the setting "medium". Please compare with F3 or `--perf` on the weakest computer.

### What cannot be tested here
Two real computers, home networks and their firewalls (Windows asks whether the game may listen: the ship can only be found after "Allow"), the internet, a relay behind a real reverse proxy with https, pictures, sound, a real gamepad in the hand, hours of play with people.
