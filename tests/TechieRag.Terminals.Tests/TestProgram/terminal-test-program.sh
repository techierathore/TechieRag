#!/bin/bash
# REQ-FN-081 / BRD-302: the deterministic interactive test program for TechieRag.Terminals. Every mode prints the
# same thing every run; nothing depends on time beyond short fixed pauses. Run as: bash terminal-test-program.sh <mode>.
#   tty         print the controlling terminal and whether /dev/tty opens, then exit 0
#   exit N      print "exiting with N" and exit with code N
#   prompt      ask "Your name? " with no newline, read a line, answer "Hello, <name>!", exit 0
#   live        print "tick 1" to "tick 5", 0.3 s apart, then exit 0
#   redraw      full-screen program on the alternate screen: three frames drawn with cursor moves and overwrites,
#               a UTF-8 character written in two halves, then wait for q and leave the alternate screen
#   size        print "size ROWS COLS" now and on every resize, until q
#   interrupt   print "working" and sleep; on Ctrl+C print "interrupted" and go back to "ready> "
#   child       start a background child (sleep 600) that prints its pid, then wait for input
#   orphan      start a grandchild (sleep 600) that leaves its parent, keeps the terminal and ignores SIGHUP
#   secret      print an API key, a password line and a bearer token, then wait for input
#   password    ask "Password: " with echo off
#   permission  ask "Allow the tool to delete 3 files? [y/N] "
set -u
mode="${1:-}"
case "$mode" in
  tty)
    echo "tty=$(tty)"
    if { exec 3</dev/tty; } 2>/dev/null; then echo "devtty=ok"; else echo "devtty=missing"; fi
    ;;
  exit)
    echo "exiting with ${2:-0}"
    exit "${2:-0}"
    ;;
  prompt)
    printf 'Your name? '
    IFS= read -r name
    echo "Hello, ${name}!"
    ;;
  live)
    for i in 1 2 3 4 5; do echo "tick $i"; sleep 0.3; done
    ;;
  redraw)
    printf '\033[?1049h\033[2J\033[H'
    printf '+------------------+\r\n|                  |\r\n|                  |\r\n+------------------+'
    for frame in 1 2 3; do
      printf '\033[2;3HFRAME %s of 3   ' "$frame"
      printf '\033[3;3Hprogress %s0%%  ' "$((frame * 3))"
      sleep 0.2
    done
    printf '\033[3;3H\033[K'
    printf '\033[3;3Hdone caf'
    printf '\303'
    sleep 0.3
    printf '\251 \346\274\242'
    printf '\033[3;20H|'
    printf '\033[6;1Hpress q'
    while IFS= read -rsn1 key; do [ "$key" = q ] && break; done
    printf '\033[?1049l'
    echo "left full screen"
    ;;
  size)
    trap 'echo "size $(stty size)"' WINCH
    echo "size $(stty size)"
    while true; do
      IFS= read -rsn1 -t 1 key && [ "$key" = q ] && break
    done
    ;;
  interrupt)
    interrupted=
    trap 'interrupted=1' INT
    echo working
    while [ -z "$interrupted" ]; do sleep 0.1; done
    echo interrupted
    printf 'ready> '
    IFS= read -r line
    echo "got $line"
    ;;
  child)
    sleep 600 &
    echo "child=$!"
    printf 'waiting> '
    IFS= read -r line
    ;;
  orphan)
    # A grandchild that leaves its parent (the subshell ends, so it is no longer a descendant) but keeps this
    # terminal as its controlling terminal, and ignores the hang-up: only a kill that finds it by terminal ends it.
    ( trap '' HUP; sleep 600 & echo "orphan=$!" )
    printf 'waiting> '
    IFS= read -r line
    ;;
  secret)
    echo "OPENAI_API_KEY=sk-proj-AbCdEf0123456789AbCdEf0123456789"
    echo "db password: hunter2-correct-horse"
    echo "Authorization: Bearer abcdefghijklmnopqrstuvwxyz012345"
    echo "token ghp_0123456789abcdefghij0123456789ABCD"
    printf 'done> '
    IFS= read -r line
    ;;
  password)
    printf 'Password: '
    IFS= read -rs pw
    echo
    echo "password received"
    ;;
  permission)
    printf 'Allow the tool to delete 3 files? [y/N] '
    IFS= read -r answer
    echo "answer=$answer"
    ;;
  *)
    echo "unknown mode '$mode'"
    exit 64
    ;;
esac
