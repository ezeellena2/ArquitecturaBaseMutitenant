#!/usr/bin/env bash
# Mantiene main local igual a GitHub, sin tocar el trabajo sin commitear de ninguna sesión.
#   bash scripts/hooks/sincronizar-main.sh [carpeta del repo]
# Lo corren el hook post-commit (después de cada commit) y la tarea programada (cada 15 minutos), en el back y en el
# front. Ver scripts/hooks/README.md.
#
# - GitHub adelante y main local sin commits propios: adelanta main (`merge --ff-only`; git se niega si pisaría un
#   archivo sin commitear).
# - Los dos con commits propios: los mezcla con un commit de merge, solo si no hay conflictos y ninguno de los archivos
#   que trae GitHub tiene cambios sin commitear. Si no, no toca nada y lo deja escrito en el estado.
# - main local con commits propios: los sube.
# El resultado queda en .local/hooks/estado-main.txt, con el último CI de main en GitHub.
set -uo pipefail

repo=${1:-$(git rev-parse --show-toplevel)}
cd "$repo" || exit 1
mkdir -p .local/hooks
estado=.local/hooks/estado-main.txt
ahora() { date '+%Y-%m-%d %H:%M:%S'; }
anotar() { printf '%s %s\n' "$(ahora)" "$1" | tee -a .local/hooks/sincronizar.log > "$estado.tmp"; mv -f "$estado.tmp" "$estado"; }

[ "$(git symbolic-ref --quiet --short HEAD 2>/dev/null)" = main ] || { anotar "No está en main: no sincronizo."; exit 0; }

# Una sola corrida por repo: el hook y la tarea pueden coincidir. Un candado de más de 10 minutos quedó de una corrida
# que murió (Windows reiniciado) y se descarta.
candado=$(git rev-parse --git-dir)/sincronizar-main.lock
if ! mkdir "$candado" 2>/dev/null; then
    if [ -n "$(find "$candado" -maxdepth 0 -mmin +10 2>/dev/null)" ]; then
        rmdir "$candado" 2>/dev/null; mkdir "$candado" 2>/dev/null || exit 0
    else
        exit 0
    fi
fi
trap 'rmdir "$candado" 2>/dev/null' EXIT

git fetch --quiet origin main || { anotar "No pude traer GitHub (sin red?)."; exit 1; }
local_=$(git rev-parse main)
remoto=$(git rev-parse origin/main)
adelante=$(git rev-list --count origin/main..main)
atras=$(git rev-list --count main..origin/main)
nota=""

if [ "$atras" -gt 0 ] && [ "$adelante" -eq 0 ]; then
    if git merge --ff-only --quiet origin/main 2>/dev/null; then
        nota="Adelanté main $atras commits de GitHub."
    else
        nota="GitHub tiene $atras commits nuevos, pero pisarían archivos sin commitear: no adelanté main."
    fi
elif [ "$atras" -gt 0 ] && [ "$adelante" -gt 0 ]; then
    base=$(git merge-base main origin/main)
    mapfile -t traidos < <(git diff --name-only "$base" origin/main)
    sucios=()
    for archivo in "${traidos[@]}"; do
        [ -n "$(git status --porcelain -- "$archivo")" ] && sucios+=("$archivo")
    done
    if [ "${#sucios[@]}" -gt 0 ]; then
        nota="main y GitHub tienen commits propios y GitHub trae archivos con cambios sin commitear (${sucios[*]}): no mezclé."
    elif ! arbol=$(git merge-tree --write-tree main origin/main 2>/dev/null); then
        nota="main y GitHub tienen commits propios con conflictos: hay que mezclarlos a mano."
    else
        arbol=$(printf '%s' "$arbol" | head -n1)
        mezcla=$(git commit-tree "$arbol" -p "$local_" -p "$remoto" -m "Merge origin/main en main local")
        # update-ref recibe el main viejo: si otra sesión commiteó en el medio, falla y la próxima corrida reintenta.
        if git update-ref refs/heads/main "$mezcla" "$local_"; then
            # La carpeta pasa al main nuevo solo en los archivos que trajo GitHub, que no tenían cambios sin commitear.
            while IFS=$'\t' read -r tipo archivo; do
                if [ "$tipo" = D ]; then
                    git rm --quiet --cached -- "$archivo" 2>/dev/null; rm -f -- "$archivo"
                else
                    git checkout "$mezcla" -- "$archivo"
                fi
            done < <(git diff --no-renames --name-status "$local_" "$mezcla")
            nota="Mezclé $atras commits de GitHub con $adelante de main local."
            adelante=$((adelante + 1))
        else
            nota="Otra sesión commiteó mientras mezclaba: reintento en la próxima corrida."
        fi
    fi
fi

if [ "$(git rev-list --count origin/main..main)" -gt 0 ] && [ "$(git rev-list --count main..origin/main)" -eq 0 ]; then
    if git push --quiet origin main 2>/dev/null; then
        nota="${nota:+$nota }Subí $(git rev-list --count "$remoto"..main) commits a GitHub."
        git fetch --quiet origin main
    else
        nota="${nota:+$nota }No pude subir main a GitHub."
    fi
fi

ci=""
if command -v gh >/dev/null 2>&1; then
    ci=$(gh run list --branch main --workflow ci.yml --limit 1 --json headSha,status,conclusion \
        --jq '.[0] | "CI de main (\(.headSha[0:9])): \(.status) \(.conclusion // "")"' 2>/dev/null)
fi
anotar "${nota:-main al día con GitHub.}${ci:+ $ci}"
