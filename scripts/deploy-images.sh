#!/usr/bin/env bash
# Usage: deploy-images.sh <resource-group> <app-prefix> <acr-name> <tag>
# Updates every CourierTrack App Service to the given image tag and restarts it.
set -euo pipefail
RG="$1"; PREFIX="$2"; ACR="$3"; TAG="$4"
REG="$ACR.azurecr.io"

for svc in web gateway shipment tracking notification mcp; do
  echo "Deploying $PREFIX-$svc -> $REG/couriertrack-$svc:$TAG"
  az webapp config container set \
    --resource-group "$RG" \
    --name "$PREFIX-$svc" \
    --container-image-name "$REG/couriertrack-$svc:$TAG" \
    --container-registry-url "https://$REG" \
    --output none
  az webapp restart --resource-group "$RG" --name "$PREFIX-$svc" --output none
done
echo "Done."
