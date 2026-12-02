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
elif [ -f "$repo/$file" ]; then
    text=$(cat "$repo/$file")
else
    echo "no such file: $repo/$file" >&2
    exit 1
fi

if [ "$what" = skill ]; then
    printf '%s\n' "$text"
    exit
fi

# Fences (``` or ~~~, indented or not) hide the # lines of code blocks.
FENCE='^[ \t]*(```|~~~)'

if [ -z "$arg" ]; then
    FENCE="$FENCE" awk '$0 ~ ENVIRON["FENCE"] { code = !code } !code && /^#+ / { print NR ": " $0 }' <<<"$text"
    exit
fi

# Prints each section whose heading matches: as plain text in any case (regex 0), else as a regular expression (regex 1).
sections() {
    PATTERN="$arg" REGEX="$1" FENCE="$FENCE" awk '
        BEGIN { pattern = ENVIRON["PATTERN"]; lower = tolower(pattern); regex = ENVIRON["REGEX"] == 1 }
        $0 ~ ENVIRON["FENCE"] { code = !code }
        !code && /^#+ / {
            depth = length($1)
            title = substr($0, depth + 2)
            if (shown && depth <= shown) shown = 0
            hit = regex ? title ~ pattern : index(tolower(title), lower) > 0
            if (!shown && hit) { shown = depth; found = 1 }
        }
        shown
        END { exit found ? 0 : 1 }
    ' <<<"$text"
}

sections 0 || sections 1 2>/dev/null || { echo "no heading matches: $arg" >&2; exit 1; }
