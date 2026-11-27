# Integrity Review

## Round 1 — 2026-11-14

**Verdict: CHANGES NEEDED**

- **MCP-001 — Blocking — Open**
  - **Location:** `backend/ToolMesh.API/Controllers/McpGateway/ToolMeshMcpTools.cs:32`
  - **Evidence:** The MCP tool reads only the literal `"sub"` claim, and the tests construct an untransformed `ClaimsPrincipal` with that exact claim. The API uses the default `AddJwtBearer` claim mapping, which maps JWT `sub` to `ClaimTypes.NameIdentifier`; therefore a valid bearer token produced by the application's JWT service can authenticate the MCP request while the tool fails to identify its user. All real workspace-summary calls consequently fail the tool's identity check before authorization. Update claim extraction to handle the claim type actually exposed by the bearer handler (or explicitly configure claim mapping consistently), and cover that bearer-token claim shape in a test.

## Round 2 — 2026-11-14

**Verdict: PASS**

- **MCP-001 — Blocking — Resolved**
  - **Location:** `backend/ToolMesh.API/Controllers/McpGateway/ToolMeshMcpTools.cs:32`; `backend/ToolMesh.Tests/McpGatewayToolTests.cs:70`
  - **Evidence:** Claim extraction now accepts either the literal `"sub"` or mapped `ClaimTypes.NameIdentifier`. The positive member test constructs an authenticated principal with the mapped claim, exercising the previously unsupported shape. Workspace ownership and membership authorization remain enforced after identity parsing.

## Round 3 — 2026-11-14

**Verdict: CHANGES NEEDED**

- **MCP-001 — Blocking — Resolved**
  - **Location:** `backend/ToolMesh.API/Controllers/McpGateway/ToolMeshMcpTools.cs:32`; `backend/ToolMesh.Tests/McpGatewayToolTests.cs:70`
  - **Evidence:** The mapped `ClaimTypes.NameIdentifier` shape remains handled and covered by the positive tool test.
- **MCP-002 — Blocking — Open**
  - **Location:** `backend/ToolMesh.API/Program.cs:78-85`; `backend/ToolMesh.Tests/McpClientEndpointAuthenticationTests.cs:131-139`
  - **Evidence / required fix:** The HTTP middleware rejects the request only after the client has sent it. The HTTP test itself attaches the reusable Basic credentials before sending its request and then asserts a 400 response. An observer on an exposed plaintext HTTP path can therefore capture those credentials even though authentication is never reached. The gate is not sufficient to prevent credential disclosure on direct HTTP or on a TLS-terminating ingress that forwards the Authorization header to the API over HTTP. Do not expose a plaintext path for credential-bearing MCP requests: require TLS on the listener/network path carrying them, or otherwise ensure the MCP request cannot reach the API over an unprotected transport; retain the gate as defense in depth.
- **MCP-003 — Blocking — Open**
  - **Location:** `backend/ToolMesh.API/Program.cs:81`; `docs/DEVELOPMENT_PROGRESS.md:260`
  - **Evidence / required fix:** The documentation says TLS may terminate at a trusted ingress, but the app does not configure forwarded-header processing. A normal ingress forwarding the request to the API over HTTP leaves `Request.IsHttps` false, so this gate rejects valid ingress traffic with 400. Either support forwarded HTTPS only from explicitly trusted proxies (and require the proxy to overwrite client-supplied forwarding headers), with a protected proxy-to-app hop, or document and require HTTPS through to the API instead of claiming ingress termination is supported.

The application’s configured Serilog request logging does not log request headers by default, and the MCP authentication failure messages are static rather than credential-bearing. No credential leak into application logs was established in the reviewed code. External proxy/logging configuration was outside this repository review.

## Round 4 — 2026-11-14

**Verdict: PASS**

- **MCP-001 — Blocking — Resolved**
  - **Location:** `backend/ToolMesh.API/Controllers/McpGateway/ToolMeshMcpTools.cs:32`; `backend/ToolMesh.Tests/McpGatewayToolTests.cs:70`
  - **Evidence:** Mapped `ClaimTypes.NameIdentifier` and literal `sub` continue to be accepted, with the mapped claim shape covered by the tool test.
- **MCP-002 — Blocking — Resolved**
  - **Location:** `backend/ToolMesh.API/Program.cs:81`; `backend/ToolMesh.Tests/McpClientEndpointAuthenticationTests.cs:131-139`
  - **Evidence:** `/mcp` rejects non-HTTPS requests before authentication. The HTTP rejection test sends no Authorization header, while the registered-client Basic-auth cases and official SDK round-trip use `https://localhost/mcp`. The remaining client-misconfiguration risk (a client sending Basic credentials over HTTP) is addressed by the explicit contract requiring end-to-end HTTPS; an application-side rejection cannot retract credentials already sent over plaintext.
- **MCP-003 — Blocking — Resolved**
  - **Location:** `backend/ToolMesh.API/Program.cs:81`; `docs/DEVELOPMENT_PROGRESS.md:258-277`
  - **Evidence:** Documentation now requires HTTPS through to the API, states forwarded HTTPS from TLS-terminating ingress is not supported, and explicitly says Compose exposes only HTTP so `/mcp` remains unavailable there until an HTTPS listener is configured. This avoids claiming support for a proxy scheme the API does not trust or process.

**Note:** Compose’s HTTP-only default means this bounded change does not provide an immediately usable MCP deployment through Compose. The limitation is explicit and fail-closed rather than a security-contract defect; enable an end-to-end HTTPS listener before using `/mcp`.
