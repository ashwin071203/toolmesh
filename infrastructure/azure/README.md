# Azure deployment

> **Legacy configuration, not the current deployment target.** The Azure
> deployment workflow has been removed. The current free-tier demo uses Render
> and Cloudflare Pages; see the root [README](../../README.md). Applying this
> configuration provisions paid Azure resources and can incur ongoing charges.

This OpenTofu configuration provisions an Azure Container Apps deployment with
PostgreSQL Flexible Server (private VNet access and pgvector), Premium Azure Cache
for Redis over Private Link, private Azure Blob Storage, Azure Key Vault, ACR,
Application Insights, Log Analytics, a private CPU text-embeddings service,
and an HTTPS frontend/API plus worker and manual migration job. API, worker,
migration, and frontend use separate user-assigned identities; application
secrets are read from Key Vault and container images are pulled from ACR without
registry passwords. RAG answers and agent planning require a separately hosted,
reachable Ollama-compatible chat endpoint.

The repository does not contain Azure credentials or a pre-provisioned Azure
subscription. No Azure resource has been deployed or live-validated by this
configuration alone. Review regional service availability, quotas, recovery
objectives, and estimated costs before applying. Premium Redis and a private
Container Apps network have ongoing costs.

## One-time prerequisites

1. Create an Azure subscription and choose a supported region. The default
   `eastus2` region must support PostgreSQL Flexible Server private networking,
   Container Apps VNet integration, Premium Redis Private Link, and the selected
   availability zones.
2. Bootstrap an Azure Storage account/container for the OpenTofu state in a
   separate resource group. Enable blob versioning and soft delete, disable
   public blob access, and grant the deployment identity `Storage Blob Data
   Contributor` on the state container. State includes generated database and
   application secrets; protect it like production secrets.
3. Configure an Entra application/service principal with a federated GitHub
   Actions OIDC credential for the repository and the `staging` and `production`
   GitHub environments. Grant only the deployment roles required at the target
   subscription/resource-group scope: resource management, role assignment, and
   Key Vault secret creation. The workflow never uses a client secret.
4. Add these GitHub environment **secrets** for each target environment:
   `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, and `AZURE_SUBSCRIPTION_ID`.
   Add these environment **variables**: `TF_STATE_RESOURCE_GROUP`,
   `TF_STATE_STORAGE_ACCOUNT`, `TF_STATE_CONTAINER`, and
   `KNOWLEDGE_CHAT_ENDPOINT` (an Ollama-compatible endpoint reachable from the
   Container Apps environment). Optionally set `KNOWLEDGE_CHAT_MODEL` (defaults
   to `llama3.2`) and `INTEGRATION_SECRET_URIS_JSON` to a JSON object of supported
   configuration setting names mapped to versionless secret URIs in this
   deployment's Key Vault.
5. Set GitHub environment protection/approval rules for production.

The deployment identity needs sufficient permissions to create role assignments
for Container Apps identities, grant itself `AcrPush`, and create Key Vault
secrets. OpenTofu assigns `AcrPush` on the deployment registry and
`Key Vault Secrets Officer` on the vault. Restrict the identity's scope and add
Azure Policy/approval controls appropriate to the subscription. The first apply
may need a retry if Azure role assignments have not propagated to ACR or Key
Vault yet.

## Deploy

The Azure deployment workflow first calls the full CI reusable workflow; backend
and frontend tests, OpenTofu checks, container builds, and image scans must pass
for the selected commit. From the GitHub Actions **Azure deployment** workflow,
select `staging` or `production` and run `workflow_dispatch`. The workflow
initializes remote state, applies infrastructure, builds and pushes immutable
images, starts the manual
migration job, waits for migration success, rolls out API/worker/frontend images,
and checks API readiness. Application revisions are updated by the workflow;
OpenTofu deliberately ignores image drift so a subsequent infrastructure apply
does not replace the release with its bootstrap image.

For local `tofu plan`/`tofu apply`, run from this directory after configuring Azure
OIDC/CLI credentials and remote state. Copy `terraform.tfvars.example` to a local
`.tfvars` file if you need non-default values; local `*.tfvars` and state files
are ignored. Do not use a local state file for a shared production deployment.

The deployment action provisions the storage backend's database and application
secrets. To connect external OAuth providers, create the provider credentials as
Key Vault secrets and pass their **versionless secret IDs** in the
`integration_secret_uris` variable, keyed by application setting name, for
example:

```hcl
integration_secret_uris = {
  "Integrations__GitHub__ClientId"     = "https://<vault>.vault.azure.net/secrets/github-client-id"
  "Integrations__GitHub__ClientSecret" = "https://<vault>.vault.azure.net/secrets/github-client-secret"
  "Integrations__Google__ClientId"     = "https://<vault>.vault.azure.net/secrets/google-client-id"
  "Integrations__Google__ClientSecret" = "https://<vault>.vault.azure.net/secrets/google-client-secret"
  "Integrations__Slack__ClientId"      = "https://<vault>.vault.azure.net/secrets/slack-client-id"
  "Integrations__Slack__ClientSecret"  = "https://<vault>.vault.azure.net/secrets/slack-client-secret"
  "Integrations__Notion__ClientId"     = "https://<vault>.vault.azure.net/secrets/notion-client-id"
  "Integrations__Notion__ClientSecret" = "https://<vault>.vault.azure.net/secrets/notion-client-secret"
}
```

The values above are examples, not real provider credentials. Keep secret values
in this deployment's Key Vault; the map contains secret URIs only. The optional
GitHub environment variable `INTEGRATION_SECRET_URIS_JSON` can preserve these
references during workflow applies. Register the callback URIs emitted by the
API configuration with each provider; Google Gmail and Drive use distinct
redirect URIs. Provider consent, scopes, account verification, and real syncs
still require external provider accounts and credentials.

## Operations, recovery, and network

- Migrations run as a single manual Container Apps Job with no automatic retry.
  The release workflow waits for success before updating application images. A
  failed migration blocks rollout; inspect its execution logs and resolve the
  database issue before starting it again. Take a database backup before schema
  changes in production.
- The PostgreSQL flexible server retains 14 days of backups; blob versioning and
  soft delete retain 14 days. Configure and test point-in-time database restore,
  storage recovery, and a cross-region recovery plan against actual RPO/RTO
  requirements before production use.
- PostgreSQL, Redis, Key Vault, and Blob Storage have private endpoints or private
  VNet access. The Container Apps environment has VNet integration and public
  HTTPS ingress for the API and frontend. The ACR endpoint is public but registry
  admin credentials are disabled; image pulls use managed identities. Key Vault
  remains publicly reachable with RBAC because GitHub-hosted deployment runners
  need access; use a private/self-hosted runner and private-only Key Vault access
  for a stricter production network boundary.
- Application Insights receives OpenTelemetry metrics and traces; Container Apps
  logs go to the Log Analytics workspace. URL query attributes are removed from
  exported spans. Set workspace retention and alert rules to organizational
  requirements; this baseline does not claim alert coverage or a tested
  production dashboard.
- Container Apps currently run one or more replicas and rely on platform
  revision history for rollback. To roll back, reapply a previously verified
  image tag to each affected app and re-run readiness checks. Database rollback
  is not automatic: use forward-compatible migrations and restore from backup
  only under an approved recovery procedure.
- Changing the prefix, environment, or generated suffix changes globally unique
  resources and can cause replacement or data loss. Review `tofu plan` carefully;
  never approve destructive storage, database, or Key Vault replacement without
  an explicit backup and recovery plan.

## Validation

CI formats and validates the OpenTofu configuration without cloud credentials,
then builds/tests the existing application and scans container images for high
and critical vulnerabilities. Azure `apply`, migration execution, provider OAuth,
private networking, failover, backup restore, and rollback must be exercised in
the target subscription before claiming deployment acceptance.
