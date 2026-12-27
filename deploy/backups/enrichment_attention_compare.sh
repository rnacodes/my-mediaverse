#!/bin/bash
# Compares two daily snapshots of the enrichment "Needs attention" list.
# Installed on the droplet as /usr/local/bin/enrichment_attention_compare.sh.
#
# Usage: enrichment_attention_compare.sh <older> <newer>
# Each argument is a date (YYYY-MM-DD, fetched from Spaces) or a path to a snapshot file.
#   enrichment_attention_compare.sh 2026-12-27 2026-12-28
#   enrichment_attention_compare.sh ./attention-2026-12-27.json ./attention-2026-12-28.json
#
# Prints the items that are new on the list, the items that left it, and the items whose
# outcome, reason or skip flag changed.
set -euo pipefail

SPACES_DIR="s3://mymediaverse-storage/archive/enrichment-attention"

if [[ $# -ne 2 ]]; then
  echo "Usage: $0 <older date or file> <newer date or file>" >&2
  exit 2
fi

WORK_DIR=$(mktemp -d /tmp/attention_compare.XXXXXX)
trap 'rm -rf "$WORK_DIR"' EXIT

resolve() {
  local arg="$1"
  if [[ -f "$arg" ]]; then
    echo "$arg"
  elif [[ "$arg" =~ ^[0-9]{4}-[0-9]{2}-[0-9]{2}$ ]]; then
    s3cmd get --no-progress --force "$SPACES_DIR/attention-${arg}.json" "$WORK_DIR/attention-${arg}.json" > /dev/null
    echo "$WORK_DIR/attention-${arg}.json"
  else
    echo "Not a snapshot file or a YYYY-MM-DD date: $arg" >&2
    exit 2
  fi
}

OLDER="$(resolve "$1")"
NEWER="$(resolve "$2")"

jq -rn --slurpfile older "$OLDER" --slurpfile newer "$NEWER" '
  def line: "  [\(.type)] \(.title) | \(.outcome // "no attempt") | \(.reason // "")\(if .skipEnrichment then " | skipped" else "" end)";
  def byId: map({key: .id, value: .}) | from_entries;

  ($older[0].items | byId) as $old
  | ($newer[0].items | byId) as $new
  | [$new[] | select($old[.id] == null)] as $added
  | [$old[] | select($new[.id] == null)] as $removed
  | [$new[] | . as $n | $old[$n.id] as $o
      | select($o != null and ($o.outcome != $n.outcome or $o.reason != $n.reason or $o.skipEnrichment != $n.skipEnrichment))
      | {was: $o, now: $n}] as $changed
  | "Older: \($older[0].day)  \($older[0].totalCount) items",
    "Newer: \($newer[0].day)  \($newer[0].totalCount) items",
    "",
    "New on the list (\($added | length)):",
    ($added | sort_by(.type, .title)[] | line),
    "",
    "No longer on the list (\($removed | length)):",
    ($removed | sort_by(.type, .title)[] | line),
    "",
    "Changed (\($changed | length)):",
    ($changed | sort_by(.now.type, .now.title)[] | (.now | line), "      was: \(.was.outcome // "no attempt") | \(.was.reason // "")\(if .was.skipEnrichment then " | skipped" else "" end)")
'
