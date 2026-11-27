# ToolMesh Architecture

## Phase 1 baseline

ToolMesh starts as a modular monolith with an independently deployable worker.
The solution separates domain, application, infrastructure, HTTP API, worker,
and test assemblies. Project references point inward: Infrastructure and API
depend on Application/Domain; Domain has no infrastructure dependency.

The API owns versioned HTTP endpoints and health reporting. Infrastructure
owns EF Core/PostgreSQL and Redis connections. The React application calls the
API through a same-origin `/api` path in production and a Vite development
proxy locally. PostgreSQL and Redis are required for readiness; liveness does
not depend on them.

## Local runtime

Docker Compose provides PostgreSQL with the pgvector extension available,
Redis, MinIO, API, worker, and frontend. Ollama is optional under the `ai`
profile because its model storage/download is large. Local compose defaults
are development-only and must be overridden in shared or production
environments.

## Security and operations decisions

- Health responses expose dependency names and state, not connection strings,
  exception messages, or credentials.
- Readiness fails when PostgreSQL or Redis is unavailable; liveness remains
  healthy so orchestrators do not restart a process for a dependency outage.
- The frontend has no hardcoded business metrics or connected integrations.
- Secrets are supplied through environment variables or a future secret store;
  `.env` is ignored and only `.env.example` is tracked.
- The initial EF migration enables pgvector and intentionally creates no
  placeholder business tables. Domain tables are added with their owning
  persisted module.

## Remaining module boundaries

The current modular monolith includes identity/workspaces, provider
connectors, the MCP gateway, knowledge ingestion, and retrieval. Agent
orchestration, approvals, durable execution/recovery, business audit and
operational observability, and production cloud deployment remain roadmap
modules. They are not represented by empty API controllers or mock
integrations.

## Knowledge retrieval and RAG

The knowledge application service composes workspace-authorized keyword and
pgvector retrieval using weighted reciprocal-rank fusion. When enabled, an
optional Hugging Face Text Embeddings Inference cross-encoder reranks the
bounded candidate set; it is disabled by default and service failures are
surfaced. Sparse results may trigger bounded Ollama query refinement, and each
follow-up search reuses the authorization-enforcing knowledge service.

The answer service assembles a bounded evidence context, accepts only
references to citations returned for that request, and refuses to mark
answers with missing or unknown citation references as grounded. Retrieval
traces retain workspace/user identifiers, result codes, and citation
references, not raw questions, answers, or excerpts. The current offline RRF
evaluation uses a small deterministic judged dataset; live pgvector,
embedding, reranker, and model evaluation is still required.
