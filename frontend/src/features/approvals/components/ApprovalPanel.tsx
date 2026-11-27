import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr'
import { Check, Play, ShieldCheck, X } from 'lucide-react'
import { useEffect, useState, type FormEvent } from 'react'
import type {
  CreateApprovalRequest,
  SaveApprovalPolicyRequest,
  WorkspaceNotification,
} from '../../../shared/types'
import {
  createApprovalRequest,
  decideApprovalRequest,
  executeApprovalRequest,
  listApprovalPolicies,
  listApprovalRequests,
  listApprovalTools,
  saveApprovalPolicy,
} from '../services/approvals'

interface ApprovalPanelProps {
  token: string | null
  workspaceId: string | null
  userId: string | null
  canManage: boolean
  /** Maps workspace member user ids to display names. */
  memberNames?: Record<string, string>
}

export function ApprovalPanel({ token, workspaceId, userId, canManage, memberNames = {} }: ApprovalPanelProps) {
  const nameOf = (id: string) => (id === userId ? 'you' : memberNames[id] ?? 'a former member')
  const queryClient = useQueryClient()
  const [toolName, setToolName] = useState('')
  const [targetResource, setTargetResource] = useState('')
  const [argumentsJson, setArgumentsJson] = useState('{}')
  const [expectedEffect, setExpectedEffect] = useState('')
  const [reason, setReason] = useState('')
  const [policyName, setPolicyName] = useState('')
  const [policyProvider, setPolicyProvider] = useState('')
  const [policyOperation, setPolicyOperation] = useState('')
  const [policyRisk, setPolicyRisk] = useState('High')
  const [realtimeStatus, setRealtimeStatus] = useState<'connecting' | 'connected' | 'reconnecting' | 'polling'>('polling')

  useEffect(() => {
    if (!token || !workspaceId) {
      setRealtimeStatus('polling')
      return
    }

    setRealtimeStatus('connecting')
    let isActive = true
    const connection = new HubConnectionBuilder()
      .withUrl('/hubs/agent-executions', { accessTokenFactory: () => token })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build()
    const refreshRequests = () => {
      void queryClient.invalidateQueries({
        queryKey: ['approvals', 'requests', token, workspaceId],
      })
    }
    const handleNotification = (notification: WorkspaceNotification) => {
      if (notification.workspaceId === workspaceId && notification.eventType === 'ApprovalRequest') {
        refreshRequests()
      }
    }
    const joinWorkspace = () => connection.invoke('JoinWorkspace', workspaceId)

    connection.on('WorkspaceNotificationUpdated', handleNotification)
    connection.onreconnecting(() => {
      if (isActive) setRealtimeStatus('reconnecting')
    })
    connection.onclose(() => {
      if (isActive) setRealtimeStatus('polling')
    })
    connection.onreconnected(() => {
      void joinWorkspace()
        .then(() => {
          if (isActive) {
            setRealtimeStatus('connected')
            refreshRequests()
          }
        })
        .catch(() => {
          if (isActive) setRealtimeStatus('polling')
        })
    })
    void connection.start()
      .then(joinWorkspace)
      .then(() => {
        if (isActive) setRealtimeStatus('connected')
      })
      .catch(() => {
        if (isActive) setRealtimeStatus('polling')
      })

    return () => {
      isActive = false
      connection.off('WorkspaceNotificationUpdated', handleNotification)
      void connection.stop()
    }
  }, [queryClient, token, workspaceId])

  const policies = useQuery({
    queryKey: ['approvals', 'policies', token, workspaceId],
    queryFn: ({ signal }) => listApprovalPolicies(token ?? '', workspaceId ?? '', signal),
    enabled: Boolean(token && workspaceId),
  })
  const requests = useQuery({
    queryKey: ['approvals', 'requests', token, workspaceId],
    queryFn: ({ signal }) => listApprovalRequests(token ?? '', workspaceId ?? '', signal),
    enabled: Boolean(token && workspaceId),
    refetchInterval: 10_000,
  })
  const tools = useQuery({
    queryKey: ['approvals', 'tools', token, workspaceId],
    queryFn: ({ signal }) => listApprovalTools(token ?? '', workspaceId ?? '', signal),
    enabled: Boolean(token && workspaceId),
    // Tool classification changes on the MCP page; always show the current list here.
    refetchOnMount: 'always',
  })

  const refreshApprovalData = async () => {
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ['approvals', 'policies', token, workspaceId] }),
      queryClient.invalidateQueries({ queryKey: ['approvals', 'requests', token, workspaceId] }),
    ])
  }
  const savePolicy = useMutation({
    mutationFn: (request: SaveApprovalPolicyRequest) =>
      saveApprovalPolicy(token ?? '', workspaceId ?? '', request),
    onSuccess: async () => {
      setPolicyName('')
      setPolicyProvider('')
      setPolicyOperation('')
      await refreshApprovalData()
    },
  })
  const createRequest = useMutation({
    mutationFn: (request: CreateApprovalRequest) =>
      createApprovalRequest(token ?? '', workspaceId ?? '', request),
    onSuccess: async () => {
      setTargetResource('')
      setArgumentsJson('{}')
      setExpectedEffect('')
      setReason('')
      await refreshApprovalData()
    },
  })
  const decide = useMutation({
    mutationFn: ({
      requestId,
      decision,
    }: {
      requestId: string
      decision: 'Approved' | 'Rejected'
    }) => decideApprovalRequest(token ?? '', workspaceId ?? '', requestId, decision),
    onSuccess: refreshApprovalData,
  })
  const execute = useMutation({
    mutationFn: (requestId: string) =>
      executeApprovalRequest(token ?? '', workspaceId ?? '', requestId),
    onSuccess: refreshApprovalData,
  })

  if (!workspaceId) {
    return <p className="empty-state">Create a workspace before managing approvals.</p>
  }

  const writableTools = (tools.data ?? []).filter(
    (tool) => tool.enabled && tool.riskLevel !== 'ReadOnly',
  )
  const selectedTool = writableTools.find((tool) => tool.toolName === toolName)
  const requestError = createRequest.error ?? savePolicy.error ?? decide.error ?? execute.error

  const submitPolicy = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (!policyName.trim() || !policyProvider.trim() || !policyOperation.trim()) return
    savePolicy.mutate({
      name: policyName.trim(),
      provider: policyProvider.trim(),
      operation: policyOperation.trim(),
      minimumRiskLevel: policyRisk,
      isEnabled: true,
    })
  }

  const submitRequest = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (!selectedTool || !targetResource.trim() || !expectedEffect.trim() || !reason.trim()) return
    createRequest.mutate({
      provider: selectedTool.provider,
      operation: selectedTool.toolName,
      toolIdentifier: selectedTool.toolName,
      targetResource: targetResource.trim(),
      riskLevel: approvalRisk(selectedTool.riskLevel),
      argumentsJson,
      expectedEffect: expectedEffect.trim(),
      reason: reason.trim(),
    })
  }

  return (
    <section className="integration-list mb-4" aria-labelledby="approvals-heading">
      <div className="d-flex align-items-center gap-2 mb-3">
        <ShieldCheck size={19} aria-hidden="true" />
        <h3 id="approvals-heading" className="mb-0">Human approvals</h3>
      </div>

      {policies.isError || requests.isError || tools.isError ? (
        <p className="text-danger" role="alert">Approval data could not be loaded.</p>
      ) : null}
      {requestError ? (
        <p className="text-danger" role="alert">{requestError.message}</p>
      ) : null}
      <p className="small text-muted" aria-live="polite">
        {realtimeStatus === 'connected'
          ? 'Live approval updates connected.'
          : realtimeStatus === 'connecting'
            ? 'Connecting to live approval updates.'
            : realtimeStatus === 'reconnecting'
              ? 'Reconnecting to live approval updates.'
              : 'Live updates unavailable; approvals refresh automatically.'}
      </p>

      {canManage ? (
        <div className="card card-body mb-3">
          <h4 className="h6">Approval policy</h4>
          <form className="row g-2" onSubmit={submitPolicy}>
            <div className="col-12">
              <label className="form-label" htmlFor="approval-policy-tool">Discovered tool</label>
              <select
                id="approval-policy-tool"
                className="form-select"
                value=""
                onChange={(event) => {
                  const picked = (tools.data ?? []).find((tool) => tool.id === event.currentTarget.value)
                  if (!picked) return
                  setPolicyProvider(picked.provider)
                  setPolicyOperation(picked.toolName)
                  if (!policyName.trim()) setPolicyName(`Approve ${picked.toolName.split('__').pop()}`)
                }}
              >
                <option value="">Pick a discovered MCP tool to fill in provider and operation…</option>
                {(tools.data ?? []).map((tool) => (
                  <option key={tool.id} value={tool.id}>
                    {tool.provider} · {tool.toolName.split('__').pop()} ({tool.riskLevel}{tool.enabled ? '' : ', disabled'})
                  </option>
                ))}
              </select>
            </div>
            <div className="col-md-3">
              <label className="form-label" htmlFor="approval-policy-name">Name</label>
              <input
                id="approval-policy-name"
                className="form-control"
                maxLength={120}
                required
                value={policyName}
                onChange={(event) => setPolicyName(event.currentTarget.value)}
              />
            </div>
            <div className="col-md-3">
              <label className="form-label" htmlFor="approval-policy-provider">Provider</label>
              <input
                id="approval-policy-provider"
                className="form-control"
                maxLength={80}
                required
                placeholder="github"
                value={policyProvider}
                onChange={(event) => setPolicyProvider(event.currentTarget.value)}
              />
            </div>
            <div className="col-md-3">
              <label className="form-label" htmlFor="approval-policy-operation">Operation</label>
              <input
                id="approval-policy-operation"
                className="form-control"
                maxLength={80}
                required
                placeholder="repository.update"
                value={policyOperation}
                onChange={(event) => setPolicyOperation(event.currentTarget.value)}
              />
            </div>
            <div className="col-md-2">
              <label className="form-label" htmlFor="approval-policy-risk">Minimum risk</label>
              <select
                id="approval-policy-risk"
                className="form-select"
                value={policyRisk}
                onChange={(event) => setPolicyRisk(event.currentTarget.value)}
              >
                {['Low', 'Medium', 'High', 'Critical'].map((risk) => (
                  <option key={risk} value={risk}>{risk}</option>
                ))}
              </select>
            </div>
            <div className="col-md-1 d-flex align-items-end">
              <button type="submit" className="btn btn-primary w-100" disabled={savePolicy.isPending}>
                Save
              </button>
            </div>
          </form>
          <ul className="list-group list-group-flush mt-3">
            {(policies.data ?? []).map((policy) => (
              <li className="list-group-item px-0 py-2 d-flex justify-content-between gap-2" key={policy.id}>
                <span>{policy.name}: {policy.provider}/{policy.operation} · {policy.minimumRiskLevel}+</span>
                <span className={`badge ${policy.isEnabled ? 'text-bg-success' : 'text-bg-secondary'}`}>
                  {policy.isEnabled ? 'Enabled' : 'Disabled'}
                </span>
              </li>
            ))}
          </ul>
        </div>
      ) : null}

      <details className="card card-body mb-3">
        <summary className="fw-semibold">Request approval for an MCP operation</summary>
        <form className="row g-2 mt-2" onSubmit={submitRequest}>
          <div className="col-md-6">
            <label className="form-label" htmlFor="approval-tool">Tool</label>
            <select
              id="approval-tool"
              className="form-select"
              value={toolName}
              onChange={(event) => setToolName(event.currentTarget.value)}
              required
            >
              <option value="">Select an enabled write tool</option>
              {writableTools.map((tool) => (
                <option key={tool.id} value={tool.toolName}>
                  {tool.provider} · {tool.toolName} · {tool.riskLevel}
                </option>
              ))}
            </select>
          </div>
          <div className="col-md-6">
            <label className="form-label" htmlFor="approval-target">Target resource</label>
            <input
              id="approval-target"
              className="form-control"
              maxLength={500}
              required
              value={targetResource}
              onChange={(event) => setTargetResource(event.currentTarget.value)}
            />
          </div>
          <div className="col-12">
            <label className="form-label" htmlFor="approval-arguments">Operation arguments (JSON)</label>
            <textarea
              id="approval-arguments"
              className="form-control font-monospace"
              rows={3}
              maxLength={10_000}
              required
              value={argumentsJson}
              onChange={(event) => setArgumentsJson(event.currentTarget.value)}
            />
          </div>
          <div className="col-md-6">
            <label className="form-label" htmlFor="approval-effect">Expected effect</label>
            <input
              id="approval-effect"
              className="form-control"
              maxLength={1_000}
              required
              value={expectedEffect}
              onChange={(event) => setExpectedEffect(event.currentTarget.value)}
            />
          </div>
          <div className="col-md-6">
            <label className="form-label" htmlFor="approval-reason">Reason</label>
            <input
              id="approval-reason"
              className="form-control"
              maxLength={1_000}
              required
              value={reason}
              onChange={(event) => setReason(event.currentTarget.value)}
            />
          </div>
          <div className="col-12">
            <button type="submit" className="btn btn-outline-primary" disabled={!selectedTool || createRequest.isPending}>
              Submit request
            </button>
          </div>
        </form>
      </details>

      <div className="d-grid gap-2">
        {(requests.data ?? []).map((request) => (
          <article className="card card-body" key={request.id}>
            <div className="d-flex flex-wrap justify-content-between align-items-start gap-2">
              <div>
                <h4 className="h6 mb-1">{request.toolIdentifier} · {request.targetResource}</h4>
                <p className="small text-secondary mb-1">
                  Requested by {nameOf(request.requestedByUserId)} · {request.provider} · risk{' '}
                  <span className={`badge ${request.riskLevel === 'Critical' || request.riskLevel === 'High' ? 'text-bg-danger' : 'text-bg-secondary'}`}>{request.riskLevel}</span>
                </p>
                <p className="small text-secondary mb-1">
                  Requested {new Date(request.createdAtUtc).toLocaleString()} · expires {new Date(request.expiresAtUtc).toLocaleString()}
                </p>
              </div>
              <span className={`badge ${request.status === 'Pending' ? 'text-bg-warning' : 'text-bg-secondary'}`}>
                {request.status}
              </span>
            </div>
            {request.status === 'UnknownOutcome' ? (
              <p className="small text-danger mt-2 mb-0" role="alert">
                The provider outcome could not be confirmed. This operation will not be retried automatically.
              </p>
            ) : null}
            <p className="mb-1">{request.expectedEffect}</p>
            <p className="small text-secondary mb-2">{request.reason}</p>
            <details>
              <summary className="small">Redacted operation details</summary>
              <pre className="small bg-light p-2 mt-2 mb-0 overflow-auto">{request.argumentsRedacted}</pre>
            </details>
            {request.decisions.map((decision) => (
              <p className="small mb-0 mt-2" key={decision.id}>
                {decision.decision} by {nameOf(decision.decidedByUserId)}
                {decision.comment ? ` — ${decision.comment}` : ''}
              </p>
            ))}
            {request.status === 'Approved' && request.requestedByUserId === userId ? (
              <button
                type="button"
                className="btn btn-sm btn-primary align-self-start mt-3"
                disabled={execute.isPending}
                onClick={() => execute.mutate(request.id)}
              >
                <Play size={15} aria-hidden="true" /> Execute approved operation
              </button>
            ) : null}
            {canManage && request.status === 'Pending' ? (
              <div className="d-flex gap-2 mt-3">
                <button
                  type="button"
                  className="btn btn-sm btn-success"
                  disabled={decide.isPending}
                  onClick={() => decide.mutate({ requestId: request.id, decision: 'Approved' })}
                >
                  <Check size={15} aria-hidden="true" /> Approve
                </button>
                <button
                  type="button"
                  className="btn btn-sm btn-outline-danger"
                  disabled={decide.isPending}
                  onClick={() => decide.mutate({ requestId: request.id, decision: 'Rejected' })}
                >
                  <X size={15} aria-hidden="true" /> Reject
                </button>
              </div>
            ) : null}
          </article>
        ))}
        {!requests.isLoading && !requests.data?.length ? (
          <p className="small text-secondary mb-0">No approval requests yet.</p>
        ) : null}
      </div>
    </section>
  )
}

function approvalRisk(mcpRisk: string): string {
  switch (mcpRisk) {
    case 'LowRiskWrite':
      return 'Low'
    case 'SensitiveWrite':
      return 'High'
    case 'Destructive':
      return 'Critical'
    default:
      return mcpRisk
  }
}
