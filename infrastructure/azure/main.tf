locals {
  name                 = "${var.prefix}-${var.environment}"
  resource_group_name  = "${local.name}-rg"
  postgres_server_name = substr(replace("${local.name}-${random_string.suffix.result}", "-", ""), 0, 63)
  key_vault_name       = "${substr(var.prefix, 0, 4)}-${substr(var.environment, 0, 10)}-${random_string.suffix.result}"
  storage_account_name = substr(replace("${var.prefix}${var.environment}${random_string.suffix.result}", "-", ""), 0, 24)
  acr_name             = substr(replace("${var.prefix}${var.environment}${random_string.suffix.result}", "-", ""), 0, 50)
  vnet_name            = "${local.name}-vnet"
  aca_subnet_cidr      = "10.42.0.0/23"
  postgres_subnet_cidr = "10.42.2.0/28"
  private_link_cidr    = "10.42.3.0/24"
  app_identities       = toset(["api", "worker", "migrate", "frontend"])
  integration_secret_names = {
    for setting in keys(var.integration_secret_uris) :
    setting => "integration-${substr(sha256(setting), 0, 12)}"
  }
}

resource "random_string" "suffix" {
  length  = 5
  special = false
  upper   = false
}

resource "random_password" "postgres" {
  length           = 40
  special          = false
  override_special = ""
}

resource "random_password" "jwt_signing_key" {
  length  = 48
  special = false
  upper   = true
  lower   = true
  numeric = true
}

resource "random_bytes" "integration_encryption_key" {
  length = 32
}

resource "azurerm_resource_group" "main" {
  name     = local.resource_group_name
  location = var.location
}

resource "azurerm_log_analytics_workspace" "main" {
  name                = "${local.name}-logs"
  location            = azurerm_resource_group.main.location
  resource_group_name = azurerm_resource_group.main.name
  sku                 = "PerGB2018"
  retention_in_days   = 30
}

resource "azurerm_application_insights" "main" {
  name                = "${local.name}-insights"
  location            = azurerm_resource_group.main.location
  resource_group_name = azurerm_resource_group.main.name
  application_type    = "web"
  workspace_id        = azurerm_log_analytics_workspace.main.id
}

resource "azurerm_virtual_network" "main" {
  name                = local.vnet_name
  location            = azurerm_resource_group.main.location
  resource_group_name = azurerm_resource_group.main.name
  address_space       = ["10.42.0.0/16"]
}

resource "azurerm_subnet" "container_apps" {
  name                 = "container-apps"
  resource_group_name  = azurerm_resource_group.main.name
  virtual_network_name = azurerm_virtual_network.main.name
  address_prefixes     = [local.aca_subnet_cidr]
  delegation {
	name = "container-apps-delegation"
	service_delegation {
	  name    = "Microsoft.App/environments"
	  actions = ["Microsoft.Network/virtualNetworks/subnets/join/action"]
	}
  }
}

resource "azurerm_subnet" "postgres" {
  name                 = "postgres"
  resource_group_name  = azurerm_resource_group.main.name
  virtual_network_name = azurerm_virtual_network.main.name
  address_prefixes     = [local.postgres_subnet_cidr]
  delegation {
	name = "postgres-delegation"
	service_delegation {
	  name    = "Microsoft.DBforPostgreSQL/flexibleServers"
	  actions = ["Microsoft.Network/virtualNetworks/subnets/join/action"]
	}
  }
}

resource "azurerm_subnet" "private_endpoints" {
  name                              = "private-endpoints"
  resource_group_name               = azurerm_resource_group.main.name
  virtual_network_name              = azurerm_virtual_network.main.name
  address_prefixes                  = [local.private_link_cidr]
  private_endpoint_network_policies = "Disabled"
}

resource "azurerm_private_dns_zone" "postgres" {
  name                = "${local.name}.postgres.database.azure.com"
  resource_group_name = azurerm_resource_group.main.name
}

resource "azurerm_private_dns_zone_virtual_network_link" "postgres" {
  name                  = "${local.name}-postgres-link"
  resource_group_name   = azurerm_resource_group.main.name
  private_dns_zone_name = azurerm_private_dns_zone.postgres.name
  virtual_network_id    = azurerm_virtual_network.main.id
}

resource "azurerm_postgresql_flexible_server" "main" {
  name                          = local.postgres_server_name
  resource_group_name           = azurerm_resource_group.main.name
  location                      = azurerm_resource_group.main.location
  version                       = "16"
  delegated_subnet_id           = azurerm_subnet.postgres.id
  private_dns_zone_id           = azurerm_private_dns_zone.postgres.id
  administrator_login           = "toolmeshadmin"
  administrator_password        = random_password.postgres.result
  sku_name                      = var.postgres_sku_name
  storage_mb                    = var.postgres_storage_mb
  backup_retention_days         = 14
  geo_redundant_backup_enabled  = false
  public_network_access_enabled = false
  auto_grow_enabled             = true
  zone                          = "1"
  depends_on                    = [azurerm_private_dns_zone_virtual_network_link.postgres]
}

resource "azurerm_postgresql_flexible_server_configuration" "extensions" {
  name      = "azure.extensions"
  server_id = azurerm_postgresql_flexible_server.main.id
  value     = "VECTOR"
}

resource "azurerm_postgresql_flexible_server_database" "main" {
  name      = "toolmesh"
  server_id = azurerm_postgresql_flexible_server.main.id
  charset   = "UTF8"
  collation = "en_US.utf8"
  depends_on = [azurerm_postgresql_flexible_server_configuration.extensions]
}

resource "azurerm_redis_cache" "main" {
  name                          = "${local.name}-${random_string.suffix.result}-redis"
  location                      = azurerm_resource_group.main.location
  resource_group_name           = azurerm_resource_group.main.name
  capacity                      = 1
  family                        = "P"
  sku_name                      = var.redis_sku_name
  non_ssl_port_enabled          = false
  minimum_tls_version           = "1.2"
  public_network_access_enabled = false
  shard_count                   = 1
  redis_configuration {
	maxmemory_policy = "noeviction"
  }
}

resource "azurerm_storage_account" "documents" {
  name                            = local.storage_account_name
  resource_group_name             = azurerm_resource_group.main.name
  location                        = azurerm_resource_group.main.location
  account_tier                    = "Standard"
  account_replication_type        = "ZRS"
  account_kind                    = "StorageV2"
  min_tls_version                 = "TLS1_2"
  https_traffic_only_enabled      = true
  allow_nested_items_to_be_public = false
  shared_access_key_enabled       = false
  public_network_access_enabled   = false
  network_rules {
	default_action = "Deny"
	bypass         = ["AzureServices"]
  }
  blob_properties {
	versioning_enabled = true
	delete_retention_policy {
	  days = 14
	}
	container_delete_retention_policy {
	  days = 14
	}
  }
}

resource "azurerm_storage_container" "documents" {
  name                  = "toolmesh-documents"
  storage_account_id    = azurerm_storage_account.documents.id
  container_access_type = "private"
}

resource "azurerm_private_dns_zone" "blob" {
  name                = "privatelink.blob.core.windows.net"
  resource_group_name = azurerm_resource_group.main.name
}

resource "azurerm_private_dns_zone_virtual_network_link" "blob" {
  name                  = "${local.name}-blob-link"
  resource_group_name   = azurerm_resource_group.main.name
  private_dns_zone_name = azurerm_private_dns_zone.blob.name
  virtual_network_id    = azurerm_virtual_network.main.id
}

resource "azurerm_private_endpoint" "blob" {
  name                = "${local.name}-blob-pe"
  location            = azurerm_resource_group.main.location
  resource_group_name = azurerm_resource_group.main.name
  subnet_id           = azurerm_subnet.private_endpoints.id
  private_service_connection {
	name                           = "${local.name}-blob-connection"
	private_connection_resource_id = azurerm_storage_account.documents.id
	subresource_names              = ["blob"]
	is_manual_connection           = false
  }
  private_dns_zone_group {
	name                 = "blob-zone-group"
	private_dns_zone_ids = [azurerm_private_dns_zone.blob.id]
  }
}

resource "azurerm_private_dns_zone" "redis" {
  name                = "privatelink.redis.cache.windows.net"
  resource_group_name = azurerm_resource_group.main.name
}

resource "azurerm_private_dns_zone_virtual_network_link" "redis" {
  name                  = "${local.name}-redis-link"
  resource_group_name   = azurerm_resource_group.main.name
  private_dns_zone_name = azurerm_private_dns_zone.redis.name
  virtual_network_id    = azurerm_virtual_network.main.id
}

resource "azurerm_private_endpoint" "redis" {
  name                = "${local.name}-redis-pe"
  location            = azurerm_resource_group.main.location
  resource_group_name = azurerm_resource_group.main.name
  subnet_id           = azurerm_subnet.private_endpoints.id
  private_service_connection {
	name                           = "${local.name}-redis-connection"
	private_connection_resource_id = azurerm_redis_cache.main.id
	subresource_names              = ["redisCache"]
	is_manual_connection           = false
  }
  private_dns_zone_group {
	name                 = "redis-zone-group"
	private_dns_zone_ids = [azurerm_private_dns_zone.redis.id]
  }
}

resource "azurerm_container_registry" "main" {
  name                          = local.acr_name
  resource_group_name           = azurerm_resource_group.main.name
  location                      = azurerm_resource_group.main.location
  sku                           = "Basic"
  admin_enabled                 = false
  public_network_access_enabled = true
}

resource "azurerm_key_vault" "main" {
  name                          = local.key_vault_name
  location                      = azurerm_resource_group.main.location
  resource_group_name           = azurerm_resource_group.main.name
  tenant_id                     = data.azurerm_client_config.current.tenant_id
  sku_name                      = "standard"
  enable_rbac_authorization     = true
  soft_delete_retention_days    = 30
  purge_protection_enabled      = var.key_vault_purge_protection
  public_network_access_enabled = true
}

data "azurerm_client_config" "current" {}

resource "azurerm_key_vault_secret" "postgres_connection" {
  name         = "postgres-connection"
  key_vault_id = azurerm_key_vault.main.id
  value        = "Host=${azurerm_postgresql_flexible_server.main.fqdn};Port=5432;Database=${azurerm_postgresql_flexible_server_database.main.name};Username=${azurerm_postgresql_flexible_server.main.administrator_login};Password=${random_password.postgres.result};SSL Mode=Require;Trust Server Certificate=false;Timeout=15;Command Timeout=30;Keepalive=30"
  depends_on   = [azurerm_role_assignment.deployment_key_vault_secrets_officer]
}

resource "azurerm_key_vault_secret" "redis_connection" {
  name         = "redis-connection"
  key_vault_id = azurerm_key_vault.main.id
  value        = "${azurerm_redis_cache.main.hostname}:6380,password=${azurerm_redis_cache.main.primary_access_key},ssl=True,abortConnect=False"
  depends_on   = [azurerm_role_assignment.deployment_key_vault_secrets_officer]
}

resource "azurerm_key_vault_secret" "jwt_signing_key" {
  name         = "jwt-signing-key"
  key_vault_id = azurerm_key_vault.main.id
  value        = random_password.jwt_signing_key.result
  depends_on   = [azurerm_role_assignment.deployment_key_vault_secrets_officer]
}

resource "azurerm_key_vault_secret" "integration_encryption_key" {
  name         = "integration-encryption-key"
  key_vault_id = azurerm_key_vault.main.id
  value        = random_bytes.integration_encryption_key.base64
  depends_on   = [azurerm_role_assignment.deployment_key_vault_secrets_officer]
}

resource "azurerm_private_dns_zone" "key_vault" {
  name                = "privatelink.vaultcore.azure.net"
  resource_group_name = azurerm_resource_group.main.name
}

resource "azurerm_private_dns_zone_virtual_network_link" "key_vault" {
  name                  = "${local.name}-keyvault-link"
  resource_group_name   = azurerm_resource_group.main.name
  private_dns_zone_name = azurerm_private_dns_zone.key_vault.name
  virtual_network_id    = azurerm_virtual_network.main.id
}

resource "azurerm_private_endpoint" "key_vault" {
  name                = "${local.name}-keyvault-pe"
  location            = azurerm_resource_group.main.location
  resource_group_name = azurerm_resource_group.main.name
  subnet_id           = azurerm_subnet.private_endpoints.id
  private_service_connection {
	name                           = "${local.name}-keyvault-connection"
	private_connection_resource_id = azurerm_key_vault.main.id
	subresource_names              = ["vault"]
	is_manual_connection           = false
  }
  private_dns_zone_group {
	name                 = "keyvault-zone-group"
	private_dns_zone_ids = [azurerm_private_dns_zone.key_vault.id]
  }
}

resource "azurerm_user_assigned_identity" "app" {
  for_each            = local.app_identities
  name                = "${local.name}-${each.key}-identity"
  location            = azurerm_resource_group.main.location
  resource_group_name = azurerm_resource_group.main.name
}

resource "azurerm_role_assignment" "app_key_vault_secrets_user" {
  for_each             = azurerm_user_assigned_identity.app
  scope                = azurerm_key_vault.main.id
  role_definition_name = "Key Vault Secrets User"
  principal_id         = each.value.principal_id
  principal_type       = "ServicePrincipal"
}

resource "azurerm_role_assignment" "app_acr_pull" {
  for_each             = azurerm_user_assigned_identity.app
  scope                = azurerm_container_registry.main.id
  role_definition_name = "AcrPull"
  principal_id         = each.value.principal_id
  principal_type       = "ServicePrincipal"
}

resource "azurerm_role_assignment" "api_blob_contributor" {
  scope                = azurerm_storage_account.documents.id
  role_definition_name = "Storage Blob Data Contributor"
  principal_id         = azurerm_user_assigned_identity.app["api"].principal_id
  principal_type       = "ServicePrincipal"
}

resource "azurerm_role_assignment" "worker_blob_contributor" {
  scope                = azurerm_storage_account.documents.id
  role_definition_name = "Storage Blob Data Contributor"
  principal_id         = azurerm_user_assigned_identity.app["worker"].principal_id
  principal_type       = "ServicePrincipal"
}

resource "azurerm_role_assignment" "deployment_key_vault_secrets_officer" {
  scope                = azurerm_key_vault.main.id
  role_definition_name = "Key Vault Secrets Officer"
  principal_id         = data.azurerm_client_config.current.object_id
  principal_type       = "ServicePrincipal"
}

resource "azurerm_role_assignment" "deployment_acr_push" {
  scope                = azurerm_container_registry.main.id
  role_definition_name = "AcrPush"
  principal_id         = data.azurerm_client_config.current.object_id
  principal_type       = "ServicePrincipal"
}

resource "azurerm_container_app_environment" "main" {
  name                           = "${local.name}-aca"
  location                       = azurerm_resource_group.main.location
  resource_group_name            = azurerm_resource_group.main.name
  log_analytics_workspace_id     = azurerm_log_analytics_workspace.main.id
  infrastructure_subnet_id       = azurerm_subnet.container_apps.id
  internal_load_balancer_enabled = false
  zone_redundancy_enabled        = false
}

resource "azurerm_container_app" "embeddings" {
  name                         = "${local.name}-embeddings"
  container_app_environment_id = azurerm_container_app_environment.main.id
  resource_group_name          = azurerm_resource_group.main.name
  revision_mode                = "Single"
  template {
    min_replicas = 1
    max_replicas = 3
    container {
      name    = "embeddings"
      image   = "ghcr.io/huggingface/text-embeddings-inference:cpu-1.8"
      cpu     = 1
      memory  = "2Gi"
      command = ["--model-id", var.knowledge_embeddings_model]
    }
  }
  ingress {
    external_enabled = false
    target_port      = 80
    transport        = "auto"
    traffic_weight {
      percentage      = 100
      latest_revision = true
    }
  }
}

resource "azurerm_container_app" "api" {
  name                         = "${local.name}-api"
  container_app_environment_id = azurerm_container_app_environment.main.id
  resource_group_name          = azurerm_resource_group.main.name
  revision_mode                = "Single"
  identity {
	type         = "UserAssigned"
	identity_ids = [azurerm_user_assigned_identity.app["api"].id]
  }
  registry {
	server   = azurerm_container_registry.main.login_server
	identity = azurerm_user_assigned_identity.app["api"].id
  }
  secret {
	name                = "postgres-connection"
	key_vault_secret_id = azurerm_key_vault_secret.postgres_connection.versionless_id
	identity            = azurerm_user_assigned_identity.app["api"].id
  }
  secret {
	name                = "redis-connection"
	key_vault_secret_id = azurerm_key_vault_secret.redis_connection.versionless_id
	identity            = azurerm_user_assigned_identity.app["api"].id
  }
  secret {
	name                = "jwt-signing-key"
	key_vault_secret_id = azurerm_key_vault_secret.jwt_signing_key.versionless_id
	identity            = azurerm_user_assigned_identity.app["api"].id
  }
  secret {
	name                = "integration-encryption-key"
	key_vault_secret_id = azurerm_key_vault_secret.integration_encryption_key.versionless_id
	identity            = azurerm_user_assigned_identity.app["api"].id
  }
  dynamic "secret" {
	for_each = var.integration_secret_uris
	content {
	  name                = local.integration_secret_names[secret.key]
	  key_vault_secret_id = secret.value
	  identity            = azurerm_user_assigned_identity.app["api"].id
	}
  }
  template {
	min_replicas = 1
	max_replicas = 3
	container {
	  name   = "api"
	  image  = var.api_image
	  cpu    = 1
	  memory = "2Gi"
	  env {
		name  = "ASPNETCORE_ENVIRONMENT"
		value = "Production"
	  }
	  env {
		name  = "ASPNETCORE_URLS"
		value = "http://+:8080"
	  }
	  env {
		name        = "ConnectionStrings__Postgres"
		secret_name = "postgres-connection"
	  }
	  env {
		name        = "Redis__ConnectionString"
		secret_name = "redis-connection"
	  }
	  env {
		name        = "Jwt__Key"
		secret_name = "jwt-signing-key"
	  }
	  env {
		name        = "IntegrationCredentials__EncryptionKey"
		secret_name = "integration-encryption-key"
	  }
	  env {
		name  = "Storage__Provider"
		value = "AzureBlob"
	  }
	  env {
		name  = "AZURE_CLIENT_ID"
		value = azurerm_user_assigned_identity.app["api"].client_id
	  }
	  env {
		name  = "Knowledge__Embeddings__Endpoint"
		value = "http://${azurerm_container_app.embeddings.name}"
	  }
	  env {
		name  = "Knowledge__Embeddings__ModelId"
		value = var.knowledge_embeddings_model
	  }
	  env {
		name  = "Knowledge__Embeddings__Dimensions"
		value = tostring(var.knowledge_embeddings_dimensions)
	  }
	  env {
		name  = "Knowledge__Chat__Endpoint"
		value = var.knowledge_chat_endpoint
	  }
	  env {
		name  = "Knowledge__Chat__Model"
		value = var.knowledge_chat_model
	  }
	  env {
		name  = "Storage__AzureBlob__Endpoint"
		value = azurerm_storage_account.documents.primary_blob_endpoint
	  }
	  env {
		name  = "Storage__AzureBlob__Container"
		value = azurerm_storage_container.documents.name
	  }
	  env {
		name  = "ForwardedHeaders__KnownNetwork"
		value = local.aca_subnet_cidr
	  }
	  env {
		name  = "APPLICATIONINSIGHTS_CONNECTION_STRING"
		value = azurerm_application_insights.main.connection_string
	  }
	  env {
		name  = "Integrations__FrontendCallbackUri"
		value = "https://${azurerm_container_app.frontend.latest_revision_fqdn}/"
	  }
	  env {
		name  = "Integrations__GitHub__RedirectUri"
		value = "https://${azurerm_container_app.frontend.latest_revision_fqdn}/api/v1/integrations/github/callback"
	  }
	  env {
		name  = "Integrations__Gmail__RedirectUri"
		value = "https://${azurerm_container_app.frontend.latest_revision_fqdn}/api/v1/integrations/gmail/callback"
	  }
	  env {
		name  = "Integrations__GoogleDrive__RedirectUri"
		value = "https://${azurerm_container_app.frontend.latest_revision_fqdn}/api/v1/integrations/googledrive/callback"
	  }
	  env {
		name  = "Integrations__Slack__RedirectUri"
		value = "https://${azurerm_container_app.frontend.latest_revision_fqdn}/api/v1/integrations/slack/callback"
	  }
	  env {
		name  = "Integrations__Notion__RedirectUri"
		value = "https://${azurerm_container_app.frontend.latest_revision_fqdn}/api/v1/integrations/notion/callback"
	  }
	  dynamic "env" {
		for_each = var.integration_secret_uris
		content {
		  name        = env.key
		  secret_name = local.integration_secret_names[env.key]
		}
	  }
	}
  }
  ingress {
	external_enabled           = true
	allow_insecure_connections = false
	target_port                = 8080
	transport                  = "auto"
	traffic_weight {
	  percentage      = 100
	  latest_revision = true
	}
  }
  depends_on = [
    azurerm_role_assignment.app_key_vault_secrets_user,
    azurerm_role_assignment.app_acr_pull,
    azurerm_role_assignment.api_blob_contributor,
  ]
  lifecycle {
    ignore_changes = [template[0].container[0].image]
  }
}

resource "azurerm_container_app" "worker" {
  name                         = "${local.name}-worker"
  container_app_environment_id = azurerm_container_app_environment.main.id
  resource_group_name          = azurerm_resource_group.main.name
  revision_mode                = "Single"
  identity {
	type         = "UserAssigned"
	identity_ids = [azurerm_user_assigned_identity.app["worker"].id]
  }
  registry {
	server   = azurerm_container_registry.main.login_server
	identity = azurerm_user_assigned_identity.app["worker"].id
  }
  secret {
	name                = "postgres-connection"
	key_vault_secret_id = azurerm_key_vault_secret.postgres_connection.versionless_id
	identity            = azurerm_user_assigned_identity.app["worker"].id
  }
  secret {
	name                = "redis-connection"
	key_vault_secret_id = azurerm_key_vault_secret.redis_connection.versionless_id
	identity            = azurerm_user_assigned_identity.app["worker"].id
  }
  secret {
	name                = "integration-encryption-key"
	key_vault_secret_id = azurerm_key_vault_secret.integration_encryption_key.versionless_id
	identity            = azurerm_user_assigned_identity.app["worker"].id
  }
  template {
	min_replicas = 1
	max_replicas = 2
	container {
	  name   = "worker"
	  image  = var.worker_image
	  cpu    = 1
	  memory = "2Gi"
	  env {
		name  = "DOTNET_ENVIRONMENT"
		value = "Production"
	  }
	  env {
		name        = "ConnectionStrings__Postgres"
		secret_name = "postgres-connection"
	  }
	  env {
		name        = "Redis__ConnectionString"
		secret_name = "redis-connection"
	  }
	  env {
		name        = "IntegrationCredentials__EncryptionKey"
		secret_name = "integration-encryption-key"
	  }
	  env {
		name  = "Storage__Provider"
		value = "AzureBlob"
	  }
	  env {
		name  = "AZURE_CLIENT_ID"
		value = azurerm_user_assigned_identity.app["worker"].client_id
	  }
	  env {
		name  = "Knowledge__Embeddings__Endpoint"
		value = "http://${azurerm_container_app.embeddings.name}"
	  }
	  env {
		name  = "Knowledge__Embeddings__ModelId"
		value = var.knowledge_embeddings_model
	  }
	  env {
		name  = "Knowledge__Embeddings__Dimensions"
		value = tostring(var.knowledge_embeddings_dimensions)
	  }
	  env {
		name  = "Audit__RetentionDays"
		value = tostring(var.audit_retention_days)
	  }
	  env {
		name  = "Storage__AzureBlob__Endpoint"
		value = azurerm_storage_account.documents.primary_blob_endpoint
	  }
	  env {
		name  = "Storage__AzureBlob__Container"
		value = azurerm_storage_container.documents.name
	  }
	  env {
		name  = "APPLICATIONINSIGHTS_CONNECTION_STRING"
		value = azurerm_application_insights.main.connection_string
	  }
	}
  }
  depends_on = [
    azurerm_role_assignment.app_key_vault_secrets_user,
    azurerm_role_assignment.app_acr_pull,
    azurerm_role_assignment.worker_blob_contributor,
  ]
  lifecycle {
    ignore_changes = [template[0].container[0].image]
  }
}

resource "azurerm_container_app" "frontend" {
  name                         = "${local.name}-web"
  container_app_environment_id = azurerm_container_app_environment.main.id
  resource_group_name          = azurerm_resource_group.main.name
  revision_mode                = "Single"
  template {
	min_replicas = 1
	max_replicas = 3
	container {
		name   = "frontend"
		image  = var.frontend_image
		cpu    = 0.5
		memory = "1Gi"
		env {
		  name  = "API_UPSTREAM"
		  value = "http://${local.name}-api"
		}
	  }
	}
	ingress {
	external_enabled           = true
	allow_insecure_connections = false
	target_port                = 8080
	transport                  = "auto"
	traffic_weight {
	  percentage      = 100
	  latest_revision = true
	}
  }
  registry {
	server   = azurerm_container_registry.main.login_server
	identity = azurerm_user_assigned_identity.app["frontend"].id
  }
  identity {
	type         = "UserAssigned"
	identity_ids = [azurerm_user_assigned_identity.app["frontend"].id]
  }
  depends_on = [azurerm_role_assignment.app_acr_pull]
  lifecycle {
    ignore_changes = [template[0].container[0].image]
  }
}

resource "azurerm_container_app_job" "migrate" {
  name                         = "${local.name}-migrate"
  location                     = azurerm_resource_group.main.location
  resource_group_name          = azurerm_resource_group.main.name
  container_app_environment_id = azurerm_container_app_environment.main.id
  replica_timeout_in_seconds   = 3600
  replica_retry_limit          = 0
  trigger_type                 = "Manual"
  manual_trigger_config {
	parallelism              = 1
	replica_completion_count = 1
  }
  identity {
	type         = "UserAssigned"
	identity_ids = [azurerm_user_assigned_identity.app["migrate"].id]
  }
  registry {
	server   = azurerm_container_registry.main.login_server
	identity = azurerm_user_assigned_identity.app["migrate"].id
  }
  secret {
	name                = "postgres-connection"
	key_vault_secret_id = azurerm_key_vault_secret.postgres_connection.versionless_id
	identity            = azurerm_user_assigned_identity.app["migrate"].id
  }
  secret {
	name                = "redis-connection"
	key_vault_secret_id = azurerm_key_vault_secret.redis_connection.versionless_id
	identity            = azurerm_user_assigned_identity.app["migrate"].id
  }
  secret {
	name                = "jwt-signing-key"
	key_vault_secret_id = azurerm_key_vault_secret.jwt_signing_key.versionless_id
	identity            = azurerm_user_assigned_identity.app["migrate"].id
  }
  secret {
	name                = "integration-encryption-key"
	key_vault_secret_id = azurerm_key_vault_secret.integration_encryption_key.versionless_id
	identity            = azurerm_user_assigned_identity.app["migrate"].id
  }
  template {
	container {
	  name   = "migrate"
	  image  = var.migrate_image
	  cpu    = 1
	  memory = "2Gi"
	  env {
		name  = "ASPNETCORE_ENVIRONMENT"
		value = "Production"
	  }
	  env {
		name        = "ConnectionStrings__Postgres"
		secret_name = "postgres-connection"
	  }
	  env {
		name        = "Redis__ConnectionString"
		secret_name = "redis-connection"
	  }
	  env {
		name        = "Jwt__Key"
		secret_name = "jwt-signing-key"
	  }
	  env {
		name        = "IntegrationCredentials__EncryptionKey"
		secret_name = "integration-encryption-key"
	  }
	  env {
		name  = "Storage__Provider"
		value = "AzureBlob"
	  }
	  env {
		name  = "Storage__AzureBlob__Endpoint"
		value = azurerm_storage_account.documents.primary_blob_endpoint
	  }
	  env {
		name  = "Storage__AzureBlob__Container"
		value = azurerm_storage_container.documents.name
	  }
	}
  }
  depends_on = [
	azurerm_role_assignment.app_key_vault_secrets_user,
	azurerm_role_assignment.app_acr_pull,
  ]
  lifecycle {
	ignore_changes = [template[0].container[0].image]
  }
}
