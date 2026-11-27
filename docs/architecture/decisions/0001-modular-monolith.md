# ADR 0001: Start with a modular monolith

- Status: Accepted
- Date: 2026-11-13

## Context

ToolMesh combines identity, integrations, MCP, retrieval, agent execution,
approvals, and audit. Early microservices would add distributed failure modes
before module boundaries and load profiles are known.

## Decision

Use separate .NET projects for Domain, Application, Infrastructure, API,
Workers, and tests. Deploy the API and worker independently while sharing the
application and infrastructure modules. Keep business-module dependencies
inward and extract services only when evidence justifies it.

## Consequences

- Local development and transactions remain straightforward.
- Module boundaries can be enforced in project references and tests.
- Worker workloads can scale independently without prematurely splitting the
  business domain.
