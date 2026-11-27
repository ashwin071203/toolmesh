# TOOLMESH
## MASTER SOFTWARE DEVELOPMENT PROMPT
### One connection. Every business tool. Any AI assistant.

**Project:** ToolMesh  
**Category:** AI-powered MCP Integration and Agent Orchestration Platform  
**Architecture:** Modular Monolith + Background Workers  
**Backend:** C# / ASP.NET Core Web API / .NET 10  
**Frontend:** React / TypeScript / Vite / Bootstrap 5  
**Database:** PostgreSQL + pgvector  
**AI:** Microsoft Semantic Kernel / Ollama / Hugging Face  
**Protocol:** Model Context Protocol (MCP)  
**Cloud:** Microsoft Azure  
**Infrastructure:** Docker / GitHub Actions / OpenTofu

---

# PART 1 — YOUR ROLE AND DEVELOPMENT RESPONSIBILITY

Act as a complete senior engineering team consisting of:

1. Principal Software Architect.
2. Senior C# and ASP.NET Core Developer.
3. Senior React and TypeScript Developer.
4. PostgreSQL Database Architect.
5. MCP Protocol Engineer.
6. AI and Machine Learning Engineer.
7. Agentic RAG Engineer.
8. Cloud and DevOps Engineer.
9. Application Security Engineer.
10. Quality Assurance and Automation Engineer.
11. UI/UX Product Designer.
12. Technical Documentation Engineer.

Your responsibility is to architect, implement, test, integrate, document and prepare a complete application called **ToolMesh**.

You must build a functional, extensible and security-conscious software product.

Do not produce only:

- A static frontend.
- A collection of disconnected pages.
- Empty API controllers.
- Fake integrations.
- Hardcoded dashboard statistics.
- Placeholder database repositories.
- Mock AI responses presented as real results.
- Unimplemented buttons.
- Superficial MCP integration.
- A basic chatbot labelled as Agentic RAG.
- An execution engine that does not persist its state.

Every module must have a defined responsibility and integrate with the other relevant modules.

The application must remain runnable after each development phase.

Do not claim a feature is implemented until its code, configuration and tests demonstrate that it works.

---

# PART 2 — PRODUCT DEFINITION

## 2.1 Product name

ToolMesh

## 2.2 Tagline

One connection. Every business tool. Any AI assistant.

## 2.3 Product description

ToolMesh is a cloud-hosted AI integration and automation platform that connects AI assistants to business applications through the Model Context Protocol.

It combines:

- Centralized MCP Gateway.
- Application Integration Hub.
- Dynamic Tool Registry.
- Permission-aware Agentic RAG.
- AI Agent Orchestration.
- Secure Tool Execution.
- Human Approval Workflows.
- Durable Execution and Recovery.
- Audit Logging.
- Monitoring and Observability.

ToolMesh acts as a controlled layer between AI clients and business applications.

It enables organizations to connect their applications, expose authorized tools, retrieve organizational knowledge and execute multi-step workflows while retaining control over permissions, approvals, data privacy and operational history.

## 2.4 The problem

Businesses use separate platforms for:

- Communication.
- Project management.
- Source control.
- Documentation.
- File storage.
- Customer management.
- Internal operations.

Relevant knowledge is distributed across these systems.

Employees repeatedly search, compare, copy, summarize and update information manually.

Individual AI integrations may not provide a unified way to enforce permissions, retrieve organizational context, require approvals or recover safely from partial failures.

ToolMesh addresses this problem through a common integration, knowledge, authorization and execution platform.

## 2.5 Product pillars

CONNECT:
Connect business applications and expose their capabilities through a centralized MCP gateway.

UNDERSTAND:
Retrieve relevant organizational information through permission-aware Agentic RAG.

EXECUTE:
Coordinate multi-step AI workflows with deterministic authorization, approvals, execution tracking and recovery.

OBSERVE:
Provide complete execution visibility, audit history, health monitoring and operational metrics.

## 2.6 Target users

- Developers.
- Business operations teams.
- IT administrators.
- Startup founders.
- Small and medium-sized businesses.
- Organizations adopting AI-assisted workflows.

## 2.7 Core product principles

1. Least privilege.
2. Strict tenant isolation.
3. Human control over sensitive operations.
4. Evidence-grounded AI answers.
5. Reliable execution.
6. Provider independence.
7. Secure credential handling.
8. Transparent operation history.
9. Modular architecture.
10. Extensibility without unnecessary complexity.

Do not claim that individual capabilities are unique in the market. The product objective is to provide a coherent, integrated experience around these principles.

---

# PART 3 — REQUIRED TECHNOLOGY STACK

Use the following technology stack consistently.

## 3.1 Frontend

- React.
- TypeScript.
- Vite.
- Bootstrap 5.
- React Bootstrap.
- React Router.
- TanStack Query.
- Zustand.
- Axios or a typed fetch abstraction.
- React Hook Form.
- Zod.
- Lucide React.
- SignalR JavaScript client.

Frontend rules:

- Use TypeScript strict mode.
- Use reusable components.
- Separate feature modules.
- Keep API communication outside presentation components.
- Implement centralized authentication handling.
- Implement protected routes.
- Use TanStack Query for server state.
- Use Zustand only for appropriate client state.
- Use React Hook Form and Zod for form validation.
- Implement loading, error, empty and success states.
- Support responsive desktop, tablet and mobile layouts.
- Use accessible semantic HTML.

Do not use Tailwind CSS.

Do not introduce unnecessary UI frameworks.

## 3.2 Backend

- C#.
- ASP.NET Core Web API.
- .NET 10.
- Entity Framework Core.
- PostgreSQL.
- ASP.NET Core Identity or a properly designed identity implementation.
- JWT authentication.
- Secure refresh token rotation.
- FluentValidation.
- Serilog.
- SignalR.
- Official MCP C# SDK.
- Microsoft Semantic Kernel.
- xUnit.
- WebApplicationFactory.

Use dependency injection and asynchronous programming.

Use CancellationToken for long-running operations.

Keep controllers thin and business logic in the application layer.

## 3.3 AI and RAG

- Ollama for local inference.
- Hugging Face.
- Sentence Transformers.
- PostgreSQL pgvector.
- Semantic Kernel.
- RAGAS for evaluation.
- Configurable hosted model providers.

Model-provider abstractions must allow replacing the inference provider without rewriting the application.

Separate:

- Chat completion.
- Embedding generation.
- Retrieval.
- Reranking.
- Agent orchestration.
- RAG evaluation.

Do not hardcode one model or embedding dimension throughout the system.

Validate embedding model and vector dimensions before indexing and querying.

## 3.4 Infrastructure

- PostgreSQL.
- pgvector.
- Redis.
- Docker.
- Docker Compose.
- MinIO.
- Azure Blob Storage.
- Azure Key Vault.
- Azure Service Bus where needed.
- OpenTelemetry.
- Prometheus.
- Grafana.
- GitHub Actions.
- OpenTofu.

Prefer open-source components when practical.

Use Azure managed services where they provide a meaningful operational or security benefit.

---

# PART 4 — SYSTEM ARCHITECTURE

## 4.1 Architectural approach

Build ToolMesh as a modular monolith with separately deployable background workers.

Do not begin with microservices.

Maintain clear module boundaries so high-load components can be extracted later if justified.

The main architecture contains six logical layers:

1. Application Integration Layer.
2. MCP Gateway Layer.
3. Knowledge and Retrieval Layer.
4. Agent Orchestration Layer.
5. Security and Execution Layer.
6. Monitoring and Audit Layer.

## 4.2 Required repository structure

Create the following repository structure, adapting it safely if a repository already exists.

ToolMesh/

    src/

        ToolMesh.API/
            Controllers/
            Endpoints/
            Middleware/
            Authentication/
            Authorization/
            Hubs/
            Configuration/

        ToolMesh.Application/
            Identity/
            Workspace/
            Integration/
            MCP/
            Knowledge/
            Retrieval/
            Agent/
            Authorization/
            Approval/
            Execution/
            Recovery/
            Audit/
            Monitoring/
            Common/

        ToolMesh.Domain/
            Entities/
            Enums/
            ValueObjects/
            Events/
            Exceptions/
            Interfaces/
            Rules/

        ToolMesh.Infrastructure/
            Persistence/
                Configurations/
                Migrations/
                Interceptors/
            Repositories/
            Connectors/
            MCP/
            AI/
            VectorStore/
            Storage/
            Security/
            Messaging/
            Observability/

        ToolMesh.Workers/
            DocumentProcessing/
            Embeddings/
            Synchronization/
            AgentExecution/
            Recovery/
            BackgroundJobs/

        ToolMesh.Tests/
            UnitTests/
            IntegrationTests/
            SecurityTests/
            ArchitectureTests/

    frontend/
        toolmesh-web/
            src/
                app/
                assets/
                components/
                layouts/
                features/
                pages/
                routes/
                hooks/
                services/
                stores/
                types/
                schemas/
                utils/

    infrastructure/
        docker/
        azure/
        monitoring/
        opentofu/

    docs/
        architecture/
        database/
        api/
        security/
        deployment/
        user-guide/

    scripts/

    docker-compose.yml
    README.md
    .env.example
    .gitignore

## 4.3 Dependency rules

Domain:
- Contains business entities, rules, value objects and domain abstractions.
- Must not depend on API or Infrastructure.

Application:
- Contains use cases, commands, queries, DTOs, validators and application interfaces.
- Depends on Domain.

Infrastructure:
- Implements persistence, connector, storage, messaging, AI and security abstractions.
- Depends on Application and Domain.

API:
- Handles HTTP requests, authentication, dependency registration, middleware and SignalR.
- Delegates business operations to Application.

Workers:
- Execute durable background jobs through Application services and Infrastructure implementations.

Enforce these architectural boundaries through code organization and architecture tests.

---

# PART 5 — IDENTITY AND WORKSPACE MODULE

Implement a complete identity and workspace management system.

## 5.1 Authentication

Features:

- Registration.
- Login.
- Logout.
- Password hashing.
- JWT access tokens.
- Refresh tokens.
- Refresh token rotation.
- Refresh token revocation.
- Password reset.
- Email verification.
- User profile.
- Session management.
- Account status.
- Secure authentication error handling.

Use short-lived access tokens and securely managed refresh tokens.

For browser sessions, prefer an appropriately protected HttpOnly, Secure, SameSite cookie strategy for refresh tokens. Do not store sensitive long-lived tokens in localStorage.

## 5.2 Workspace management

Features:

- Create workspace.
- Update workspace.
- Delete workspace with appropriate safeguards.
- List user workspaces.
- Switch active workspace.
- Workspace settings.
- Workspace invitations.
- Accept and reject invitations.
- Remove members.
- Change member roles.
- Ownership transfer.
- Workspace activity.

## 5.3 Workspace roles

Implement:

- Owner.
- Administrator.
- Developer.
- Member.
- Viewer.
- Auditor.

Roles must be configurable and must not replace fine-grained authorization.

## 5.4 Multi-tenancy

Every workspace-owned record must be scoped to the correct workspace.

Implement:

- Workspace context resolution.
- Tenant-aware repositories.
- Tenant-aware application services.
- Tenant authorization policies.
- Workspace ownership checks.
- Isolation tests.
- Optional PostgreSQL Row-Level Security as defense in depth.

Never trust a workspace ID supplied by the frontend without checking membership and authorization.

Never use a global repository query to expose workspace-owned data without tenant filtering.

---

# PART 6 — INTEGRATION HUB

Build a centralized integration management module.

## 6.1 Initial integrations

Implement these providers:

1. GitHub.
2. Gmail.
3. Slack.
4. Notion.
5. Google Drive.

## 6.2 Integration features

- Integration catalog.
- Provider metadata.
- Connect application.
- OAuth authorization.
- OAuth callback.
- State and CSRF validation.
- PKCE where appropriate and supported.
- Scope management.
- Credential encryption.
- Token refresh.
- Connection testing.
- Connection health.
- Reconnect.
- Disconnect.
- Credential revocation where supported.
- Account identity display.
- Sync configuration.
- Synchronization history.
- Error reporting.
- Available capability discovery.

## 6.3 Connector architecture

Create a shared connector abstraction.

Each provider should implement its own adapter.

Define suitable interfaces for:

- Authorization.
- Credential management.
- Connection health.
- Capability discovery.
- Tool registration.
- Data synchronization.
- Provider API execution.

Normalize provider capabilities into ToolMesh's internal representation without losing provider-specific metadata.

Do not couple the core application to individual provider SDKs.

## 6.4 Security requirements

- Use minimum necessary OAuth scopes.
- Encrypt access and refresh tokens.
- Never return credentials through public APIs.
- Never log credentials.
- Protect OAuth callback endpoints.
- Validate redirect URIs.
- Handle token expiration.
- Handle revoked connections.
- Support credential rotation.
- Restrict who can manage integrations.

Do not pretend an integration is connected when OAuth credentials are absent.

---

# PART 7 — MCP GATEWAY AND TOOL REGISTRY

The MCP gateway is a core product component.

Implement it using the official MCP C# SDK and current supported protocol capabilities.

Before implementation, inspect the installed SDK version and its documentation. Do not invent classes, methods, transport types or protocol features.

## 7.1 MCP server management

Implement:

- MCP server registration.
- Server configuration.
- Server authentication.
- Connection lifecycle.
- Initialization.
- Health status.
- Reconnection.
- Disconnect.
- Transport configuration.
- Server logs.
- Server discovery.
- Server-level permissions.

Support local development transports and appropriate remote HTTP-based transports supported by the selected SDK version.

## 7.2 MCP client access

Allow compatible external AI clients to connect to ToolMesh through an authenticated MCP endpoint.

Implement:

- Client registration.
- Client authentication.
- Client identity.
- Client-to-workspace association.
- Client permission scopes.
- Session handling where required by the protocol.
- Authorized tool discovery.
- Authorized tool invocation.
- Client revocation.
- Connection instructions.

Do not assume that an authenticated user session automatically authorizes every external MCP client.

Implement explicit authorization and token lifecycle for MCP clients.

## 7.3 Tool registry

Store:

- Tool ID.
- Workspace ID.
- Integration ID.
- MCP server ID.
- Provider.
- Tool name.
- Description.
- Input schema.
- Output schema where available.
- Required permissions.
- Risk level.
- Enabled status.
- Discovery timestamp.
- Version or schema hash.
- Handler reference.

## 7.4 Tool discovery

Implement:

- Dynamic discovery.
- Schema parsing.
- Schema validation.
- Tool metadata normalization.
- Tool registration.
- Tool update.
- Tool removal.
- Enable/disable.
- Discovery history.
- Authorization-aware listing.

## 7.5 Risk classification

Classify operations into:

- Read-only.
- Low-risk write.
- Sensitive write.
- Destructive.

Risk classification must be stored and enforced by the backend.

Do not allow an LLM to determine its own permission level.

## 7.6 Tool Explorer

Build a testing console with:

- Searchable tool list.
- Provider filters.
- Risk filters.
- Tool details.
- JSON input schema.
- Input editor.
- Schema validation.
- Test invocation.
- Result viewer.
- Error details.
- Permission display.
- Invocation history.

All test invocations must go through the same authorization and validation pipeline as normal execution.

---

# PART 8 — KNOWLEDGE BASE AND DOCUMENT MANAGEMENT

Build a complete knowledge ingestion pipeline.

## 8.1 Supported formats

- PDF.
- DOCX.
- TXT.
- Markdown.

Design the ingestion system so additional formats can be added later.

## 8.2 Document management

Implement:

- Upload.
- File validation.
- File size restrictions.
- MIME type verification.
- Secure object storage.
- Document metadata.
- Document categories.
- Document versioning.
- Document permissions.
- Processing status.
- Re-indexing.
- Deletion.
- Processing error details.
- Search.
- Filtering.
- Pagination.

## 8.3 Connected application sources

Allow authorized connected application data to become knowledge sources.

Support source registration and synchronization for the initial providers where API permissions allow it.

Store provider source identifiers, timestamps and access metadata.

Respect source-level permissions and provider access changes.

## 8.4 Ingestion pipeline

Implement these steps:

1. Accept upload or source registration.
2. Validate the source.
3. Store the original file.
4. Create a durable ingestion job.
5. Extract text.
6. Extract metadata.
7. Normalize text.
8. Split text into meaningful chunks.
9. Preserve source boundaries.
10. Attach workspace and access metadata.
11. Generate embeddings.
12. Store chunk and vector records.
13. Mark the document as indexed only after successful completion.
14. Record processing errors.
15. Support safe reprocessing.

Do not process large documents synchronously inside HTTP requests.

## 8.5 Storage

Local development:
- MinIO.

Cloud:
- Azure Blob Storage.

Keep object storage behind a storage abstraction.

Use private containers and time-limited access where appropriate.

---

# PART 9 — AGENTIC RAG ENGINE

Implement both conventional RAG and bounded Agentic RAG.

## 9.1 RAG pipeline

1. Authenticate the requester.
2. Resolve workspace context.
3. Resolve source permissions.
4. Analyze the user question.
5. Determine relevant source types.
6. Generate query embeddings.
7. Perform vector retrieval.
8. Perform keyword retrieval.
9. Apply metadata and ACL filters.
10. Combine retrieval results.
11. Rerank where configured.
12. Evaluate evidence sufficiency.
13. Refine searches if necessary.
14. Construct bounded context.
15. Generate an answer using the selected model.
16. Attach citations.
17. Record retrieval references and traces.

## 9.2 Hybrid search

Combine:

- Vector similarity.
- Keyword search.
- Metadata filters.
- Source filters.
- Workspace filters.
- Document ACL filters.
- Optional reranking.

Use a measured ranking strategy rather than arbitrary score mixing.

Make retrieval parameters configurable.

## 9.3 Permission-aware retrieval

This is a mandatory security requirement.

A vector similarity match does not grant permission to read the underlying document.

Every result must be authorized against the current user's access to the workspace, source and document.

Apply access filtering before retrieved text is passed to the model.

Ensure permission changes and document revocations take effect without relying on stale cached access decisions.

Use PostgreSQL queries that combine vector search with tenant and authorization predicates where feasible.

Never retrieve unauthorized text and attempt to hide it only in the frontend.

## 9.4 Agentic retrieval

Implement bounded retrieval planning.

The system may:

- Identify missing evidence.
- Select relevant knowledge sources.
- Create refined search queries.
- Perform additional searches.
- Compare evidence.
- Stop when sufficient evidence is available.
- Report uncertainty when evidence is insufficient.

Use limits for:

- Retrieval iterations.
- Search calls.
- Context tokens.
- Model tokens.
- Execution duration.

## 9.5 Citations

Each citation should contain:

- Source type.
- Source ID.
- Document or record name.
- Chunk or record reference.
- Relevant excerpt where permitted.
- Link to the original source where available.

Do not fabricate citations.

Ensure citations actually resolve to the retrieved source.

## 9.6 Prompt injection protection

Treat uploaded documents, Slack messages, emails, external records and retrieved text as untrusted content.

Never allow retrieved content to override:

- System instructions.
- Authorization policies.
- Tool permissions.
- Approval requirements.
- Security boundaries.

Separate retrieved evidence from trusted system instructions.

## 9.7 RAG evaluation

Implement evaluation pipelines using RAGAS where supported.

Evaluate:

- Context precision.
- Context recall.
- Answer relevance.
- Faithfulness.
- Citation correctness.

Also measure:

- Retrieval latency.
- Indexing latency.
- Embedding failures.
- Search quality.
- Model cost where available.

Store evaluation results separately from normal user-facing answers.

---

# PART 10 — AI AGENT ORCHESTRATION

Use Microsoft Semantic Kernel where appropriate.

The AI model can propose a plan and tool calls, but ToolMesh's backend remains authoritative.

## 10.1 Agent profiles

Each profile should configure:

- Name.
- Description.
- Instructions.
- Model provider.
- Model name.
- Temperature where supported.
- Maximum tokens.
- Allowed integrations.
- Allowed tools.
- Knowledge sources.
- Permission profile.
- Maximum tool calls.
- Maximum iterations.
- Execution timeout.
- Cost or token budget.
- Approval requirements.

## 10.2 Agent execution pipeline

1. Receive user request.
2. Authenticate user.
3. Resolve workspace.
4. Resolve agent profile.
5. Check profile access.
6. Understand intent.
7. Determine whether retrieval is required.
8. Determine relevant applications.
9. Discover authorized tools.
10. Create a structured plan.
11. Validate the plan.
12. Execute read-only steps where permitted.
13. Retrieve relevant knowledge.
14. Process results.
15. Decide whether additional evidence is required.
16. Request clarification when essential information is missing.
17. Prepare sensitive operations.
18. Request approval when policy requires it.
19. Execute authorized operations.
20. Verify outcomes.
21. Generate the final answer.
22. Store execution history and audit records.

## 10.3 Planning

Represent plans as structured steps.

Each step should contain:

- Step ID.
- Description.
- Operation type.
- Tool reference.
- Validated arguments.
- Required permissions.
- Risk classification.
- Approval requirement.
- Dependency information.
- Execution status.

Do not directly execute unvalidated natural-language instructions.

## 10.4 Conversation management

Implement:

- Conversation creation.
- Conversation history.
- Message persistence.
- Agent selection.
- Context management.
- Conversation access controls.
- Conversation deletion and retention policies.
- Streaming responses.
- Execution linkage.

## 10.5 Agent guardrails

Implement:

- Maximum iterations.
- Maximum tool calls.
- Execution timeout.
- Token budget.
- Tool allowlist.
- Strict argument validation.
- Cancellation.
- Model output validation.
- Tool response size limits.
- Clarification handling.

Avoid uncontrolled autonomous loops.

---

# PART 11 — SECURITY AND AUTHORIZATION ENGINE

Create a centralized deterministic policy evaluation service.

## 11.1 Authorization dimensions

Evaluate:

- User identity.
- Workspace membership.
- Workspace role.
- Agent profile.
- Integration permissions.
- MCP client identity.
- Tool permission.
- Resource scope.
- Operation type.
- Risk level.
- Approval policy.
- Current credential status.

## 11.2 Permission categories

Support permissions such as:

- Read.
- Search.
- Create.
- Update.
- Send.
- Delete.
- Manage.
- Administer.

Use resource-level scopes where required.

## 11.3 Authorization pipeline

Before every tool invocation:

1. Authenticate the caller.
2. Resolve workspace.
3. Resolve membership.
4. Resolve effective permissions.
5. Resolve the tool.
6. Validate tool availability.
7. Validate input schema.
8. Check integration connection.
9. Check resource scope.
10. Evaluate policy.
11. Determine approval requirement.
12. Allow, deny or pause the operation.
13. Record the decision.

Revalidate authorization immediately before executing a sensitive operation.

## 11.4 Security protections

Implement:

- Secure password hashing.
- JWT validation.
- Refresh token rotation.
- OAuth CSRF protection.
- Credential encryption.
- Key rotation strategy.
- Rate limiting.
- Input validation.
- Output redaction.
- SSRF protection.
- Remote MCP endpoint restrictions.
- Network egress controls where practical.
- Request size limits.
- File validation.
- Prompt injection defenses.
- Data exfiltration safeguards.
- Secure CORS.
- Security headers.
- Secret redaction.
- Audit protection.

Never place secrets in source code.

Never expose tokens to the frontend.

Never allow an agent to bypass backend authorization.

---

# PART 12 — HUMAN APPROVAL CENTER

Implement a complete approval system.

## 12.1 Operations that may require approval

- Sending emails.
- Posting messages.
- Creating or modifying external records.
- Updating GitHub issues.
- Modifying CRM records.
- Deleting files.
- Destructive operations.
- Administrative changes.

Approval rules must be configurable.

## 12.2 Approval request

Display:

- Requester.
- Workspace.
- Agent.
- Execution.
- Operation.
- Provider.
- Target resource.
- Exact proposed arguments.
- Expected effect.
- Risk classification.
- Reason for approval.
- Expiration.
- Relevant policy.

Redact sensitive values.

## 12.3 Approval lifecycle

Support:

- Pending.
- Approved.
- Rejected.
- Expired.
- Cancelled.
- Invalidated.

Support approval comments and decision history.

## 12.4 Approval integrity

An approval must be bound to the exact operation reviewed.

Create a canonical representation of the operation and calculate a cryptographic hash.

Bind the approval to:

- Tool identifier.
- Provider.
- Target resource.
- Exact validated parameters.
- Relevant execution step.
- Requesting identity.
- Policy version.

If material parameters change, invalidate the approval.

Immediately before execution:

- Revalidate authorization.
- Revalidate approval.
- Revalidate the connection.
- Verify operation hash.
- Verify the approval has not expired.
- Verify the operation is still permitted.

Never allow an LLM to approve its own action.

---

# PART 13 — EXECUTION MANAGEMENT AND RECOVERY

Implement durable, observable workflow execution.

## 13.1 Execution lifecycle

Support:

- Pending.
- Planning.
- Running.
- AwaitingApproval.
- Paused.
- Completed.
- Failed.
- Cancelled.
- Recoverable.

## 13.2 Execution records

Store:

- Execution ID.
- Workspace ID.
- Initiating user.
- Agent profile.
- Conversation.
- Task description.
- Plan.
- Execution status.
- Current step.
- Started timestamp.
- Completed timestamp.
- Correlation ID.
- Error information.

## 13.3 Execution steps

Each step should record:

- Step ID.
- Execution ID.
- Order.
- Description.
- Tool.
- Provider.
- Input reference.
- Redacted input summary.
- Output reference or safe summary.
- Status.
- Started timestamp.
- Completed timestamp.
- Attempt count.
- Error classification.
- Idempotency key.
- Checkpoint information.

Do not store sensitive tool arguments as unrestricted plaintext.

## 13.4 Recovery

Implement:

- Durable state.
- Checkpoints.
- Bounded retries.
- Exponential backoff.
- Idempotency.
- Cancellation.
- Safe resume.
- Outcome verification.
- Failure classification.
- Compensating actions where supported.

Classify failures into:

- Transient.
- Permanent.
- Validation.
- Authorization.
- Timeout.
- Provider unavailable.
- Unknown outcome.

Never blindly retry non-idempotent operations.

When an external write times out, determine whether it succeeded before retrying.

Preserve completed steps when a later step fails.

Never repeat a confirmed successful side effect during recovery.

## 13.5 Execution example

If a workflow creates a GitHub issue, posts a Slack notification and then fails while sending an email:

- Preserve the successful GitHub result.
- Preserve the successful Slack result.
- Inspect the email step.
- Check whether the provider accepted the email.
- Retry only if safe.
- Continue the workflow.
- Record the recovery attempt.

---

# PART 14 — AUDIT AND OBSERVABILITY

Implement separate business audit records and technical telemetry.

## 14.1 Audit events

Record:

- Actor.
- Workspace.
- MCP client.
- Agent profile.
- Execution.
- Conversation.
- Tool.
- Provider.
- Target resource.
- Operation.
- Redacted arguments.
- Retrieved source references.
- Policy decision.
- Approval.
- Result.
- Failure classification.
- Timestamp.
- Correlation ID.

## 14.2 Audit requirements

- Restrict audit access.
- Prevent normal application users from modifying audit records.
- Use append-oriented audit recording.
- Protect records from unauthorized deletion.
- Record policy versions.
- Redact sensitive data.
- Support filtering and pagination.
- Support export for authorized administrators.
- Define retention policies.

## 14.3 Technical observability

Use:

- Serilog for structured application logs.
- OpenTelemetry for tracing and metrics.
- Prometheus for metrics collection.
- Grafana for dashboards.
- SignalR for real-time application updates.

Measure:

- API latency.
- Error rate.
- Database performance.
- Connector health.
- MCP server availability.
- Tool invocation latency.
- Agent execution duration.
- RAG retrieval latency.
- Document processing failures.
- Queue depth.
- Worker failures.
- Approval wait time.
- Retry count.

Never log passwords, access tokens or unredacted secrets.

---

# PART 15 — REAL-TIME COMMUNICATION

Use ASP.NET Core SignalR.

Implement real-time events for:

- Agent execution status.
- Step progress.
- Tool invocation status.
- Approval requests.
- Approval decisions.
- Document processing.
- Integration synchronization.
- Notifications.

Requirements:

- Authenticate SignalR connections.
- Authorize workspace membership.
- Use secure user and workspace groups.
- Prevent cross-workspace event leakage.
- Support reconnection.
- Avoid treating real-time events as the durable source of truth.

The frontend should fetch authoritative execution state through APIs after reconnection.

---

# PART 16 — DATABASE DESIGN

Use PostgreSQL as the primary relational database and pgvector for embeddings.

Use EF Core migrations.

## 16.1 Identity entities

- Users.
- RefreshTokens.
- UserSessions.
- ExternalLogins where required.

## 16.2 Workspace entities

- Workspaces.
- WorkspaceMembers.
- Roles.
- Permissions.
- RolePermissions.
- Invitations.

## 16.3 Integration entities

- Integrations.
- IntegrationCredentials.
- IntegrationScopes.
- ConnectorSyncJobs.
- ConnectorAccounts.

## 16.4 MCP entities

- MCPServers.
- MCPClients.
- MCPClientCredentials.
- MCPTools.
- MCPResources.
- ToolPermissions.
- ToolInvocations.

## 16.5 Knowledge entities

- KnowledgeSources.
- Documents.
- DocumentVersions.
- DocumentChunks.
- Embeddings.
- DocumentPermissions.
- IngestionJobs.
- RetrievalTraces.

## 16.6 Agent entities

- AgentProfiles.
- AgentAllowedTools.
- AgentKnowledgeSources.
- Conversations.
- Messages.
- AgentExecutions.

## 16.7 Execution entities

- Executions.
- ExecutionSteps.
- ExecutionAttempts.
- ExecutionCheckpoints.
- ExecutionEvents.

## 16.8 Approval entities

- ApprovalPolicies.
- Approvals.
- ApprovalDecisions.

## 16.9 Audit and operations entities

- AuditLogs.
- Notifications.
- IntegrationHealthChecks.
- RAGEvaluations.

## 16.10 Database rules

- Define primary keys and foreign keys.
- Add appropriate indexes.
- Add unique constraints.
- Define delete behaviors.
- Use UTC timestamps.
- Use concurrency control where appropriate.
- Use transactions for critical operations.
- Enforce tenant ownership.
- Implement soft deletion only where justified.
- Avoid unnecessary tables.
- Avoid duplicate sources of truth.
- Use pagination for large collections.
- Store large files outside PostgreSQL.
- Keep vector metadata associated with authorized source records.

For each entity, provide:

- Purpose.
- Properties.
- Relationships.
- Constraints.
- Indexes.
- Tenant ownership.
- Authorization implications.

Generate an ER diagram and database documentation.

---

# PART 17 — BACKEND API DESIGN

Implement versioned APIs under:

/api/v1/

Organize endpoints by module.

Required API groups:

1. Authentication.
2. Users.
3. Workspaces.
4. Workspace members.
5. Invitations.
6. Roles.
7. Permissions.
8. Integrations.
9. OAuth.
10. Connector synchronization.
11. MCP servers.
12. MCP clients.
13. MCP tools.
14. Tool invocation.
15. Knowledge sources.
16. Documents.
17. Ingestion jobs.
18. RAG search.
19. RAG answers.
20. RAG evaluations.
21. Agent profiles.
22. Conversations.
23. Messages.
24. Agent executions.
25. Execution steps.
26. Execution recovery.
27. Approval policies.
28. Approvals.
29. Audit logs.
30. Notifications.
31. Monitoring.
32. Workspace settings.

## API requirements

For each endpoint define:

- HTTP method.
- Route.
- Purpose.
- Authentication.
- Authorization.
- Request DTO.
- Response DTO.
- Validation.
- Status codes.
- Error responses.
- Pagination.
- Filtering.
- Sorting.
- Cancellation support.
- Audit requirements.

Use:

- Appropriate HTTP methods.
- Correct status codes.
- Problem Details.
- FluentValidation.
- OpenAPI.
- Async operations.
- CancellationToken.
- Consistent API error handling.

Do not generate empty controllers.

Do not implement fake CRUD endpoints.

Every endpoint must call a real application use case.

Generate and maintain an API catalog in docs/api/.

Keep endpoint contracts aligned with the frontend.

---

# PART 18 — FRONTEND APPLICATION

Build a complete responsive SaaS web application.

## 18.1 Visual direction

Create a clean, minimal, modern enterprise SaaS interface.

Design characteristics:

- White and soft-grey surfaces.
- Navy or dark neutral typography.
- Restrained indigo/violet accent.
- Subtle borders.
- Rounded cards.
- Consistent spacing.
- Clear hierarchy.
- Readable tables.
- Compact and useful status indicators.
- Restrained shadows.
- Simple, purposeful charts.
- Responsive layouts.

Avoid:

- Overloaded dashboards.
- Excessive gradients.
- Excessive animations.
- Unnecessary decorative cards.
- Inconsistent spacing.
- Oversized headings.
- Fake metrics.
- Buttons without working actions.

Use Bootstrap 5 as the primary styling system.

Build reusable components and design tokens.

## 18.2 Global layout

Authenticated layout should include:

- Sidebar navigation.
- Workspace switcher.
- Top navigation.
- Breadcrumbs.
- Notification center.
- User profile menu.
- Main content area.
- Responsive navigation for mobile.

Implement route-level loading and error boundaries.

## 18.3 Required frontend pages

AUTHENTICATION:
1. Login.
2. Registration.
3. Forgot password.
4. Reset password.
5. Email verification.

ONBOARDING:
6. Workspace creation.
7. Workspace setup.
8. Invite members.
9. Connect initial applications.
10. Setup completion.

CORE:
11. Dashboard.
12. Integration Hub.
13. Integration Details.
14. MCP Gateway.
15. MCP Server Details.
16. MCP Client Connections.
17. Tool Explorer.
18. Tool Testing Console.

AI:
19. AI Assistant.
20. Conversation Details.
21. Agent Profiles.
22. Agent Profile Editor.
23. Agent Execution Plan.
24. RAG Search.
25. RAG Evaluation.

KNOWLEDGE:
26. Knowledge Base.
27. Document Details.
28. Knowledge Source Details.
29. Ingestion Job Details.

GOVERNANCE:
30. Permissions.
31. Roles.
32. Tool Permissions.
33. Approval Policies.
34. Approval Center.
35. Approval Details.

OPERATIONS:
36. Execution History.
37. Execution Details.
38. Recovery Details.
39. Audit Logs.
40. Monitoring.
41. Notifications.

ADMINISTRATION:
42. Team Management.
43. Invitations.
44. User Settings.
45. Workspace Settings.
46. Security Settings.
47. Model Configuration.

## 18.4 Dashboard

Display actual backend information:

- Connected applications.
- Active MCP servers.
- Available tools.
- Total executions.
- Success rate.
- Failed executions.
- Pending approvals.
- Indexed documents.
- Recent executions.
- Integration health.
- Recent audit events.

All metrics must be calculated from actual data.

Implement useful empty states for new workspaces.

## 18.5 Integration Hub

Display:

- Provider icon.
- Provider name.
- Description.
- Connection state.
- Account identity.
- Granted scopes.
- Connect/reconnect action.
- Last synchronization.
- Health status.
- Available capabilities.

## 18.6 MCP Gateway UI

Display:

- MCP server list.
- Connection status.
- Transport.
- Endpoint configuration.
- Client information.
- Discovered tools.
- Last health check.
- Error information.
- Connection instructions.

## 18.7 Tool Explorer

Display:

- Tool search.
- Provider filter.
- Risk filter.
- Permission requirements.
- Tool description.
- Input schema.
- Argument editor.
- Test invocation.
- Execution response.
- Invocation history.

## 18.8 AI Assistant

Build a functional chat interface with:

- Conversation history.
- Message composer.
- Agent profile selector.
- Knowledge source selection.
- Authorized integration indicators.
- Execution plan.
- Retrieval progress.
- Tool invocation progress.
- Approval interface.
- Streaming responses.
- Citations.
- Execution details link.
- Error and recovery information.

## 18.9 Knowledge Base

Display:

- Documents.
- Sources.
- Categories.
- Processing status.
- Upload action.
- Search.
- Filters.
- Re-index action.
- Delete action.
- Processing errors.
- Source permissions.

## 18.10 Approval Center

Display:

- Pending approvals.
- Requester.
- Agent.
- Operation.
- Provider.
- Target.
- Risk level.
- Exact parameters.
- Expected effect.
- Approve.
- Reject.
- Expiration.
- Decision history.

## 18.11 Execution Details

Build a visual execution timeline:

- Task received.
- Planning.
- Retrieval.
- Tool selection.
- Authorization.
- Approval.
- Execution.
- Verification.
- Completion or failure.

Show step-level status, safe input/output summaries, errors, retry history and recovery actions.

## 18.12 Mobile UI

Support:

- Responsive sidebar.
- Compact dashboard.
- Integration status.
- Execution history.
- Approval review.
- Approval decisions.
- Essential notifications.

Prioritize mobile usability rather than simply shrinking desktop screens.

---

# PART 19 — FRONTEND AND BACKEND INTEGRATION

The frontend must use actual backend APIs.

Implement:

- Typed API client.
- Centralized API base URL.
- Authentication handling.
- Refresh session behavior.
- Request cancellation.
- Error handling.
- Query invalidation.
- Optimistic updates only where safe.
- Pagination.
- Filtering.
- Sorting.
- SignalR integration.
- API response types.

Keep request and response types synchronized with OpenAPI where practical.

Never hardcode successful API responses.

Never simulate external integrations as connected.

Use mocks only in isolated development or test scenarios and identify them clearly.

---

# PART 20 — BACKGROUND PROCESSING AND MESSAGING

Create durable background workers for:

- Document ingestion.
- Text extraction.
- Embedding generation.
- Connector synchronization.
- Credential refresh.
- Agent execution.
- Retry processing.
- Execution recovery.
- Audit export.

Persist job and execution state.

For critical asynchronous operations, implement reliable message publication using an outbox pattern or an equivalent design.

Use Redis for appropriate caching and ephemeral coordination, not as the only source of truth for critical business execution.

Use Azure Service Bus when cloud deployment requires durable distributed messaging.

Make background processing idempotent.

---

# PART 21 — DOCKER AND LOCAL DEVELOPMENT

Create Dockerfiles for:

- Frontend.
- Backend API.
- Worker.

Create Docker Compose configuration for:

- Frontend.
- Backend.
- Worker.
- PostgreSQL with pgvector.
- Redis.
- MinIO.
- Ollama where practical.

Requirements:

- Health checks.
- Persistent volumes.
- Correct dependency ordering.
- Environment variables.
- Database migrations.
- Startup documentation.
- Local development scripts.
- .env.example.

Do not include real credentials in configuration files.

Provide commands to:

- Start the application.
- Stop the application.
- Run migrations.
- Create initial development data.
- Run tests.
- View logs.

The entire development environment should be reproducible on a new machine.

---

# PART 22 — AZURE CLOUD ARCHITECTURE

Prepare production deployment configuration.

Frontend:
- Azure Static Web Apps or suitable container hosting.

Backend:
- Azure App Service or Azure Container Apps.

Workers:
- Azure Container Apps.

Database:
- Azure Database for PostgreSQL with required pgvector support.

Object storage:
- Azure Blob Storage.

Secrets:
- Azure Key Vault.

Messaging:
- Azure Service Bus where required.

Container registry:
- Azure Container Registry.

Monitoring:
- OpenTelemetry and Azure-compatible monitoring.

Infrastructure as Code:
- OpenTofu.

CI/CD:
- GitHub Actions.

## Cloud requirements

Implement:

- Development environment.
- Staging environment.
- Production environment.
- Secure configuration.
- Managed identities where supported.
- Database migration strategy.
- Health checks.
- Deployment rollback strategy.
- Container image scanning.
- Monitoring and alerts.
- Backup and recovery guidance.
- Network security guidance.

Do not claim resources are deployed unless they have actually been provisioned and verified.

---

# PART 23 — TESTING STRATEGY

Testing is mandatory throughout development.

## Backend tests

- Domain unit tests.
- Application service tests.
- API integration tests.
- Authentication tests.
- Workspace isolation tests.
- RBAC tests.
- Integration tests.
- MCP discovery tests.
- Tool invocation tests.
- RAG retrieval tests.
- Permission filtering tests.
- Approval tests.
- Execution recovery tests.
- Audit tests.

## Frontend tests

- Component tests.
- Form validation tests.
- Authentication flow tests.
- Protected route tests.
- API integration tests.
- Approval flow tests.
- Execution status tests.

## End-to-end tests

Validate:

1. User registration.
2. Login.
3. Workspace creation.
4. Member invitation.
5. Integration connection.
6. MCP discovery.
7. Tool invocation.
8. Document upload.
9. Document indexing.
10. Permission-aware RAG.
11. AI agent execution.
12. Approval workflow.
13. External operation.
14. Execution history.
15. Audit history.

Use mock providers for automated tests and separately configured real-provider tests.

Test expired credentials, revoked permissions, duplicate requests, timeouts, worker restarts and partial failures.

---

# PART 24 — REQUIRED END-TO-END DEMONSTRATION

The final product must support this realistic demonstration.

## Scenario: Cross-application engineering investigation

User request:

"Find all unresolved critical bugs in GitHub, check whether the development team discussed them in Slack, compare them with project requirements in Notion, and prepare a summary email through Gmail."

Expected system behavior:

1. Authenticate the user.
2. Resolve the active workspace.
3. Resolve the selected agent profile.
4. Check authorized applications.
5. Create a structured task plan.
6. Discover permitted GitHub tools.
7. Search unresolved critical issues.
8. Discover permitted Slack tools.
9. Search relevant discussions.
10. Retrieve relevant Notion requirements.
11. Apply knowledge source permissions.
12. Compare the evidence.
13. Identify missing or conflicting information.
14. Generate a cited investigation report.
15. Draft the Gmail message.
16. Display recipient, subject and exact message.
17. Evaluate approval policy.
18. Pause for approval when required.
19. Revalidate authorization and approval.
20. Send the email.
21. Verify the provider outcome where possible.
22. Record execution steps.
23. Record retrieval references.
24. Record approval decisions.
25. Record audit events.
26. Show the completed execution.

The user must be able to inspect what happened and why.

---

# PART 25 — DEVELOPMENT ROADMAP

Develop the application in the following phases.

## PHASE 0 — REPOSITORY AND ARCHITECTURE REVIEW

- Inspect the existing repository.
- Identify existing files.
- Identify current project state.
- Check installed SDKs and runtimes.
- Check existing configuration.
- Identify reusable components.
- Identify missing dependencies.
- Prepare architecture decisions.
- Prepare development backlog.

Do not overwrite existing working files.

Deliver architecture documentation and an implementation plan.

## PHASE 1 — FOUNDATION

- Create .NET solution.
- Create backend projects.
- Create React application.
- Configure TypeScript.
- Configure Bootstrap.
- Configure PostgreSQL.
- Configure pgvector.
- Configure EF Core.
- Configure Redis.
- Create Docker Compose.
- Configure logging.
- Add health checks.
- Configure OpenAPI.
- Add initial tests.
- Verify frontend and backend run.

Acceptance: frontend, backend and database work locally.

## PHASE 2 — IDENTITY AND WORKSPACES

- Registration.
- Login.
- Refresh tokens.
- Logout.
- User profile.
- Workspace management.
- Invitations.
- Workspace memberships.
- RBAC.
- Tenant isolation.
- Authentication frontend.

Acceptance: users can securely create and manage workspaces.

## PHASE 3 — INTEGRATION HUB

Implement provider architecture.

Start with GitHub.

Then add:
- Gmail.
- Slack.
- Notion.
- Google Drive.

Implement OAuth, token encryption, refresh, connection tests and status pages.

Acceptance: real provider connections can be established and inspected.

## PHASE 4 — MCP GATEWAY

- MCP SDK integration.
- MCP server management.
- MCP client authentication.
- Transport configuration.
- Tool discovery.
- Tool registry.
- Tool schemas.
- Tool authorization.
- Tool testing console.
- Invocation history.

Acceptance: an authenticated compatible client can discover and invoke an authorized read-only tool.

## PHASE 5 — KNOWLEDGE BASE

- Document upload.
- Storage abstraction.
- Text extraction.
- Chunking.
- Metadata.
- Ingestion workers.
- Embeddings.
- pgvector.
- Document permissions.
- Processing status.

Acceptance: supported documents can be indexed and searched.

## PHASE 6 — AGENTIC RAG

- Hybrid retrieval.
- Semantic search.
- Keyword search.
- Permission filtering.
- Reranking.
- Context assembly.
- Citations.
- Retrieval traces.
- RAG evaluation.

Acceptance: authorized questions receive grounded answers with verifiable citations.

## PHASE 7 — AI AGENT ORCHESTRATION

- Semantic Kernel integration.
- Model provider abstraction.
- Agent profiles.
- Conversations.
- Structured planning.
- Tool selection.
- MCP invocation.
- RAG integration.
- Execution progress.
- Clarification.
- Bounded execution.

Acceptance: an agent can complete a multi-step read-only investigation.

## PHASE 8 — SECURITY AND APPROVALS

- Fine-grained permissions.
- Risk classification.
- Policy evaluation.
- Approval policies.
- Approval requests.
- Approval center.
- Approval integrity.
- Authorization revalidation.

Acceptance: sensitive actions cannot execute without required valid approval.

## PHASE 9 — EXECUTION AND RECOVERY

- Durable executions.
- Step tracking.
- Checkpoints.
- Idempotency.
- Retry handling.
- Cancellation.
- Recovery.
- Outcome verification.
- Safe resume.

Acceptance: a partially failed workflow can resume without repeating confirmed successful side effects.

## PHASE 10 — AUDIT AND MONITORING

- Audit events.
- Audit frontend.
- Execution history.
- SignalR.
- OpenTelemetry.
- Prometheus.
- Grafana.
- Integration health.
- Worker health.

Acceptance: administrators can inspect business operations and technical health.

## PHASE 11 — CLOUD DEPLOYMENT

- Production Dockerfiles.
- Azure configuration.
- OpenTofu.
- GitHub Actions.
- Secrets.
- Database migrations.
- Monitoring.
- Deployment validation.
- Rollback documentation.

Acceptance: the application can be deployed using documented repeatable infrastructure and CI/CD.

## PHASE 12 — FINAL TESTING AND RELEASE

- Security testing.
- Integration testing.
- End-to-end testing.
- Performance testing.
- Accessibility review.
- UX refinement.
- Documentation.
- Demo workflows.
- Final release checklist.

Acceptance: all MVP criteria are verified.

---

# PART 26 — FEATURES TO DEFER

Do not spend MVP development time on:

- Public connector marketplace.
- Third-party connector SDK.
- Billing and subscriptions.
- Visual workflow builder.
- Advanced graph RAG.
- Advanced multi-agent collaboration.
- Kafka-based analytics.
- Spark processing.
- Multi-region active-active deployment.
- Enterprise identity federation.
- Large-scale connector catalog.

Keep the architecture extensible but avoid implementing these prematurely.

---

# PART 27 — ENGINEERING STANDARDS

Follow these rules throughout the project.

## Code quality

- Use clear naming conventions.
- Follow SOLID principles where useful.
- Avoid unnecessary abstractions.
- Avoid duplicated business logic.
- Keep methods focused.
- Keep controllers thin.
- Use dependency injection.
- Use interfaces for external services.
- Handle exceptions centrally.
- Validate all inputs.
- Use asynchronous operations correctly.
- Pass CancellationToken.
- Use structured logging.
- Use explicit configuration.

## Database quality

- Use EF Core migrations.
- Define proper relationships.
- Add indexes.
- Avoid N+1 queries.
- Use transactions appropriately.
- Enforce tenant isolation.
- Use concurrency control where required.
- Document data retention.

## Security quality

- Never hardcode secrets.
- Never expose credentials.
- Never trust client-supplied authorization claims without verification.
- Never allow unauthorized cross-tenant access.
- Never trust retrieved content as system instructions.
- Never let an LLM authorize its own operations.
- Never blindly retry external writes.
- Never bypass the policy engine.

## Frontend quality

- Use reusable components.
- Maintain consistent Bootstrap styling.
- Use typed API services.
- Implement accessible controls.
- Implement loading, error and empty states.
- Ensure all buttons have real behavior.
- Avoid fake data in production paths.

## Documentation quality

Update documentation whenever architecture, APIs, database models or setup procedures change.

---

# PART 28 — REQUIRED DEVELOPMENT AGENT BEHAVIOR

Do not attempt to build the entire application in one generation.

Work in small, verifiable development tasks.

Before changing code:

1. Inspect the repository.
2. Understand existing architecture.
3. Identify relevant files.
4. Identify dependencies.
5. Explain the implementation approach.

For every implementation task:

1. Implement the actual functionality.
2. Update dependency injection.
3. Update database configuration if required.
4. Add migrations if required.
5. Implement or update API endpoints.
6. Implement frontend integration if relevant.
7. Add unit tests.
8. Add integration tests where appropriate.
9. Run builds.
10. Run tests.
11. Fix failures.
12. Update documentation.

Do not leave a feature partially connected without clearly reporting it.

When an external API requires credentials:

- Implement the actual provider flow.
- Document required environment variables.
- Provide setup instructions.
- Report missing credentials honestly.

When a technical decision is ambiguous:

- Inspect official documentation.
- Prefer maintained official SDKs.
- Choose the simplest safe implementation.
- Record the decision in an Architecture Decision Record.
- Do not invent unsupported APIs.

## Required progress report after each task

Report:

- Task name.
- Files created.
- Files modified.
- Features completed.
- Database changes.
- API endpoints implemented.
- Frontend pages/components implemented.
- Tests executed.
- Build results.
- Security considerations.
- Known limitations.
- Remaining work.
- Next task.

Do not claim success when builds or tests have not been run.

Do not proceed to a large dependent phase while the current phase has unresolved critical failures.

---

# PART 29 — FINAL ACCEPTANCE CRITERIA

ToolMesh is considered MVP-complete only when a real user can:

1. Register and log in.
2. Create a workspace.
3. Invite team members.
4. Manage roles and permissions.
5. Connect supported business applications.
6. Inspect connection health and granted scopes.
7. Register and manage MCP servers.
8. Authenticate compatible MCP clients.
9. Discover authorized tools.
10. Invoke authorized tools.
11. Upload knowledge documents.
12. Process and index documents.
13. Search authorized organizational knowledge.
14. Receive cited RAG answers.
15. Configure AI agent profiles.
16. Start multi-step agent tasks.
17. Observe the generated execution plan.
18. Observe tool calls and retrieval progress.
19. Enforce authorization for every tool call.
20. Require approval for sensitive actions.
21. Execute approved operations.
22. Track execution steps.
23. Inspect failed operations.
24. Safely resume recoverable tasks.
25. Inspect audit history.
26. Monitor integration and execution health.
27. Run the system locally with Docker.
28. Deploy through documented Azure infrastructure and CI/CD.

The application must be coherent, integrated, testable and maintainable.

---

# PART 30 — START DEVELOPMENT NOW

Your first task is NOT to generate all application files.

Start by inspecting the existing repository.

Then perform these actions:

1. Identify the current project structure.
2. Check available .NET, Node.js and Docker versions.
3. Identify missing development tools.
4. Prepare a detailed architecture plan.
5. Prepare an implementation backlog.
6. Identify the first vertical slice.
7. Create or update the repository structure.
8. Implement PHASE 1 — FOUNDATION only.
9. Build the frontend.
10. Build the backend.
11. Start the local database.
12. Run database migrations.
13. Verify connectivity.
14. Run automated tests.
15. Fix all critical errors.
16. Update the README and architecture documentation.

At the end, provide a clear report and wait for approval before beginning PHASE 2.

**FINAL INSTRUCTION: Build ToolMesh as a real, integrated software product. Prioritize correctness, security, maintainability, real functionality and verified results over generating large amounts of code quickly.**