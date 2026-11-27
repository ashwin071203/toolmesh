import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr'
import { Bot, MessageSquare, Play, Plus, Send, Trash2 } from 'lucide-react'
import { useEffect, useRef, useState, type FormEvent } from 'react'
import type {
  AgentConversationDetail,
  AgentExecutionResponseChunk,
  AgentExecutionStatusUpdate,
  AgentProfile,
  AgentToolOption,
  KnowledgeSource,
  SaveAgentProfileRequest,
} from '../../../shared/types'
import {
  createAgentConversation,
  deleteAgentConversation,
  deleteAgentProfile,
  getAgentConversation,
  listAgentConversations,
  listAgentProfiles,
  listAgentTools,
  saveAgentProfile,
  sendAgentMessage,
  resumeAgentExecution,
} from '../services/agents'
import { listKnowledgeSources } from '../../knowledge/services/knowledge'
import '../agents.css'

interface AgentPanelProps {
  token: string | null
  workspaceId: string | null
  canManage: boolean
}

export function AgentPanel({ token, workspaceId, canManage }: AgentPanelProps) {
  const queryClient = useQueryClient()
  const [selectedConversationId, setSelectedConversationId] = useState<string | null>(null)
  const [selectedProfileId, setSelectedProfileId] = useState('')
  const [editingProfileId, setEditingProfileId] = useState<string | null>(null)
  const [showProfileEditor, setShowProfileEditor] = useState(false)
  const [message, setMessage] = useState('')
  const [streamedResponses, setStreamedResponses] = useState<Record<string, string>>({})
  const [realtimeStatus, setRealtimeStatus] = useState<'connecting' | 'connected' | 'reconnecting' | 'polling'>('polling')
  const sendController = useRef<AbortController | null>(null)

  useEffect(() => {
    setStreamedResponses({})
  }, [workspaceId])

  useEffect(() => {
    if (!token || !workspaceId) {
      setRealtimeStatus('polling')
      return
    }

    let isActive = true
    const connection = new HubConnectionBuilder()
      .withUrl('/hubs/agent-executions', { accessTokenFactory: () => token })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build()
    const refreshExecutions = () => {
      void queryClient.invalidateQueries({ queryKey: ['agents', 'conversations', token, workspaceId] })
      void queryClient.invalidateQueries({ queryKey: ['agents', 'conversation', token, workspaceId] })
    }
    const handleExecutionUpdate = (update: AgentExecutionStatusUpdate) => {
      if (update.workspaceId === workspaceId) refreshExecutions()
    }
    const handleResponseChunk = (chunk: AgentExecutionResponseChunk) => {
      if (chunk.workspaceId !== workspaceId || !chunk.content) return

      setStreamedResponses((current) => ({
        ...current,
        [chunk.executionId]: `${current[chunk.executionId] ?? ''}${chunk.content}`.slice(0, 12_000),
      }))
    }

    connection.on('ExecutionUpdated', handleExecutionUpdate)
    connection.on('AssistantResponseChunk', handleResponseChunk)
    connection.onreconnecting(() => {
      if (isActive) setRealtimeStatus('reconnecting')
    })
    connection.onclose(() => {
      if (isActive) setRealtimeStatus('polling')
    })
    const joinWorkspace = async () => {
      await connection.invoke('JoinWorkspace', workspaceId)
    }
    connection.onreconnected(() => {
      if (isActive) {
        void joinWorkspace()
          .then(() => {
            if (isActive) {
              setRealtimeStatus('connected')
              refreshExecutions()
            }
          })
          .catch(() => {
            if (isActive) setRealtimeStatus('polling')
          })
      }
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
      connection.off('ExecutionUpdated', handleExecutionUpdate)
      connection.off('AssistantResponseChunk', handleResponseChunk)
      void connection.stop()
    }
  }, [queryClient, token, workspaceId])

  const profiles = useQuery({
    queryKey: ['agents', 'profiles', token, workspaceId],
    queryFn: ({ signal }) => listAgentProfiles(token ?? '', workspaceId ?? '', signal),
    enabled: Boolean(token && workspaceId),
  })
  const tools = useQuery({
    queryKey: ['agents', 'tools', token, workspaceId],
    queryFn: ({ signal }) => listAgentTools(token ?? '', workspaceId ?? '', signal),
    enabled: Boolean(token && workspaceId && canManage),
  })
  const knowledgeSources = useQuery({
    queryKey: ['knowledge', 'sources', token, workspaceId],
    queryFn: ({ signal }) => listKnowledgeSources(token ?? '', workspaceId ?? '', signal),
    enabled: Boolean(token && workspaceId && canManage),
  })
  const conversations = useQuery({
    queryKey: ['agents', 'conversations', token, workspaceId],
    queryFn: ({ signal }) => listAgentConversations(token ?? '', workspaceId ?? '', signal),
    enabled: Boolean(token && workspaceId),
  })

  const conversationId =
    selectedConversationId &&
    conversations.data?.some((conversation) => conversation.id === selectedConversationId)
      ? selectedConversationId
      : (conversations.data?.[0]?.id ?? null)
  const conversation = useQuery({
    queryKey: ['agents', 'conversation', token, workspaceId, conversationId],
    queryFn: ({ signal }) =>
      getAgentConversation(token ?? '', workspaceId ?? '', conversationId ?? '', signal),
    enabled: Boolean(token && workspaceId && conversationId),
    refetchInterval: (query) =>
      query.state.data?.conversation.activeExecutionId && realtimeStatus !== 'connected'
        ? 1_500
        : false,
  })

  const invalidateAgentQueries = async () => {
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ['agents', 'profiles', token, workspaceId] }),
      queryClient.invalidateQueries({ queryKey: ['agents', 'conversations', token, workspaceId] }),
      queryClient.invalidateQueries({ queryKey: ['agents', 'conversation', token, workspaceId] }),
    ])
  }

  const saveProfile = useMutation({
    mutationFn: ({
      request,
      profileId,
    }: {
      request: SaveAgentProfileRequest
      profileId?: string
    }) => saveAgentProfile(token ?? '', workspaceId ?? '', request, profileId),
    onSuccess: async (profile) => {
      setSelectedProfileId(profile.id)
      setEditingProfileId(null)
      setShowProfileEditor(false)
      await invalidateAgentQueries()
    },
  })
  const removeProfile = useMutation({
    mutationFn: (profileId: string) =>
      deleteAgentProfile(token ?? '', workspaceId ?? '', profileId),
    onSuccess: invalidateAgentQueries,
  })
  const createConversation = useMutation({
    mutationFn: (profileId: string) =>
      createAgentConversation(token ?? '', workspaceId ?? '', profileId),
    onSuccess: async (detail) => {
      setSelectedConversationId(detail.conversation.id)
      queryClient.setQueryData(
        ['agents', 'conversation', token, workspaceId, detail.conversation.id],
        detail,
      )
      await queryClient.invalidateQueries({
        queryKey: ['agents', 'conversations', token, workspaceId],
      })
    },
  })
  const send = useMutation({
    mutationFn: (content: string) => {
      const controller = new AbortController()
      sendController.current = controller
      return sendAgentMessage(
        token ?? '',
        workspaceId ?? '',
        conversationId ?? '',
        content,
        controller.signal,
      )
    },
    onSettled: () => {
      sendController.current = null
    },
    onSuccess: async (detail) => {
      setMessage('')
      setStreamedResponses((current) => {
        const next = { ...current }
        const execution = detail.executions.at(-1)
        if (execution) delete next[execution.id]
        return next
      })
      queryClient.setQueryData(
        ['agents', 'conversation', token, workspaceId, detail.conversation.id],
        detail,
      )
      await queryClient.invalidateQueries({
        queryKey: ['agents', 'conversations', token, workspaceId],
      })
    },
  })
  const resume = useMutation({
    mutationFn: (executionId: string) =>
      resumeAgentExecution(token ?? '', workspaceId ?? '', conversationId ?? '', executionId),
    onSuccess: async (detail) => {
      queryClient.setQueryData(
        ['agents', 'conversation', token, workspaceId, detail.conversation.id],
        detail,
      )
      await queryClient.invalidateQueries({
        queryKey: ['agents', 'conversations', token, workspaceId],
      })
    },
  })
  const removeConversation = useMutation({
    mutationFn: (id: string) => deleteAgentConversation(token ?? '', workspaceId ?? '', id),
    onSuccess: async () => {
      setSelectedConversationId(null)
      await invalidateAgentQueries()
    },
  })

  if (!workspaceId) {
    return <p className="empty-state">Create a workspace before using AI agents.</p>
  }

  const profileList = profiles.data ?? []
  const selectedProfile = profileList.find((profile) => profile.id === selectedProfileId)
    ?? profileList[0]
  const editingProfile = editingProfileId
    ? profileList.find((profile) => profile.id === editingProfileId) ?? null
    : null
  const selectedConversation = conversation.data
  const activeExecution = selectedConversation?.executions.at(-1)

  const submitMessage = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (message.trim().length >= 2 && conversationId) {
      send.mutate(message.trim())
    }
  }

  return (
    <section className="integration-list mb-4" aria-labelledby="agents-heading">
      <div className="d-flex align-items-center justify-content-between gap-2 mb-3">
        <h3 id="agents-heading" className="mb-0">AI agents</h3>
        {canManage ? (
          <button
            type="button"
            className="btn btn-sm btn-outline-primary"
            onClick={() => {
              setEditingProfileId(null)
              setShowProfileEditor((visible) => !visible)
            }}
          >
            <Plus size={15} aria-hidden="true" /> Configure agent
          </button>
        ) : null}
      </div>

      {profiles.isError ? <p role="alert" className="text-danger">Agent profiles could not be loaded.</p> : null}
      {showProfileEditor && canManage ? (
        <AgentProfileEditor
          key={editingProfile?.id ?? 'new'}
          profile={editingProfile}
          tools={tools.data ?? []}
          knowledgeSources={knowledgeSources.data ?? []}
          knowledgeSourcesLoading={knowledgeSources.isPending}
          knowledgeSourcesError={knowledgeSources.isError}
          onCancel={() => {
            setShowProfileEditor(false)
            setEditingProfileId(null)
          }}
          onSave={(request) => saveProfile.mutate({
            request,
            profileId: editingProfile?.id,
          })}
          isSaving={saveProfile.isPending}
          error={saveProfile.isError ? 'Agent profile could not be saved.' : null}
        />
      ) : null}

      <div className="agent-workspace">
        <aside className="agent-sidebar" aria-label="Agent conversations">
          <div className="d-flex align-items-center gap-2 mb-2">
            <label className="form-label mb-0 flex-grow-1" htmlFor="agent-profile-select">Agent</label>
            {canManage && selectedProfile ? (
              <>
                <button
                  type="button"
                  className="btn btn-sm btn-link p-1"
                  aria-label="Edit selected agent"
                  onClick={() => {
                    setEditingProfileId(selectedProfile.id)
                    setShowProfileEditor(true)
                  }}
                >
                  Edit
                </button>
                <button
                  type="button"
                  className="btn btn-sm btn-link text-danger p-1"
                  aria-label="Delete selected agent"
                  onClick={() => {
                    if (window.confirm(`Delete agent profile "${selectedProfile.name}"?`)) {
                      removeProfile.mutate(selectedProfile.id)
                    }
                  }}
                >
                  <Trash2 size={14} aria-hidden="true" />
                </button>
              </>
            ) : null}
          </div>
          <select
            id="agent-profile-select"
            className="form-select form-select-sm mb-3"
            value={selectedProfile?.id ?? ''}
            onChange={(event) => setSelectedProfileId(event.currentTarget.value)}
            disabled={!profileList.length}
          >
            {profileList.map((profile) => (
              <option key={profile.id} value={profile.id}>{profile.name}</option>
            ))}
          </select>
          <button
            type="button"
            className="btn btn-sm btn-primary w-100 mb-3"
            disabled={!selectedProfile || createConversation.isPending}
            onClick={() => selectedProfile && createConversation.mutate(selectedProfile.id)}
          >
            <Plus size={15} aria-hidden="true" /> New conversation
          </button>
          <div className="agent-conversation-list">
            {(conversations.data ?? []).map((item) => (
              <button
                type="button"
                key={item.id}
                className={`agent-conversation-link${conversationId === item.id ? ' active' : ''}`}
                onClick={() => setSelectedConversationId(item.id)}
              >
                <MessageSquare size={15} aria-hidden="true" />
                <span>{item.title}</span>
              </button>
            ))}
            {!conversations.isLoading && !conversations.data?.length ? (
              <p className="small text-secondary">No conversations yet.</p>
            ) : null}
          </div>
        </aside>

        <div className="agent-chat">
          {selectedConversation ? (
            <>
              <header className="agent-chat-header">
                <div>
                  <p className="eyebrow smaller mb-1">{selectedConversation.conversation.agentProfileName}</p>
                  <h4 className="mb-0">{selectedConversation.conversation.title}</h4>
                </div>
                <div className="d-flex align-items-center gap-2">
                  <span
                    className={`badge ${realtimeStatus === 'connected' ? 'text-bg-success' : 'text-bg-secondary'}`}
                    role="status"
                    title={realtimeStatus === 'connected' ? 'Connected to live execution updates' : 'Using periodic updates'}
                  >
                    {realtimeStatus === 'connected' ? 'Live updates' : realtimeStatus === 'reconnecting' ? 'Reconnecting' : 'Polling'}
                  </span>
                  {selectedConversation.conversation.activeExecutionId ? (
                    <span className="badge text-bg-primary">Running</span>
                  ) : null}
                  <button
                    type="button"
                    className="btn btn-sm btn-outline-danger"
                    aria-label="Delete conversation"
                    disabled={Boolean(selectedConversation.conversation.activeExecutionId)}
                    onClick={() => removeConversation.mutate(selectedConversation.conversation.id)}
                  >
                    <Trash2 size={15} aria-hidden="true" />
                  </button>
                </div>
              </header>

              <div className="agent-messages" aria-live="polite">
                {(selectedConversation.messages ?? []).map((item) => (
                  <article className={`agent-message ${item.role}`} key={item.id}>
                    <div className="agent-message-role">{item.role === 'assistant' ? 'Agent' : 'You'}</div>
                    <p className="mb-0">{item.content}</p>
                  </article>
                ))}
                {send.isPending ? (
                  <p className="small text-secondary" role="status">Agent is planning and running authorized steps…</p>
                ) : null}
                {activeExecution && streamedResponses[activeExecution.id] ? (
                  <article className="agent-message assistant" aria-label="Agent response in progress">
                    <div className="agent-message-role">Agent</div>
                    <p className="mb-0">{streamedResponses[activeExecution.id]}</p>
                  </article>
                ) : null}
                {!selectedConversation.messages.length ? (
                  <p className="empty-state">Ask a question to start this conversation.</p>
                ) : null}
              </div>

              <form className="agent-composer" onSubmit={submitMessage}>
                <label className="visually-hidden" htmlFor="agent-message">Message the agent</label>
                <textarea
                  id="agent-message"
                  className="form-control"
                  rows={2}
                  maxLength={2_000}
                  value={message}
                  onChange={(event) => setMessage(event.currentTarget.value)}
                  placeholder="Ask a read-only workspace question…"
                  disabled={Boolean(selectedConversation.conversation.activeExecutionId) || send.isPending}
                />
                <button
                  type="submit"
                  className="btn btn-primary"
                  aria-label="Send message"
                  disabled={message.trim().length < 2 || send.isPending}
                >
                  <Send size={16} aria-hidden="true" />
                </button>
                {send.isPending ? (
                  <button
                    type="button"
                    className="btn btn-outline-danger"
                    aria-label="Cancel agent execution"
                    onClick={() => sendController.current?.abort()}
                  >
                    Cancel
                  </button>
                ) : null}
              </form>

              {send.isError && send.error?.name !== 'CanceledError' || resume.isError ? (
                <p className="text-danger small mt-2" role="alert">
                  The agent could not complete this request. Check the execution details and service health.
                </p>
              ) : null}
              {activeExecution ? (
                <ExecutionActivity
                  execution={activeExecution}
                  isResuming={resume.isPending}
                  onResume={() => resume.mutate(activeExecution.id)}
                />
              ) : null}
            </>
          ) : (
            <div className="agent-empty">
              <Bot size={28} aria-hidden="true" />
              <p>{profileList.length ? 'Select or create a conversation.' : 'Create an agent profile to begin.'}</p>
            </div>
          )}
        </div>
      </div>
    </section>
  )
}

function AgentProfileEditor({
  profile,
  tools,
  knowledgeSources,
  knowledgeSourcesLoading,
  knowledgeSourcesError,
  onCancel,
  onSave,
  isSaving,
  error,
}: {
  profile: AgentProfile | null
  tools: AgentToolOption[]
  knowledgeSources: KnowledgeSource[]
  knowledgeSourcesLoading: boolean
  knowledgeSourcesError: boolean
  onCancel: () => void
  onSave: (request: SaveAgentProfileRequest) => void
  isSaving: boolean
  error: string | null
}) {
  const [name, setName] = useState(profile?.name ?? '')
  const [description, setDescription] = useState(profile?.description ?? '')
  const [instructions, setInstructions] = useState(profile?.instructions ?? 'Answer using authorized workspace knowledge.')
  const [modelProvider, setModelProvider] = useState(profile?.modelProvider ?? 'ollama')
  const [modelName, setModelName] = useState(profile?.modelName ?? 'llama3.2')
  const [allowedToolNames, setAllowedToolNames] = useState(profile?.allowedToolNames ?? [])
  const [limitKnowledgeSources, setLimitKnowledgeSources] = useState(
    profile?.allowedKnowledgeSourceIds !== null &&
      profile?.allowedKnowledgeSourceIds !== undefined,
  )
  const [allowedKnowledgeSourceIds, setAllowedKnowledgeSourceIds] = useState(
    profile?.allowedKnowledgeSourceIds ?? [],
  )
  const [temperature, setTemperature] = useState(profile?.temperature ?? 0.2)
  const [maximumTokens, setMaximumTokens] = useState(profile?.maximumTokens ?? 2048)
  const [maximumIterations, setMaximumIterations] = useState(profile?.maximumIterations ?? 5)
  const [maximumToolCalls, setMaximumToolCalls] = useState(profile?.maximumToolCalls ?? 5)
  const [executionTimeoutSeconds, setExecutionTimeoutSeconds] = useState(profile?.executionTimeoutSeconds ?? 120)

  const handleSubmit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    onSave({
      name,
      description,
      instructions,
      modelProvider,
      modelName,
      allowedToolNames,
      allowedKnowledgeSourceIds: limitKnowledgeSources ? allowedKnowledgeSourceIds : null,
      temperature,
      maximumTokens,
      maximumToolCalls,
      maximumIterations,
      executionTimeoutSeconds,
      isEnabled: true,
    })
  }

  return (
    <form className="workspace-item mb-3" onSubmit={handleSubmit}>
      <h4>{profile ? 'Edit agent profile' : 'Create agent profile'}</h4>
      <div className="row g-2">
        <div className="col-md-6">
          <label className="form-label" htmlFor="agent-name">Name</label>
          <input id="agent-name" className="form-control" maxLength={120} required value={name} onChange={(event) => setName(event.currentTarget.value)} />
        </div>
        <div className="col-md-6">
          <label className="form-label" htmlFor="agent-model-provider">Model provider</label>
          <select
            id="agent-model-provider"
            className="form-select"
            value={modelProvider}
            onChange={(event) => setModelProvider(event.currentTarget.value)}
          >
            <option value="ollama">Ollama</option>
            <option value="openai-compatible">OpenAI-compatible</option>
          </select>
        </div>
        <div className="col-md-6">
          <label className="form-label" htmlFor="agent-model">Model name</label>
          <input id="agent-model" className="form-control" maxLength={120} required value={modelName} onChange={(event) => setModelName(event.currentTarget.value)} />
        </div>
        {modelProvider === 'openai-compatible' ? (
          <p className="col-12 small text-secondary mb-0">
            The endpoint and API key must be configured by the server operator. They are never stored in this profile.
          </p>
        ) : null}
        <div className="col-12">
          <label className="form-label" htmlFor="agent-description">Description</label>
          <input id="agent-description" className="form-control" maxLength={500} value={description} onChange={(event) => setDescription(event.currentTarget.value)} />
        </div>
        <div className="col-12">
          <label className="form-label" htmlFor="agent-instructions">Instructions</label>
          <textarea id="agent-instructions" className="form-control" rows={3} maxLength={10_000} required value={instructions} onChange={(event) => setInstructions(event.currentTarget.value)} />
        </div>
        <div className="col-md-4">
          <label className="form-label" htmlFor="agent-temperature">Temperature</label>
          <input
            id="agent-temperature"
            type="number"
            min={0}
            max={2}
            step={0.1}
            className="form-control"
            value={temperature}
            onChange={(event) => setTemperature(Number(event.currentTarget.value))}
          />
        </div>
        <div className="col-md-4">
          <label className="form-label" htmlFor="agent-maximum-tokens">Maximum tokens</label>
          <input
            id="agent-maximum-tokens"
            type="number"
            min={1}
            max={8192}
            className="form-control"
            value={maximumTokens}
            onChange={(event) => setMaximumTokens(Number(event.currentTarget.value))}
          />
        </div>
        <div className="col-md-4">
          <label className="form-label" htmlFor="agent-iterations">Maximum steps</label>
          <input id="agent-iterations" type="number" min={1} max={20} className="form-control" value={maximumIterations} onChange={(event) => setMaximumIterations(Number(event.currentTarget.value))} />
        </div>
        <div className="col-md-4">
          <label className="form-label" htmlFor="agent-tool-calls">Maximum tool calls</label>
          <input id="agent-tool-calls" type="number" min={0} max={20} className="form-control" value={maximumToolCalls} onChange={(event) => setMaximumToolCalls(Number(event.currentTarget.value))} />
        </div>
        <div className="col-md-4">
          <label className="form-label" htmlFor="agent-timeout">Timeout (seconds)</label>
          <input id="agent-timeout" type="number" min={1} max={600} className="form-control" value={executionTimeoutSeconds} onChange={(event) => setExecutionTimeoutSeconds(Number(event.currentTarget.value))} />
        </div>
        <fieldset className="col-12">
          <legend className="form-label">Allowed read-only MCP tools</legend>
          {tools.filter((tool) => tool.enabled && tool.riskLevel === 'ReadOnly').map((tool) => (
            <label key={tool.toolName} className="form-check">
              <input
                className="form-check-input"
                type="checkbox"
                checked={allowedToolNames.includes(tool.toolName)}
                onChange={(event) => setAllowedToolNames((current) =>
                  event.currentTarget.checked
                    ? [...current, tool.toolName]
                    : current.filter((name) => name !== tool.toolName),
                )}
              />
              <span className="form-check-label">{tool.toolName} — {tool.description}</span>
            </label>
          ))}
          {!tools.length ? <p className="small text-secondary">No read-only MCP tools are available.</p> : null}
        </fieldset>
        <fieldset className="col-12">
          <legend className="form-label">Knowledge sources</legend>
          {knowledgeSourcesError ? (
            <p className="small text-danger" role="alert">
              Knowledge sources could not be loaded. Retry before restricting this profile.
            </p>
          ) : null}
          {limitKnowledgeSources && knowledgeSourcesLoading ? (
            <p className="small text-secondary">Loading active sources…</p>
          ) : null}
          <label className="form-check mb-2">
            <input
              className="form-check-input"
              type="checkbox"
              checked={limitKnowledgeSources}
              onChange={(event) => setLimitKnowledgeSources(event.currentTarget.checked)}
            />
            <span className="form-check-label">Limit retrieval to selected connected sources</span>
          </label>
          {limitKnowledgeSources ? (
            knowledgeSources.filter((source) => source.isActive).map((source) => (
              <label key={source.id} className="form-check">
                <input
                  className="form-check-input"
                  type="checkbox"
                  checked={allowedKnowledgeSourceIds.includes(source.id)}
                  onChange={(event) => {
                    const checked = event.currentTarget.checked
                    setAllowedKnowledgeSourceIds((current) =>
                      checked
                        ? [...current, source.id]
                        : current.filter((sourceId) => sourceId !== source.id),
                    )
                  }}
                />
                <span className="form-check-label">{source.provider} — {source.name}</span>
              </label>
            ))
          ) : null}
          {limitKnowledgeSources && !knowledgeSources.some((source) => source.isActive) ? (
            <p className="small text-secondary">No active connected knowledge sources are available.</p>
          ) : null}
        </fieldset>
      </div>
      {error ? <p className="text-danger small mt-2" role="alert">{error}</p> : null}
      <div className="d-flex gap-2 mt-3">
        <button
          type="submit"
          className="btn btn-sm btn-primary"
          disabled={isSaving || (limitKnowledgeSources && (knowledgeSourcesLoading || knowledgeSourcesError))}
        >
          {isSaving ? 'Saving…' : 'Save profile'}
        </button>
        <button type="button" className="btn btn-sm btn-outline-secondary" onClick={onCancel}>Cancel</button>
      </div>
    </form>
  )
}

function ExecutionActivity({
  execution,
  isResuming,
  onResume,
}: {
  execution: AgentConversationDetail['executions'][number]
  isResuming: boolean
  onResume: () => void
}) {
  return (
    <details className="agent-execution" open>
      <summary>
        Execution {execution.status.toLowerCase()}
        {execution.errorCode ? ` · ${execution.errorCode}` : ''}
      </summary>
      {execution.status === 'Recoverable' ? (
        <p className="small text-secondary mt-2 mb-1">
          Recovery attempt {execution.recoveryAttempts} of 3.
          {execution.recoveryAvailableAtUtc && new Date(execution.recoveryAvailableAtUtc) > new Date()
            ? ` Retry available at ${new Date(execution.recoveryAvailableAtUtc).toLocaleTimeString()}.`
            : ''}
        </p>
      ) : null}
      {execution.canResume ? (
        <button
          type="button"
          className="btn btn-sm btn-outline-primary my-2"
          disabled={isResuming}
          onClick={onResume}
        >
          <Play size={14} aria-hidden="true" /> {isResuming ? 'Resuming…' : 'Resume from checkpoint'}
        </button>
      ) : null}
      <ol className="agent-step-list">
        {execution.steps.map((step) => (
          <li key={step.id}>
            <strong>{step.description}</strong>
            <span className={`badge ${step.status === 'Failed' ? 'text-bg-danger' : 'text-bg-secondary'}`}>
              {step.status}
            </span>
            {step.toolName ? <code>{step.toolName}</code> : null}
            {step.resultSummary ? <pre>{step.resultSummary}</pre> : null}
            {step.errorCode ? <span className="text-danger">{step.errorCode}</span> : null}
          </li>
        ))}
        {!execution.steps.length ? <li>No execution steps were recorded.</li> : null}
      </ol>
    </details>
  )
}
