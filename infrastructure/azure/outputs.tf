output "resource_group_name" {
  value = azurerm_resource_group.main.name
}

output "acr_name" {
  value = azurerm_container_registry.main.name
}

output "acr_login_server" {
  value = azurerm_container_registry.main.login_server
}

output "api_app_name" {
  value = azurerm_container_app.api.name
}

output "worker_app_name" {
  value = azurerm_container_app.worker.name
}

output "frontend_app_name" {
  value = azurerm_container_app.frontend.name
}

output "migration_job_name" {
  value = azurerm_container_app_job.migrate.name
}

output "frontend_url" {
  value = "https://${azurerm_container_app.frontend.latest_revision_fqdn}"
}

output "api_url" {
  value = "https://${azurerm_container_app.api.latest_revision_fqdn}"
}

output "key_vault_name" {
  value = azurerm_key_vault.main.name
}

output "postgres_server_name" {
  value = azurerm_postgresql_flexible_server.main.name
}

output "storage_account_name" {
  value = azurerm_storage_account.documents.name
}
