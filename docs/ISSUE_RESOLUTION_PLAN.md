# ToolMesh Issue Resolution Plan

Last updated: 2026-11-14

This plan tracks remaining work by dependency and release risk. It is not a
claim that the listed work is complete.

## P0 — Environment and acceptance blockers

1. **Resolve the Rolldown native-binding lock safely**
   - Process Explorer search for the exact binding filename returned 0
     matching handles; process filters showed no `npm` or `node.exe` rows.
     This does not establish that the earlier EPERM was resolved.
   - Inspect Defender Protection history and the binding/directory ACLs while
     reproducing the error. No command was retried after the cause remained
     unproven.
   - Close the owning application/workspace normally; do not terminate an
     unidentified process, disable security software, change broad ACLs, or
     delete `node_modules`.
   - Only after there is evidence the lock is released, rerun frontend install,
     build, lint, tests, and runtime validation.
2. **Restore Docker Desktop Linux-engine operation**
   - Confirm the Linux engine is running and resolve the prior HTTP 500 image
     resolution failure.
   - Run the complete stack, apply migrations, and test PostgreSQL/pgvector,
     Redis, MinIO, worker, API, and optional AI services.
3. **Provide external integration setup locally**
   - Configure provider OAuth apps, redirect URIs, granted scopes, and a stable
     credential-encryption key in an ignored local `.env`.
   - Configure trusted HTTPS certificates and an Azure subscription/permissions
     before live acceptance or deployment.

## P1 — Complete Phase 6

1. Expand the offline RRF dataset and evaluate the actual keyword, pgvector,
   embedding, and TEI services when the local infrastructure is available.
2. Measure the bounded model-assisted evidence-sufficiency check against live
   answer models and adversarial evidence; verify conservative false-positive
   behavior before relying on it for release.
3. Record safe operational timings/counters without retaining raw prompts,
   answers, or excerpts in retrieval traces.
4. Validate ACL behavior and answer generation against live pgvector, embedding,
   and Ollama services.

## P2 — Complete Phases 7–10

1. Implement persisted agent profiles, conversations, multi-step execution,
   progress, and bounded tool selection.
2. Production startup secret validation is implemented and tested; add
   fine-grained policy checks, approval requests, authorization
   revalidation, and integrity-protected approval decisions.
3. Add durable execution steps, idempotency, cancellation, retry, checkpoint,
   recovery, and safe resume behavior.
4. Add auditable business events, administrator-facing audit/execution history,
   SignalR progress, and OpenTelemetry/Prometheus/Grafana monitoring.
5. Add focused backend and frontend tests for each workflow before marking each
   phase complete.

## P3 — Deployment and release acceptance

1. Finish production container configuration, OpenTofu Azure infrastructure,
   secrets handling, CI/CD, migration and rollback procedures.
2. Validate HTTPS, health checks, observability, and deployment in the target
   Azure environment.
3. Complete end-to-end, security, integration, performance, accessibility, and
   regression verification.
4. Update the final release checklist and documentation only from actual test
   evidence.
