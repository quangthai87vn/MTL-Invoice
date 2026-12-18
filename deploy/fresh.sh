# Source only before initializing a *new* P1 project. Never reuse existing volumes.
project_config=$(docker compose config)
project=$(printf '%s\n' "$project_config" | sed -n 's/^name: //p')
unset project_config
case "$project" in ''|*[!a-z0-9_-]*) echo 'Cannot identify Compose project.' >&2; exit 1;; esac
existing=$(docker volume ls -q --filter "label=com.docker.compose.project=$project")
[ -z "$existing" ] || { echo 'Use a fresh project name or recover the original database secrets.' >&2; exit 1; }
