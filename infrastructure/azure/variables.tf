variable "prefix" {
  type        = string
  description = "Lowercase alphanumeric resource-name prefix."
  default     = "toolmesh"

  validation {
	condition     = can(regex("^[a-z0-9]{3,8}$", var.prefix))
	error_message = "prefix must contain 3 to 8 lowercase letters or digits."
  }
}

variable "environment" {
  type        = string
  description = "Deployment environment name."
  default     = "staging"

  validation {
	condition     = contains(["development", "staging", "production"], var.environment)
	error_message = "environment must be development, staging, or production."
  }
}

variable "location" {
  type        = string
  description = "Azure region for the deployment."
  default     = "eastus2"
}

variable "api_image" {
  type        = string
  description = "API image URI. Set to a versioned ACR image after the registry is created."
  default     = "mcr.microsoft.com/k8se/quickstart:latest"
}

variable "worker_image" {
  type        = string
  description = "Worker image URI. Set to a versioned ACR image after the registry is created."
  default     = "mcr.microsoft.com/k8se/quickstart:latest"
}

variable "frontend_image" {
  type        = string
  description = "Frontend image URI. Set to a versioned ACR image after the registry is created."
  default     = "mcr.microsoft.com/k8se/quickstart:latest"
}

variable "migrate_image" {
  type        = string
  description = "Migration job image URI. Set to a versioned ACR image after the registry is created."
  default     = "mcr.microsoft.com/k8se/quickstart:latest"
}

variable "integration_secret_uris" {
  type        = map(string)
  description = "Map of supported Integrations__... setting names to versionless Key Vault secret URIs."
  default     = {}

  validation {
    condition = alltrue([
      for setting, secret_uri in var.integration_secret_uris :
      contains([
        "Integrations__GitHub__ClientId",
        "Integrations__GitHub__ClientSecret",
        "Integrations__Google__ClientId",
        "Integrations__Google__ClientSecret",
        "Integrations__Slack__ClientId",
        "Integrations__Slack__ClientSecret",
        "Integrations__Notion__ClientId",
        "Integrations__Notion__ClientSecret",
      ], setting) && can(regex("^https://[a-zA-Z0-9-]+\\.vault\\.azure\\.net/secrets/[a-zA-Z0-9-]+$", secret_uri))
    ])
    error_message = "Only supported integration credential settings and versionless HTTPS Key Vault secret URIs are accepted."
  }
}

variable "postgres_sku_name" {
  type        = string
  description = "Azure Database for PostgreSQL Flexible Server SKU."
  default     = "GP_Standard_D2s_v3"
}

variable "postgres_storage_mb" {
  type        = number
  description = "PostgreSQL storage size in MiB."
  default     = 32768
}

variable "redis_sku_name" {
  type        = string
  description = "Azure Cache for Redis SKU name. Private Link requires Premium."
  default     = "Premium"

  validation {
    condition     = var.redis_sku_name == "Premium"
    error_message = "The deployment requires Premium Redis to support Private Link."
  }
}

variable "knowledge_embeddings_model" {
  type        = string
  description = "Hugging Face model ID used by the private embeddings service."
  default     = "sentence-transformers/all-MiniLM-L6-v2"

  validation {
    condition     = length(var.knowledge_embeddings_model) > 0 && length(var.knowledge_embeddings_model) <= 200
    error_message = "knowledge_embeddings_model must contain 1 to 200 characters."
  }
}

variable "knowledge_embeddings_dimensions" {
  type        = number
  description = "Vector dimension produced by the configured embeddings model."
  default     = 384

  validation {
    condition     = var.knowledge_embeddings_dimensions >= 1 && var.knowledge_embeddings_dimensions <= 2000 && floor(var.knowledge_embeddings_dimensions) == var.knowledge_embeddings_dimensions
    error_message = "knowledge_embeddings_dimensions must be an integer from 1 to 2000."
  }
}

variable "knowledge_chat_endpoint" {
  type        = string
  description = "Reachable Ollama-compatible endpoint used for RAG answers and agent planning."

  validation {
    condition     = can(regex("^https?://[^[:space:]/]+(/[^[:space:]]*)?$", trimspace(var.knowledge_chat_endpoint)))
    error_message = "knowledge_chat_endpoint must be an absolute HTTP or HTTPS URL with a host and no whitespace."
  }
}

variable "knowledge_chat_model" {
  type        = string
  description = "Default model name used for grounded knowledge answers."
  default     = "llama3.2"

  validation {
    condition     = length(var.knowledge_chat_model) > 0 && length(var.knowledge_chat_model) <= 200
    error_message = "knowledge_chat_model must contain 1 to 200 characters."
  }
}

variable "audit_retention_days" {
  type        = number
  description = "Audit retention in days. Zero disables cleanup; otherwise use 30 to 3650."
  default     = 0

  validation {
    condition     = var.audit_retention_days == 0 || (var.audit_retention_days >= 30 && var.audit_retention_days <= 3650 && floor(var.audit_retention_days) == var.audit_retention_days)
    error_message = "audit_retention_days must be 0 (disabled) or an integer from 30 to 3650."
  }
}

variable "key_vault_purge_protection" {
  type        = bool
  description = "Enable Key Vault purge protection for production deployments."
  default     = true
}
