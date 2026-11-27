# Implementation Plan

The authoritative scope and acceptance criteria are in
[MASTER_DEVELOPMENT_PROMPT.md](../MASTER_DEVELOPMENT_PROMPT.md).

| Phase | Scope | Gate |
|---|---|---|
| 0 | Repository and architecture review | Existing files inventoried; architecture decisions documented |
| 1 | Solution, frontend, persistence/cache configuration, containers, health, OpenAPI, CI | Local services start; API readiness reflects PostgreSQL/Redis; frontend and backend builds/tests pass |
| 2 | Identity, workspaces, memberships, invitations, RBAC, tenant isolation | Authenticated users manage workspaces without cross-tenant access |
| 3 | Integration framework, GitHub then Gmail/Slack/Notion/Drive | Real provider OAuth and health states; no simulated connections |
| 4 | Official MCP SDK, clients, servers, registry, policy-checked invocation | Authenticated client discovers and invokes an authorized read tool |
| 5 | Storage, document intake, durable processing, extraction, embeddings | Documents are processed and searchable |
| 6 | ACL-aware hybrid RAG, citations, bounded retrieval, evaluation | Grounded answer cites only authorized sources |
| 7 | Semantic Kernel orchestration, agents, conversations, bounded plans | Multi-step read-only investigation can be observed |
| 8 | Central authorization and approvals | Exact operation approval and immediate revalidation gate sensitive writes |
| 9 | Durable execution, retries, checkpoints, recovery | Safe recovery does not repeat confirmed side effects |
| 10 | Audit, SignalR, OpenTelemetry, monitoring UI | Administrators can inspect operations and system health |
| 11 | Azure/OpenTofu, secure CI/CD, deployment and rollback | Repeatable deployment is documented and validated |
| 12 | Security, integration, E2E, performance, accessibility, release checks | MVP acceptance criteria have evidence |

Each phase is implemented as a bounded vertical slice. External OAuth, cloud
subscription, and model credentials will be listed as configuration
requirements when their corresponding phase is reached.
