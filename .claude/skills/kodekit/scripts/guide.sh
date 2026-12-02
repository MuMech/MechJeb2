#!/usr/bin/env bash
# guide.sh skill [reference]: this kodekit skill, or one of its references.
# guide.sh porting|layouts [heading regex]: a guide's headings, or the sections whose heading matches.
# Reads the working tree this script is in. MJ=<checkout> reads another; REF=<ref> reads that ref's committed files.
set -euo pipefail

what=${1:-}
arg=${2:-}

case "$what" in
    skill) file=.claude/skills/kodekit/${arg:+references/}${arg:-SKILL}.md ;;
    porting) file=MechJeb2.UI/PORTING.md ;;
    layouts) file=MechJeb2.UI/KodeKit/LAYOUTS.md ;;
    *) echo "usage: guide.sh skill [reference] | porting|layouts [heading regex]" >&2; exit 2 ;;
esac

repo=${MJ:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../../../.." && pwd)}
if [ -n "${REF:-}" ]; then
    # Git Bash would rewrite "origin/dev:.claude/..." as a Windows path list
    text=$(cd "$repo" && MSYS_NO_PATHCONV=1 git show "$REF:$file")
else
    text=$(cat "$repo/$file")
fi

if [ "$what" = skill ]; then
    printf '%s\n' "$text"
    exit
fi

if [ -z "$arg" ]; then
    awk '/^```/ { code = !code } !code && /^#/ { print NR ": " $0 }' <<<"$text"
    exit
fi

PATTERN="$arg" awk '
    BEGIN { pattern = ENVIRON["PATTERN"] }
    /^```/ { code = !code }
    !code && /^#+ / {
        depth = length($1)
        title = substr($0, depth + 2)
        if (shown && depth <= shown) shown = 0
        if (!shown && title ~ pattern) { shown = depth; found = 1 }
    }
    shown
    END { if (!found) { print "no heading matches: " pattern > "/dev/stderr"; exit 1 } }
' <<<"$text"
