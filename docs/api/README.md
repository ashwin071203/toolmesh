# API Catalog

All application APIs are versioned under `/api/v1/`. OpenAPI is available at
`/openapi/v1.json` in Development.

| Method | Route | Purpose | Authentication |
|---|---|---|---|
| GET | `/api/v1/health/live` | Process liveness; does not query dependencies | None |
| GET | `/api/v1/health/ready` | PostgreSQL and Redis readiness | None; expose only on trusted deployment networks |
| GET | `/api/v1/integrations/catalog` | List supported providers and whether each provider is configured | Authenticated |
| GET | `/api/v1/integrations/{workspaceId}` | List integrations scoped to a workspace | Workspace member |
| POST | `/api/v1/integrations/{workspaceId}/{provider}/authorization` | Start OAuth for a configured provider (`GitHub`, `Gmail`, `Slack`, `Notion`, or `GoogleDrive`) | Workspace owner or administrator |
| GET | `/api/v1/integrations/{provider}/callback` | Validate one-time state, exchange the authorization code, verify provider identity, and store encrypted credentials | Provider OAuth callback; state-bound |
| POST | `/api/v1/integrations/{workspaceId}/{connectionId}/health` | Refresh a near-expiry token if possible, then recheck provider credentials and account health | Workspace owner or administrator |
| DELETE | `/api/v1/integrations/{workspaceId}/{connectionId}` | Disconnect and remove a workspace integration | Workspace owner or administrator |
| GET | `/api/v1/mcp/workspaces/{workspaceId}/servers` | List workspace MCP server registrations | Workspace member |
| POST | `/api/v1/mcp/workspaces/{workspaceId}/servers` | Register or update a workspace MCP server | Workspace owner or administrator |
| GET | `/api/v1/mcp/workspaces/{workspaceId}/clients` | List workspace MCP clients without returning credentials | Workspace member |
| POST | `/api/v1/mcp/workspaces/{workspaceId}/clients` | Register a client and return its generated secret once | Workspace owner or administrator |
| POST | `/api/v1/mcp/workspaces/{workspaceId}/clients/{clientId}/credentials/rotate` | Revoke existing client credentials and return a replacement secret once | Workspace owner or administrator |
| DELETE | `/api/v1/mcp/workspaces/{workspaceId}/clients/{clientId}` | Revoke a client and all of its credentials | Workspace owner or administrator |
| GET | `/api/v1/mcp/workspaces/{workspaceId}/tools` | List enabled workspace tools | Workspace member |
| GET | `/api/v1/mcp/workspaces/{workspaceId}/discovery-runs` | List paginated MCP server discovery history | Workspace owner or administrator |
| POST | `/api/v1/mcp/workspaces/{workspaceId}/clients/{clientId}/tools/{toolName}/invoke` | Invoke an authorized read-only tool | Workspace member |
| POST | `/api/v1/workspaces/{workspaceId}/knowledge/documents` | Upload a supported document and enqueue durable indexing | Workspace member with a write-capable role |
| GET | `/api/v1/workspaces/{workspaceId}/knowledge/documents?page={page}&pageSize={pageSize}&category={category}` | List authorized documents with bounded pagination and optional category filtering | Workspace member |
| GET | `/api/v1/workspaces/{workspaceId}/knowledge/sources` | List connected knowledge sources visible to the caller | Workspace member |
| POST | `/api/v1/workspaces/{workspaceId}/knowledge/sources` | Register a Notion page for asynchronous synchronization; body: `{ "pageId": "..." }` | Workspace owner or administrator |
| POST | `/api/v1/workspaces/{workspaceId}/knowledge/sources/{sourceId}/sync` | Queue an immediate sync of a registered page | Workspace owner or administrator |
| DELETE | `/api/v1/workspaces/{workspaceId}/knowledge/sources/{sourceId}` | Disable a source and exclude its documents from search | Workspace owner or administrator |
| POST | `/api/v1/workspaces/{workspaceId}/knowledge/documents/{documentId}/reindex` | Queue safe re-indexing of a document | Workspace member with write access |
| DELETE | `/api/v1/workspaces/{workspaceId}/knowledge/documents/{documentId}` | Delete document metadata, chunks, queued work, and private object | Workspace member with write access |
| GET | `/api/v1/workspaces/{workspaceId}/knowledge/search?query={query}&limit={limit}&category={category}` | Hybrid keyword and vector search with workspace and document-ACL filters; results include citation source metadata | Workspace member |
| POST | `/api/v1/workspaces/{workspaceId}/knowledge/answers` | Generate an answer from authorized hybrid-search evidence and return resolved citations; body: `{ "question": "..." }` | Workspace member |
| GET | `/api/v1/workspaces/{workspaceId}/knowledge/traces?limit={limit}` | List the caller's recent retrieval status and citation references (no raw prompts, answers, or excerpts); limit 1–50 | Current workspace member |

Readiness returns `200` when all tagged dependencies are healthy and `503`
otherwise. The body contains dependency status and a safe description only.
Both endpoints support request cancellation.

The provider catalog marks OAuth as unavailable when the required provider
credentials and redirect URI are not configured. Authorization requests
return `{ "authorizationUrl": "..." }`. Callbacks redirect to the configured
frontend URL with `integration` and `status` query values (`connected`,
`denied`, or `failed`). OAuth client secrets are never returned to the
frontend.

The external MCP endpoint is `POST /mcp` over HTTPS and uses HTTP Basic
authentication with a registered MCP client ID and secret. The client must
have both `workspace:read` and `tool:invoke`; a normal user JWT is not accepted
on this endpoint. Registration and credential rotation return a secret once,
so clients should store it securely. Revocation invalidates all client
credentials.
Integration records include access- and refresh-token expiration timestamps
when the provider supplies them. The health endpoint rotates expiring tokens
within five minutes of their expiration; a rejected refresh requires
reauthorization. GitHub and Google use PKCE; Slack uses PKCE and requires an
HTTPS redirect URI; Notion uses its documented OAuth flow. Gmail and Google
Drive use separate connections and least-privilege read-only scopes.

Knowledge uploads are multipart form data with `file`, optional `category`
(`General`, `Policies`, `Runbooks`, `Technical`, or `Reference`), and optional
`isPrivate` fields. The accepted formats are UTF-8 `.txt`/`.md`, PDF, and DOCX,
up to 10 MiB. Successful uploads return `202 Accepted`; processing is durable
and asynchronous. Documents with the same workspace and filename receive
increasing versions. A new version becomes current only after successful
indexing. Private documents are visible only to their uploader and workspace
administrators; all other access is filtered in database retrieval queries.
Notion-sourced documents are always private to the integration owner, including
against other workspace administrators. Removing the integration, disconnecting
the source, or losing provider access disables the source and excludes its
indexed content from document retrieval and search. Source synchronization is
implemented for registered Notion pages, public GitHub repositories, Gmail
messages, Google Drive files, and accessible Slack public channels. Existing
Slack and Google Drive connections must reauthorize after the requested
read-only scopes change.
Use `GET .../knowledge/search` for workspace-, category-, and ACL-filtered
hybrid keyword/vector search. Each result includes `sourceType`, `sourceId`,
and `sourceUri` (when one exists) in addition to its document, chunk, and
excerpt, so clients can render a verifiable citation. The API and worker call
the local Sentence-Transformers inference service at
`Knowledge:Embeddings:Endpoint`.
Hybrid results use weighted reciprocal-rank fusion rather than mixing
incomparable raw keyword and vector scores. Candidate multiplier, rank constant,
and keyword/semantic weights are configurable under `Knowledge:Retrieval`;
the API validates bounds at startup. When the initial result set is sparse, the
configured Ollama model may suggest at most two short query refinements; every
refined search repeats the workspace and document/source authorization checks.
The refinement count and minimum initial result threshold are configurable.
Optional cross-encoder reranking uses the Hugging Face Text Embeddings
Inference `/rerank` endpoint and is disabled by default. To enable it locally,
set `Knowledge__Retrieval__EnableReranking=true` and
`Knowledge__Reranking__Endpoint=http://reranker:80/`, then start the stack with
`docker compose --profile reranker up -d`. Configure the endpoint for the
deployment. Reranking failures return service-unavailable errors rather than
silently reverting to lower-ranked results.
`POST .../knowledge/answers` accepts a question of 2–200 characters, retrieves
at most eight authorized passages, and uses the configured local Ollama model.
The response contains the answer, an `isGrounded` flag, and citations resolved
from those retrieval results; if no evidence is found, the model is not called
and the response reports insufficient evidence. The model may also return the
same ungrounded result when retrieved evidence is insufficient. Ollama is
optional in Compose:
set `Knowledge__Chat__Endpoint` and `Knowledge__Chat__Model`, start the `ai`
profile, and pull the configured model before using answer generation. Model
failure returns `503 Service Unavailable`; it is not replaced with a canned
successful answer. `isGrounded` currently means every non-empty answer
sentence includes a resolved citation ID; this syntactic check is not an
independent semantic entailment evaluation.

Each response includes a trace ID. The retrieval trace stores the workspace,
user, result status, and retrieved citation IDs with document/source/chunk
references; raw questions, answers, and evidence excerpts are not stored.
Original files remain in the private MinIO bucket named by
`Storage:Minio:Bucket`; database records keep the object key, checksum and
processing state, never a public object URL.
