# ECHOLOT relay

Passes the state of every player on to the others of the same crew, so that people can play together over the internet by typing nothing but a five-letter code. It is the same class the game uses at home (`godot/core/Crew/Net/Relay.cs`), in a program of its own.

It keeps the newest state of everybody who is there, in memory only. It stores nothing and logs neither names nor codes nor addresses nor messages.

All names below are placeholders: put your own in place of `relay.example.com`.

## What you need

- a server with Docker and a reverse proxy that already ends https for other sites (Caddy, nginx, Traefik …)
- a subdomain that points to the server

## Setup

1. Copy the repository to the server, or only `godot/Directory.Build.props`, `godot/relay/` and `godot/core/Crew/Net/`.
2. In `godot/relay/` write the file `.env`:

   ```
   PUBLIC_URL=https://relay.example.com
   ```

3. Start it in the same folder:

   ```
   docker compose up -d --build
   ```

   It now listens on `127.0.0.1:8080`, only for the server itself. If the port is taken, change the first `8080` in `compose.yaml`.

4. Let the reverse proxy forward the subdomain. It has to leave `Host` as it is, let WebSockets through and add the address of the player to `X-Forwarded-For`.

   Caddy does all three by itself:

   ```
   relay.example.com {
       reverse_proxy 127.0.0.1:8080
   }
   ```

   nginx, inside the `server` block of the subdomain:

   ```
   location / {
       proxy_pass http://127.0.0.1:8080;
       proxy_http_version 1.1;
       proxy_set_header Host $host;
       proxy_set_header Upgrade $http_upgrade;
       proxy_set_header Connection "upgrade";
       proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
       proxy_read_timeout 120s;
   }
   ```

5. Check it:

   ```
   curl https://relay.example.com/healthz
   ```

   The answer is `ok`.

6. Tell the game: in the settings under "Relay", or for everybody in the constant `Nets.BuiltInRelay` (`godot/core/Crew/Net/Nets.cs`): `wss://relay.example.com/__crew`.

If the proxy itself runs in a container, put it into the same Docker network, forward to `relay:8080` and set `TRUSTED_PROXY` to the address or the network of the proxy.

## Settings

| Variable | Meaning |
|---|---|
| `PUBLIC_URL` | Address the players use, without a path. Only requests with this `Host` and this `Origin` are let in. Required |
| `TRUSTED_PROXY` | Addresses or networks of the proxy, separated by commas. Only from there `X-Forwarded-For` is believed. If it is missing, all players count as one computer, and only 8 can play |
| `LISTEN` | Address to listen on, by default `127.0.0.1`; `0.0.0.0` in the container |
| `PORT` | By default `8080` |

## Limits

6 KiB per message, 8 players per room, 60 messages a second and player, 128 connections in all, 8 per address, 10 joins per minute and address into rooms that do not exist (then nobody new gets in from there for the rest of the minute, so codes cannot be guessed). The container gets 128 MB, half a core and no rights; it does not run as root, starts again by itself, and `docker compose ps` shows its health.

## Load test

With 16 crews of four, everybody sending the largest state the game allows ten times a second:

```
PUBLIC_URL=http://127.0.0.1:8080 docker compose up -d --build
node load.mjs --pid $(docker inspect -f '{{.State.Pid}}' $(docker compose ps -q))
```

Do this on a test computer, not on the server while people play. The measured numbers are in `godot/cloud/reports/coop.md`.
