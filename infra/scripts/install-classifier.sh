#!/bin/sh
set -eu

image="${1:?Pass the full ARM64 classifier image reference}"
container_name='schwartz-classifier'

az login --identity --allow-no-subscriptions
az acr login --name crcommonunderstandingdevbb19
docker pull "$image"

existing_container=$(docker ps -aq --filter "name=^/${container_name}$")
if [ -n "$existing_container" ]; then
  docker stop "$container_name"
  docker rm "$container_name"
fi

docker run --detach \
  --name "$container_name" \
  --restart unless-stopped \
  --publish 8080:8080 \
  "$image"
