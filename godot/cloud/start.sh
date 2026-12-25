#!/bin/bash
# Starts a cloud session for one task of the port:  godot/cloud/start.sh c1 [--print]
# --print only shows the text, to paste into a new session at claude.ai/code (repository of the game, branch godot-port).
cd "$(dirname "$0")/../.." || exit 1
task=${1,,}
if [ -z "$task" ] || ! grep -q "| \*\*$task\*\* " godot/cloud/README.md; then
  echo "Which task? One of: $(grep -oP '^\| \d \| \*\*\K\w+' godot/cloud/README.md | tr '\n' ' ')"
  exit 1
fi
prompt="Do task ${task^^} of the Godot port on your own, from start to finish.
Read CLAUDE.md and godot/cloud/README.md first and follow the steps there exactly; the task itself is in section 8 of docs/PLAN_GODOT.md.
Your branch is cloud/$task, made from origin/godot-port. Push it after every commit. Do not touch main or godot-port, and open no pull request.
Nobody watches the session: make decisions yourself and write them into godot/cloud/reports/$task.md. You are done when godot/cloud/check.sh passes, the review is worked in, and the report is pushed."
if [ "$2" = --print ]; then
  echo "$prompt"
  exit
fi
[ "$(git branch --show-current)" = godot-port ] || { echo "Switch to godot-port first: the session starts from the current branch."; exit 1; }
[ -z "$(git status --porcelain)" ] || { echo "There are uncommitted changes. The cloud would not see them."; exit 1; }
git fetch -q origin godot-port || exit 1
[ "$(git rev-parse HEAD)" = "$(git rev-parse origin/godot-port)" ] || { echo "godot-port differs from GitHub. Pull or push first."; exit 1; }
exec claude --cloud "$prompt"
