#!/usr/bin/env bash
# Prints where TechieRag.Media's native build is, every two minutes, on the run page (REQ-FN-072).
#
# The picture library's cmake writes to obj/native/sd-configure.log and obj/native/sd-build.log, not to the
# step's output, so a long or stuck build showed nothing for hours (run 51586900106, 24 Dec 2026). The Build
# step starts this in the background and stops it when the build ends. cmake's build log carries a percent
# ("[ 45%] Building C object ..."), so each line shows how far the build has come.
#
# Usage: watch-native-build.sh [project-dir] [seconds-between-lines]
set -u
dir="${1:-src/TechieRag.Media}"
every="${2:-120}"
start=$(date +%s)

while sleep "$every"; do
  minutes=$(( ( $(date +%s) - start ) / 60 ))
  build=$(find "$dir" -name 'sd-build.log' 2>/dev/null | head -1)
  configure=$(find "$dir" -name 'sd-configure.log' 2>/dev/null | head -1)
  if [ -n "$build" ]; then
    percent=$(grep -o '\[ *[0-9]*%\]' "$build" | tail -1)
    last=$(tail -n 1 "$build" | cut -c1-200)
    case "$last" in
      *"$percent"*) echo "[native build, ${minutes} min] picture library: $last" ;;
      *) echo "[native build, ${minutes} min] picture library: $percent $last" ;;
    esac
  elif [ -n "$configure" ]; then
    echo "[native build, ${minutes} min] picture library, cmake configure: $(tail -n 1 "$configure" | cut -c1-200)"
  else
    echo "[native build, ${minutes} min] video engine (make), or the .NET part of the build"
  fi
done
