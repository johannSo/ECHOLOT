# Phase G: co-op

**State: in progress.** Finished: G2b, the relay of G2 and its client. In progress: G1 (branch state in the commits "Godot port G1: …"). Not begun: G3.
To continue: the same prompt again; the open points are at the end of every section.

## G1: shared state without a network

In progress.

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
