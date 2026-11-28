#!/usr/bin/env bash
# Prints the exact OAuth redirect/callback URLs to register with each provider.
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
require_env_file
base="$(env_get PUBLIC_HTTPS_BASE_URL)"
cat <<EOF
Register these URLs exactly (https, no trailing slash):

Google Cloud Console (one OAuth client covers Gmail and Google Drive)
  Authorized JavaScript origin : $base
  Authorized redirect URIs     : $base/api/v1/integrations/gmail/callback
                                 $base/api/v1/integrations/googledrive/callback
GitHub OAuth App
  Homepage URL                 : $base
  Authorization callback URL   : $base/api/v1/integrations/github/callback
Slack app (OAuth & Permissions -> Redirect URLs)
  $base/api/v1/integrations/slack/callback
Notion public integration (Redirect URIs)
  $base/api/v1/integrations/notion/callback

After the redirect, ToolMesh returns the browser to: $base/
EOF
