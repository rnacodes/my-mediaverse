#!/bin/bash
# Daily snapshot of the enrichment "Needs attention" list, saved to Spaces so one day can be
# compared with another. Installed on the droplet as /usr/local/bin/enrichment_attention_snapshot.sh
# and run by cron after the nightly enrichment routines.
#
# Usage: enrichment_attention_snapshot.sh              snapshot -> Spaces, then prune old files
#        enrichment_attention_snapshot.sh --local DIR  snapshot -> DIR only (no upload, no pruning)
#
# Writes archive/enrichment-attention/attention-<YYYY-MM-DD>.json (US Eastern date). A second
# run on the same day replaces that day's file. Files older than RETENTION_DAYS are deleted.
#
# The list is read through the API, so the file holds exactly what the admin page shows.
# The login comes from AUTH_FILE (chmod 600) with two lines:
#   PROD_AUTH_USERNAME=...
#   PROD_AUTH_PASSWORD=...
# Do NOT add `set -x`: it would echo the login and the token into the terminal.
set -euo pipefail

API_BASE="${MMV_API_BASE:-https://www.api.mymediaverseuniverse.com/api}"
AUTH_FILE="${MMV_AUTH_FILE:-/root/.mmv-prod-auth.env}"
SPACES_DIR="s3://mymediaverse-storage/archive/enrichment-attention"
RETENTION_DAYS=30
PAGE_SIZE=200
# The API sits behind a proxy that turns away default script user agents.
USER_AGENT="Mozilla/5.0 (X11; Linux x86_64) mmv-attention-snapshot"

LOCAL_DIR=""
if [[ "${1:-}" == "--local" ]]; then
  LOCAL_DIR="${2:-}"
  [[ -d "$LOCAL_DIR" ]] || { echo "Usage: $0 [--local <existing directory>]" >&2; exit 2; }
elif [[ $# -gt 0 ]]; then
  echo "Usage: $0 [--local <existing directory>]" >&2
  exit 2
fi

[[ -r "$AUTH_FILE" ]] || { echo "Login file $AUTH_FILE not found" >&2; exit 1; }
set -a
# shellcheck disable=SC1090
. "$AUTH_FILE"
set +a

WORK_DIR=$(mktemp -d /tmp/attention_snapshot.XXXXXX)
chmod 700 "$WORK_DIR"
trap 'rm -rf "$WORK_DIR"' EXIT

DAY="$(TZ=America/New_York date +%Y-%m-%d)"
NAME="attention-${DAY}.json"

TOKEN="$(jq -n --arg u "$PROD_AUTH_USERNAME" --arg p "$PROD_AUTH_PASSWORD" '{username: $u, password: $p}' \
  | curl -sS --fail -A "$USER_AGENT" -H 'Content-Type: application/json' -d @- "$API_BASE/auth/login" \
  | jq -r '.token // .accessToken // empty')"
[[ -n "$TOKEN" ]] || { echo "Login failed" >&2; exit 1; }

page=1
while :; do
  curl -sS --fail -A "$USER_AGENT" -H "Authorization: Bearer $TOKEN" \
    "$API_BASE/admin/enrichment/attention?page=${page}&pageSize=${PAGE_SIZE}" \
    -o "$WORK_DIR/page-${page}.json"
  total="$(jq -r '.totalCount' "$WORK_DIR/page-${page}.json")"
  (( page * PAGE_SIZE >= total )) && break
  page=$((page + 1))
done

# One file: when it was taken, the counts by type and reason, and every item.
jq -s --arg takenAt "$(date -u +%Y-%m-%dT%H:%M:%SZ)" --arg day "$DAY" '{
    day: $day,
    takenAt: $takenAt,
    totalCount: .[0].totalCount,
    types: .[0].types,
    reasons: .[0].reasons,
    items: (map(.items) | add)
  }' "$WORK_DIR"/page-*.json > "$WORK_DIR/$NAME"

saved="$(jq '.items | length' "$WORK_DIR/$NAME")"
if [[ "$saved" != "$total" ]]; then
  echo "Expected $total items but read $saved; nothing saved" >&2
  exit 1
fi

if [[ -n "$LOCAL_DIR" ]]; then
  cp "$WORK_DIR/$NAME" "$LOCAL_DIR/$NAME"
  echo "OK  $NAME  $saved items  ->  $LOCAL_DIR/$NAME"
  exit 0
fi

s3cmd put --no-progress "$WORK_DIR/$NAME" "$SPACES_DIR/$NAME" > /dev/null
echo "OK  $NAME  $saved items  ->  $SPACES_DIR/$NAME"

cutoff="$(TZ=America/New_York date -d "-${RETENTION_DAYS} days" +%Y-%m-%d)"
s3cmd ls "$SPACES_DIR/" | awk '{print $NF}' | while read -r object; do
  file_day="$(basename "$object" | sed -n 's/^attention-\([0-9]\{4\}-[0-9]\{2\}-[0-9]\{2\}\)\.json$/\1/p')"
  if [[ -n "$file_day" && "$file_day" < "$cutoff" ]]; then
    s3cmd del "$object" > /dev/null
    echo "Pruned $(basename "$object")"
  fi
done
