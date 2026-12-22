# Sourced by every rig script before it touches a display: rig_guard ":N" (or "N") exits the script unless N is 10 or
# higher and is not this session's own display (rig rule, AGENTS.md "Running the game"; same check as goldbox's and
# grimoire's rig scripts). Every command is checked, stop too: a stop on :0 would kill the user's own programs.
rig_guard() {
  local n=${1#:}
  n=${n%%.*}
  [[ $n =~ ^[0-9]+$ ]] || { echo "display '$1' refused: expected :N" >&2; exit 1; }
  (( n >= 10 )) || { echo "display :$n refused: rigs use :10 and up, never the user's desktop" >&2; exit 1; }
  if [[ ${DISPLAY:-} ]]; then
    local own=${DISPLAY#*:}
    own=${own%%.*}
    [[ $n == "$own" ]] && { echo "display :$n is this session's own display: refused" >&2; exit 1; }
  fi
  return 0
}
