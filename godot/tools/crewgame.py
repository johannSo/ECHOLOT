#!/usr/bin/env python3
"""Three real games without a window play together over a real relay on this computer, each in a process of its own and with another
frame rate. Bots go through "Fly together", the lobby and the story:
  start    m0 and m1; one is torn away (killed) and comes back to the same seat, later the host closes the game and comes back
  machine  the fight with the machine on Mars (m3/schuerfer) up to the next stage
  ending   m10 up to the free exploring
At the end of each part all have to see the same. Everything runs in real time, because the connection does.

  crewgame.py [start] [machine] [ending] [--folder F] [--port P]    without a part: all three, one after the other
Exit code 1 if something was different, an error was reported or a part took too long."""
import json, os, shutil, signal, subprocess, sys, time
from pathlib import Path

HERE = Path(__file__).resolve().parent.parent
RATES = [60, 25, 40]
# From, until, longest time in s.
PARTS = {'start': (None, 'm2', 1500), 'machine': ('m3/schuerfer', 'm3/posten', 600), 'ending': ('m10', 'free', 900)}
# Belong to each player alone, or are compared by their place (tests/Crew/CrewBench.State.cs).
OWN_FLAGS = {'posts', 'props', 'machines', 'storm', 'ring_ok'}


def option(name, default):
    return sys.argv[sys.argv.index(name) + 1] if name in sys.argv else default


class Game:
    def __init__(self, folder, seat, port, start):
        self.folder, self.seat, self.port, self.start = folder, seat, port, start
        self.own = folder / str(seat)
        self.starts = 0
        self.launch()

    def launch(self):
        self.starts += 1
        (self.own / 'state').unlink(missing_ok=True)
        args = ['godot', '--headless', '--path', str(HERE / 'game'), '--max-fps', str(RATES[self.seat]), '--', '--crew', str(self.folder), '--seat', str(self.seat),
                '--relay', f'ws://127.0.0.1:{self.port}/__crew', '--crew-bot', '3']
        if self.start and self.seat == 0 and self.starts == 1:
            args += ['--from', self.start]
        self.log = open(self.folder / f'game-{self.seat}-{self.starts}.log', 'w')
        self.process = subprocess.Popen(args, stdout=self.log, stderr=subprocess.STDOUT)

    def state(self):
        try:
            return json.loads((self.own / 'state').read_text())
        except (OSError, ValueError):
            return None

    def close(self, wait=20):
        """Closes the window, so that the others are told."""
        if self.process.poll() is not None:
            return
        self.own.mkdir(exist_ok=True)
        (self.own / 'quit').touch()
        try:
            self.process.wait(wait)
        except subprocess.TimeoutExpired:
            self.kill()

    def kill(self):
        if self.process.poll() is None:
            self.process.send_signal(signal.SIGKILL)
            self.process.wait()


def differences(states):
    """What the games see differently."""
    found = []
    first = states[0]
    for i, s in enumerate(states[1:], 1):
        for key in ('at', 'no', 'done', 'body', 'landed'):
            if s[key] != first[key]:
                found.append(f'{key}: {first[key]} / {s[key]} (seat {i})')
        for key in ('log', 'scanned'):
            if set(s[key]) != set(first[key]):
                found.append(f'{key}: only seat 0 {sorted(set(first[key]) - set(s[key]))}, only seat {i} {sorted(set(s[key]) - set(first[key]))}')
        a, b = ({k: v for k, v in x['flags'].items() if k not in OWN_FLAGS and not k.startswith('bark_')} for x in (first, s))
        for key in sorted(a.keys() | b.keys()):
            if a.get(key) != b.get(key):
                found.append(f'flag {key}: {a.get(key)} / {b.get(key)} (seat {i})')
        for table, field in (('machines', 'hits'), ('machines', 'off'), ('posts', 'k')):
            x, y = first['flags'].get(table) or {}, s['flags'].get(table) or {}
            for key in sorted(x.keys() | y.keys()):
                if (x.get(key) or {}).get(field) != (y.get(key) or {}).get(field):
                    found.append(f'{table} {key} {field}: {(x.get(key) or {}).get(field)} / {(y.get(key) or {}).get(field)} (seat {i})')
        if s['mode'] == first['mode'] == 'flight' and s['body'] == first['body'] and s['landed'] and first['landed']:
            far = sum((p - q) ** 2 for p, q in zip(s['ship'], first['ship'])) ** 0.5
            if far > 1:
                found.append(f'ship {far:.1f} m apart (seat {i})')
    return found




class Part:
    def __init__(self, name, folder, port):
        self.name, (self.start, self.until, self.limit) = name, PARTS[name]
        self.errors, self.begin, self.at, self.events = [], time.time(), '', []
        self.folder = folder / name
        # Only what this script has made itself.
        mine = self.folder / 'made-by-crewgame'
        if self.folder.exists() and not mine.exists():
            sys.exit(f'{self.folder} is there already and was not made by this script. Choose another --folder.')
        shutil.rmtree(self.folder, ignore_errors=True)
        self.folder.mkdir(parents=True)
        mine.touch()
        env = dict(os.environ, PUBLIC_URL=f'http://127.0.0.1:{port}', PORT=str(port), LISTEN='127.0.0.1')
        dll = HERE / 'relay/bin/Debug/net10.0/echolot-relay.dll'
        self.relay = subprocess.Popen(['dotnet', str(dll)], env=env, stdout=open(self.folder / 'relay.log', 'w'), stderr=subprocess.STDOUT)
        self.games = [Game(self.folder, seat, port, self.start) for seat in range(3)]

    def say(self, text):
        print(f'{time.time() - self.begin:6.0f} s  {text}', flush=True)

    def states(self):
        return [g.state() for g in self.games]

    def ended(self):
        for g in self.games:
            if g.process.poll() is not None:
                self.errors.append(f'seat {g.seat} has ended by itself with code {g.process.returncode}')
        return bool(self.errors)

    def wait(self, what, seconds, done):
        end = time.time() + seconds
        while time.time() < end:
            if self.ended():
                return False
            states = self.states()
            shown = next((s for s in states if s and s['host']), None)
            if shown and shown['at'] != self.at:
                self.at = shown['at']
                self.say(f'{self.at}, host seat {states.index(shown)}, frames per s {[s and s["fps"] for s in states]}')
            if all(states) and done(states):
                return True
            time.sleep(0.5)
        self.errors.append(f'{what}: not within {seconds} s; ' + ', '.join(f'{s["at"]} no {s["no"]}, sees {s["members"]}' if s else 'nothing' for s in self.states()))
        return False

    def past(self, at):
        return lambda states: any(s['at'].startswith(at) or (at == 'free' and s['done']) for s in states)

    @staticmethod
    def together(states):
        return all(len(s['members']) == 3 for s in states) and len({s['no'] for s in states}) == 1

    def trouble(self):
        """One is torn away and comes back, then the host closes the game and comes back."""
        if not self.wait('start of m1', 700, self.past('m1')):
            return False
        lost = self.games[2]
        slot = lost.state()['slot']
        lost.kill()
        self.say('seat 2 torn away')
        if not self.wait_others('the others notice', 40, [0, 1], lambda states: all(len(s['members']) == 2 for s in states)):
            return False
        lost.launch()
        if not self.wait('seat 2 back', 120, self.together):
            return False
        if lost.state()['slot'] != slot:
            self.errors.append(f'came back to slot {lost.state()["slot"]} instead of {slot}')
        self.say(f'seat 2 back in slot {slot}')
        host = next(g for g in self.games if g.state()['host'])
        host.close()
        self.say(f'host (seat {host.seat}) has closed the game')
        rest = [g.seat for g in self.games if g is not host]
        if not self.wait_others('a new host', 40, rest, lambda states: sum(s['host'] for s in states) == 1 and all(len(s['members']) == 2 for s in states)):
            return False
        host.launch()
        ok = self.wait('the old host back', 120, self.together)
        self.say('everybody aboard again')
        return ok

    def wait_others(self, what, seconds, seats, done):
        end = time.time() + seconds
        while time.time() < end:
            states = [self.games[i].state() for i in seats]
            if all(states) and done(states):
                return True
            time.sleep(0.5)
        self.errors.append(f'{what}: not within {seconds} s')
        return False

    def run(self):
        try:
            self.say(f'part "{self.name}": {self.start or "a new journey"} up to {self.until}')
            ok = self.name != 'start' or self.trouble()
            if ok and self.wait(self.until, self.limit, lambda states: all(self.past(self.until)([s]) for s in states)):
                self.compare()
        finally:
            for g in self.games:
                g.close()
            self.relay.terminate()
            self.relay.wait()
        for text in self.errors:
            print('  WRONG', text)
        print(f'{"BAD " if self.errors else "ok  "} {self.name}, {time.time() - self.begin:.0f} s', flush=True)
        return not self.errors

    def compare(self):
        """What still evens out gets its time."""
        found, end = [], time.time() + 45
        while time.time() < end:
            time.sleep(1)
            states = self.states()
            if all(states):
                found = differences(states) + [f'the picture is dark (seat {i})' for i, s in enumerate(states) if s['fade'] < 1]
                if not found:
                    break
        self.errors += found
        for g in self.games:
            self.errors += [f'seat {g.seat}: {e}' for e in g.state()['errors']]
        if not found:
            s = self.states()[0]
            self.say(f'all the same: {s["at"]}, {len(s["log"])} log entries, {len(s["scanned"])} measured, machines {s["flags"].get("machines")}')


def main():
    skip = {option('--folder', None), option('--port', None)}
    names = [a for a in sys.argv[1:] if a in PARTS and a not in skip] or list(PARTS)
    folder, port = Path(option('--folder', '/tmp/echolot-crewgame')).resolve(), int(option('--port', '4390'))
    for project in ('game/Echolot.csproj', 'relay/Echolot.Relay.csproj'):
        subprocess.run(['dotnet', 'build', str(HERE / project), '-v', 'q', '--nologo'], check=True, stdout=subprocess.DEVNULL)
    return 0 if all([Part(n, folder, port).run() for n in names]) else 1


if __name__ == '__main__':
    sys.exit(main())
