# ECHOLOT

*[Deutsche Fassung](README.md)*

A space game in the browser. March 2080: you are Mika Arndt, alone aboard the *Kormoran*. A telescope on the far side of the Moon hears a rhythm in Jupiter's radio noise, and you follow it from the Moon to Triton. Or there are two, three or four of you on board. The Sun, planets and moons stand, tilt and shine according to real data. Only the story, the ship and the life forms are invented.

The story takes about an hour. After that the whole system is open to explore.

## Starting

You need [Node.js](https://nodejs.org) version 18 or later and an up-to-date Chrome or Edge. In the game package it comes ready-built in `dist/`; nothing is installed and nothing is downloaded.

```bash
node start.mjs
```

The browser opens by itself. A double click works too: `start.bat` (Windows), `start.command` (macOS), `start.sh` (Linux). Opening `dist/index.html` directly does not work, because browsers then block the game data from loading.

Headphones and full screen (F11) are worth it. If it stutters, choose **Settings → Quality → Low**.

### From this repository

The repository contains all the game data in `public/`, but no ready-built `dist/`. Build it once yourself:

```bash
npm install && npm run build
node start.mjs
```

### "The game failed to start" with `[object Event]`

This usually means game data is missing; in that case the browser is not to blame, even though the message suggests it. Check that `public/` is complete, then build again. The original source package `echolot-quellen.zip` lacks this folder: use this repository or the game package `echolot-spiel.zip` instead.

First press Ctrl+C to quit any ECHOLOT that is still running, otherwise the old one opens again.

## Playing together

Two to four people fly one ship through the same story; three works best. One person steers, the others listen, measure and search at three sensor heads on the outside of the ship. On the ground everybody gets out. You can swap places at any time, and friends can join in the middle of the journey.

In the main menu one person chooses **Fly together → Open a ship**. The game shows a code of five characters. The others enter it under **Fly together**, choose a character and press **Ready**. Then you cast off.

**With the downloaded game, on the same network.** Only one person needs the download and Node.js.

1. They start the game with `node start.mjs` and open a ship.
2. If the firewall asks, they allow Node on private networks.
3. The game shows a link. The others open it in Chrome or Edge on their own computers.

The window running `start.mjs` stays open for as long as you play. `node start.mjs --lan` opens your own network right at the start and prints the address in that window. If you don't live together you need a shared VPN; if the game doesn't recognise its address, `--lan=ADDRESS` helps.

**On your own server.** Everybody just opens the link, wherever they are; nobody needs the download. [On a server](#on-a-server) explains how to set it up.

**As a page on claude.ai.** Everybody signs in there. The person who owns the page invites the others by name through **Share** at the top, gives them the right to comment (Commenter) and sends them the link. Viewing alone is not enough for people outside the owner's organization: claude.ai then withholds the models and maps from them. Anyone who opens the page sees your ship in the list under **Fly together**.

Good to know:

- The journey is saved on every player's computer. Next time you can pick it in the lobby. A journey somebody started alone can be taken along as a copy.
- If the connection breaks, reloading the page takes you straight back. If somebody leaves, the others fly on.
- Everybody needs the same version of the game. When the page on claude.ai is published again, the running journey ends for everyone; the saved state stays. A new version on your own server interrupts the journey too.
- English and German can be mixed in one crew.
- The game has no voice chat. Some radio lines are heard by one person only: tell the others. If you are in the same room, switch that on in the lobby; those lines then appear as subtitles only.
- So far, playing together has been tested on a single computer only, with several browser windows and with test players. An evening with real people, a second computer on the home network and the claude.ai page with several accounts are still to be tried.

## On a server

The `Dockerfile` builds the game and runs `start.mjs` on port 4280. Put a proxy in front of it that handles https and lets WebSockets through.

| Setting | Meaning |
|---|---|
| `PUBLIC_URL` | the address everybody opens the game at, for example `https://echolot.example.com`, without a path. Without it, only playing alone works |
| `PORT` | port, 4280 by default |
| `LISTEN` | address the game listens on. The Dockerfile sets `0.0.0.0`, otherwise it is `127.0.0.1` |

```bash
docker build -t echolot .
docker run -d --restart unless-stopped -p 127.0.0.1:4280:4280 -e PUBLIC_URL=https://echolot.example.com echolot
```

**With [ServerOS](https://serveros.com):**

1. Point the domain's DNS at the server.
2. On the machine's page choose **Deploy service → Your own code** and enter the address of this repository.
3. Set the port to 4280 and add the setting `PUBLIC_URL`.
4. Enter the same domain under **Address**.

Good to know:

- Run a single instance: ships live in memory, so people on different instances can't find each other.
- There is no login. Anyone who knows the address can play; at most 28 people can play together at the same time.
- The image is about 800 MB.

## Language

The game speaks English and German: voices, subtitles, menus, logbook and cockpit. On the first start it follows your browser's language. You can switch on the loading screen, in the main menu and in the settings. The game reloads for this; your progress is kept.

## Controls

F1 shows the overview in the game, with the keys of your keyboard. A gamepad works as well.

| In the ship | |
|---|---|
| Mouse | point the nose |
| W / S, A / D | thrust forward and back, sideways |
| Space / C | climb and descend, take off |
| Q / E | roll |
| Shift, X | full thrust, brake to a stop |
| V | cockpit or outside camera |
| G, **B** | landing gear, autoland |
| **T**, M | autopilot to the destination or cruise, system map |

| On foot | |
|---|---|
| W A S D, Shift | walk, walk faster |
| Space | jump |
| **F** | use, step outside, climb aboard |
| L, O, V | helmet lamp, sun visor, outside view |

| Everywhere | |
|---|---|
| hold **R** or the left mouse button | aim and scan; the same beam shuts down prospectors and shatters ice |
| N, J, P | Listener, logbook, photo mode |
| **T** | autopilot to the destination, also on foot and in the capsule; on the way back straight to the ladder |
| **Enter** | next radio line; held: skip the whole conversation |
| Esc | pause; in a crew the menu, while the others fly on |

| Together | |
|---|---|
| **1** | take the controls |
| **2**, **3**, **4** | sensor head on the mast, belly, stern |
| V | back from the head to the cabin |
| Space at a head | give power |
| K, U | set a mark, call something to the others |
| I | catch up with the others |
| **F** near friends | help up, share air |

In the diving capsule the ship's keys apply; **E** sends a sonar ping.

## What is in it

- **Story:** eleven chapters from Earth orbit via the Moon, Venus, Mars, Jupiter, Europa, Enceladus, Titan and Uranus to Triton and back, with a turning point under Europa's ice and two endings. Every radio line is voiced and subtitled.
- **Solar system:** the Sun, eight planets, 21 moons, Ceres and Pluto in real size, tilt and position for the date in the game. You can land on eleven worlds: Mercury, the Moon, Mars, Io, Europa, Ganymede, Callisto, Enceladus, Titan, Miranda and Triton. Venus and Jupiter you visit in their upper clouds, the rest from orbit.
- **Ship:** the *Kormoran* with hatch, ladder and a fully modelled cockpit; its screens show the values of the flight model.
- **On foot:** walking and jumping follow the gravity of the place. The diving capsule takes you under Europa's ice.
- **Prospectors:** abandoned mining robots that hammer the ground and listen for water, which includes you. Jump over the dust ring and hold the scanner beam on the open horn. There are no weapons, and you never fight a living thing.
- **Listening posts:** on eleven worlds you set up a station by ear, three of them in the story, the others while exploring freely.
- **Tension:** chunks of ice in the plumes of Enceladus, lightning close by on Jupiter, and a gust front on Titan that your mast has to be anchored for. You cannot lose anything for good, and the story always goes on. If you prefer no pressure, choose **Settings → Resistance → Calm**.
- **Life forms:** eight invented species, each with a logbook entry.
- **Sound:** music that reacts to place and situation. In a vacuum you hear only what hull and suit carry.

## What is missing on purpose

- **Landing on Venus and Earth.** No crewed ship survives the ground of Venus, and the *Kormoran* has no heat shield for Earth.
- **Landing on small moons, Ceres and Pluto.** There would have been no worked-out places there.
- **Weapons, trade, base building.** The game is about flying, walking and listening. Even the prospectors are beaten by listening well.
- **Touchscreen controls.** It is built for keyboard and mouse or gamepad.

## Where it departs from real space

- **Travel time.** An invented constant-thrust drive gets you there in weeks or months instead of years. The cruise shortens those days to about half a minute; date and planets move on correctly meanwhile.
- **Flying.** Close to the ground the ship flies slowly, high up much faster than a real one could. An on-board computer brakes the drift; with the key for "release drive control" you drift freely.
- **Long distances.** The further the destination, the faster ship, capsule and suit travel; close to it the calm pace returns. A real spacesuit does not walk that fast, and a real diving capsule does not do 14 m/s.
- **Position of the Sun.** The ship arrives when the light at the landing site is right.
- **Terrain.** The Moon, Mercury, Mars and Enceladus are really surveyed, Titan only coarsely. On Io, Europa, Ganymede, Callisto, Triton and Miranda the position of the features is right, the height is estimated from photos. Fine detail below the resolution of the maps is computed everywhere.
- **Areas never photographed.** The northern halves of Triton and the moons of Uranus are filled in.
- **Colours.** They follow published spectra and photos but are approximations. The exposure adapts like a camera's; out at Neptune it would be darker to the eye.
- **Ice in the plumes.** The real plumes of Enceladus are fine ice dust. Chunks big enough to threaten a ship are invented.
- **Prospectors.** No such robot exists. Seismic surveying, striking the ground and listening, is common on Earth, and Apollo used it on the Moon.
- **The life and the chain of signals are invented.** The planetary alignment is not: in 2080 Jupiter, Saturn and Uranus stand almost in line as seen from the Sun. Neptune, however, is on the other side of the Sun; that the echo reaches Triton as well is invented.

## What has been checked and what has not

- The story was played in a real browser by a test program that goes the same ways you do: flying, landing, stepping outside, walking, using, listening. It was run in both languages on the delivered build, from a fresh start to the credits, without an error message. Pictures were taken at all important places and compared with photos from space probes.
- **Not measured: the frame rate on a real graphics card.** The test machine had none. The limits for triangles, shadows and memory are set for notebooks, and the resolution adapts while playing. A machine with a graphics card has to confirm that.
- **Not heard by ear: the sound.** Levels, transitions, loops and the pronunciation of both voice versions were checked only with measuring programs and speech recognition.
- The quality level "High" was looked at in seven places of the story, "Medium" throughout.
- The gamepad was only simulated, not tried with a real device.

## What should be improved next

1. Play on several notebooks and tune the quality levels to measured frame rates. The clouds of Venus and Jupiter cost the most.
2. Record the voices with actors. The current ones are generated.
3. Compress the textures of ship, cockpit and astronaut; that saves graphics memory and loading time.
4. The cliff edge on Miranda looks softer up close than real broken ice.
5. More landing sites with finds of their own away from the story, above all on Mercury, Io, Ganymede and Callisto.

## Pictures

Current pictures from the game are in `docs/screenshots/`: `auswahl` (selection in high quality), `handlung` (one complete run in order), `gemeinsam` (one journey with three players, low quality) and `oberflaeche` (menus, map, logbook).

## Sources

All maps, photos, sounds, fonts and programs used are listed with origin and licence in `CREDITS.md` and in the game under **Sources and thanks**.

Building it yourself: `npm install && npm run build`. For platforms with a limited number of files, `node tools/hosted.mjs` then packs the voices into one file per language and shrinks the height maps without loss. The plan with the history of the work is in `PLAN.md` (German).
