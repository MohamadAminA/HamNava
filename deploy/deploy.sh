#!/usr/bin/env bash
set -Eeuo pipefail

DEPLOY_DIR="${DEPLOY_DIR:-/opt/hamnavamusic}"
COMPOSE_FILE="$DEPLOY_DIR/docker-compose.prod.yml"
ENV_FILE="$DEPLOY_DIR/.env"
APPSETTINGS_FILE="$DEPLOY_DIR/appsettings.Production.json"
FFMPEG_BIN="$DEPLOY_DIR/tools/ffmpeg"
IMAGE_ARCHIVE="${1:-$DEPLOY_DIR/incoming/hamnavamusic-image.tar.gz}"
APP_PORT="${APP_PORT:-5001}"
CONTAINER_NAME="hamnava-app"
LOCK_FILE="$DEPLOY_DIR/.deploy.lock"
LAST_HEALTHY_FILE="$DEPLOY_DIR/.last_healthy_image"

if [ ! -f "$ENV_FILE" ]; then
  echo "ERROR: Missing secrets file $ENV_FILE"
  exit 1
fi

if [ ! -f "$APPSETTINGS_FILE" ]; then
  echo "ERROR: Missing production appsettings file $APPSETTINGS_FILE"
  exit 1
fi

if [ ! -x "$FFMPEG_BIN" ]; then
  echo "ERROR: Missing executable ffmpeg binary $FFMPEG_BIN"
  exit 1
fi

if [ ! -f "$IMAGE_ARCHIVE" ]; then
  echo "ERROR: Missing image archive $IMAGE_ARCHIVE"
  exit 1
fi

exec 9>"$LOCK_FILE"
if ! flock -n 9; then
  echo "Another deployment is in progress, waiting for lock..."
  flock 9
fi

cd "$DEPLOY_DIR"

# Resolve the last known-healthy image ID before making any changes.
ROLLBACK_IMAGE=""
if [ -f "$LAST_HEALTHY_FILE" ]; then
  CANDIDATE_ID="$(cat "$LAST_HEALTHY_FILE" | tr -d '[:space:]')"
  if [ -n "$CANDIDATE_ID" ] && docker image inspect "$CANDIDATE_ID" >/dev/null 2>&1; then
    ROLLBACK_IMAGE="$CANDIDATE_ID"
  fi
fi

if [ -z "$ROLLBACK_IMAGE" ] && docker inspect "$CONTAINER_NAME" >/dev/null 2>&1; then
  RUNNING_HEALTH="$(docker inspect -f '{{if .State.Health}}{{.State.Health.Status}}{{else}}{{.State.Status}}{{end}}' "$CONTAINER_NAME" 2>/dev/null || true)"
  if [ "$RUNNING_HEALTH" = "healthy" ] || [ "$RUNNING_HEALTH" = "running" ]; then
    ROLLBACK_IMAGE="$(docker inspect -f '{{.Image}}' "$CONTAINER_NAME" 2>/dev/null || true)"
  fi
fi

if [ -n "$ROLLBACK_IMAGE" ]; then
  docker tag "$ROLLBACK_IMAGE" hamnavamusic:previous
  echo "Protected last healthy image for rollback: $ROLLBACK_IMAGE"
fi

rollback() {
  local exit_code=$?
  if [ "$exit_code" -eq 0 ]; then
    return
  fi

  trap - ERR
  echo ""
  echo "=========================================="
  echo "DEPLOYMENT FAILED (exit=$exit_code)!"
  echo "Recent logs from failed container:"
  docker logs "$CONTAINER_NAME" --tail 80 2>&1 || true
  echo "Starting automatic rollback..."
  echo "=========================================="

  if [ -n "$ROLLBACK_IMAGE" ] && docker image inspect "$ROLLBACK_IMAGE" >/dev/null 2>&1; then
    docker tag "$ROLLBACK_IMAGE" hamnavamusic:current
    APP_IMAGE_TAG=current docker compose -f "$COMPOSE_FILE" --env-file "$ENV_FILE" up -d --no-deps --force-recreate app

    for i in $(seq 1 30); do
      if curl -fsS "http://127.0.0.1:${APP_PORT}/health" -o /dev/null 2>/dev/null; then
        echo "SUCCESS: Previous working version ($ROLLBACK_IMAGE) restored and healthy!"
        exit "$exit_code"
      fi
      sleep 2
    done

    echo "CRITICAL: Rollback container started but did not pass /health within 60s."
    docker logs "$CONTAINER_NAME" --tail 80 2>&1 || true
  else
    echo "CRITICAL: No previous healthy image available to roll back to."
    docker stop "$CONTAINER_NAME" >/dev/null 2>&1 || true
  fi

  exit "$exit_code"
}

trap rollback ERR

echo "Ensuring backing services (postgres, seq) are up..."
docker compose -f "$COMPOSE_FILE" --env-file "$ENV_FILE" up -d postgres seq

echo "Loading new Docker image from $IMAGE_ARCHIVE..."
LOAD_OUTPUT="$(gzip -dc "$IMAGE_ARCHIVE" | docker load)"
echo "$LOAD_OUTPUT"

LOADED_REF="$(echo "$LOAD_OUTPUT" | sed -n 's/^Loaded image: //p' | tail -n 1)"
if [ -z "$LOADED_REF" ]; then
  LOADED_REF="$(echo "$LOAD_OUTPUT" | sed -n 's/^Loaded image ID: //p' | tail -n 1)"
fi

if [ -z "$LOADED_REF" ]; then
  echo "ERROR: Could not parse loaded Docker image reference."
  false
fi

NEW_IMAGE_ID="$(docker image inspect -f '{{.Id}}' "$LOADED_REF")"
docker tag "$NEW_IMAGE_ID" hamnavamusic:current

echo "Starting updated HamNavaMusic container ($NEW_IMAGE_ID)..."
APP_IMAGE_TAG=current docker compose -f "$COMPOSE_FILE" --env-file "$ENV_FILE" up -d --no-deps --force-recreate app

echo "Waiting for /health on http://127.0.0.1:${APP_PORT}/health ..."
HEALTHY=false
for i in $(seq 1 30); do
  if curl -fsS "http://127.0.0.1:${APP_PORT}/health" -o /dev/null 2>/dev/null; then
    STATUS="$(docker inspect -f '{{.State.Status}}' "$CONTAINER_NAME" 2>/dev/null || true)"
    if [ "$STATUS" = "running" ]; then
      HEALTHY=true
      break
    fi
  fi
  sleep 2
done

if [ "$HEALTHY" != true ]; then
  echo "ERROR: New container failed /health check within 60 seconds."
  false
fi

trap - ERR

printf '%s\n' "$NEW_IMAGE_ID" > "$LAST_HEALTHY_FILE"
rm -f "$IMAGE_ARCHIVE"
docker image prune -f >/dev/null 2>&1 || true

echo "=========================================="
echo "DEPLOYMENT SUCCESSFUL!"
docker ps --filter "name=hamnava-" --format "table {{.Names}}\t{{.Image}}\t{{.Status}}\t{{.Ports}}"
echo "=========================================="
