import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr'
import { useEffect, useState, type ChangeEvent } from 'react'
import type { WorkspaceNotification } from '../../../shared/types'
import {
  listKnowledgeDocuments,
  searchKnowledge,
  askKnowledge,
  listKnowledgeTraces,
  reindexKnowledgeDocument,
  deleteKnowledgeDocument,
  uploadKnowledgeDocument,
  listKnowledgeSources,
  registerConnectedKnowledgeSource,
  syncKnowledgeSource,
  deleteKnowledgeSource,
  listKnowledgeRagEvaluations,
  runKnowledgeRagEvaluation,
} from '../services/knowledge'

interface KnowledgePanelProps {
  token: string | null
  workspaceId: string | null
}

export function KnowledgePanel({ token, workspaceId }: KnowledgePanelProps) {
  const queryClient = useQueryClient()
  const [searchText, setSearchText] = useState('')
  const [category, setCategory] = useState('General')
  const [isPrivate, setIsPrivate] = useState(false)
  const [sourceProvider, setSourceProvider] = useState('Notion')
  const [sourceId, setSourceId] = useState('')
  const [answerQuestion, setAnswerQuestion] = useState('')
  const [evaluationJson, setEvaluationJson] = useState('[]')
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
    const refreshDocuments = () => {
      void queryClient.invalidateQueries({
        queryKey: ['knowledge', 'documents', token, workspaceId],
      })
    }
    const handleNotification = (notification: WorkspaceNotification) => {
      if (notification.workspaceId === workspaceId && notification.eventType === 'DocumentProcessing') {
        refreshDocuments()
      }
    }
    const joinWorkspace = async () => {
      await connection.invoke('JoinWorkspace', workspaceId)
    }

    connection.on('WorkspaceNotificationUpdated', handleNotification)
    connection.onreconnecting(() => {
      if (isActive) setRealtimeStatus('reconnecting')
    })
    connection.onclose(() => {
      if (isActive) setRealtimeStatus('polling')
    })
    connection.onreconnected(() => {
      if (isActive) {
        void joinWorkspace()
          .then(() => {
            if (isActive) {
              setRealtimeStatus('connected')
              refreshDocuments()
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
        if (isActive) {
          setRealtimeStatus('connected')
          refreshDocuments()
        }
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

  const documents = useQuery({
    queryKey: ['knowledge', 'documents', token, workspaceId, category],
    queryFn: ({ signal }) => listKnowledgeDocuments(token ?? '', workspaceId ?? '', category, signal),
    enabled: Boolean(token && workspaceId),
    refetchInterval: (query) =>
      query.state.data?.some((document) => ['Pending', 'Processing'].includes(document.status))
        ? 5_000
        : false,
  })

  const search = useQuery({
    queryKey: ['knowledge', 'search', token, workspaceId, category, searchText],
    queryFn: ({ signal }) =>
      searchKnowledge(token ?? '', workspaceId ?? '', searchText.trim(), category, signal),
    enabled: Boolean(token && workspaceId && searchText.trim().length >= 2),
    retry: false,
  })

  const answer = useMutation({
    mutationFn: () =>
      askKnowledge(token ?? '', workspaceId ?? '', answerQuestion.trim()),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['knowledge', 'traces', token, workspaceId] })
    },
  })

  const traces = useQuery({
    queryKey: ['knowledge', 'traces', token, workspaceId],
    queryFn: ({ signal }) => listKnowledgeTraces(token ?? '', workspaceId ?? '', 25, signal),
    enabled: Boolean(token && workspaceId),
  })

  const evaluations = useQuery({
    queryKey: ['knowledge', 'evaluations', token, workspaceId],
    queryFn: ({ signal }) =>
      listKnowledgeRagEvaluations(token ?? '', workspaceId ?? '', signal),
    enabled: Boolean(token && workspaceId),
  })

  const runEvaluation = useMutation({
    mutationFn: (cases: { query: string; relevantDocumentIds: string[] }[]) =>
      runKnowledgeRagEvaluation(token ?? '', workspaceId ?? '', cases),
    onSuccess: async () => {
      await queryClient.invalidateQueries({
        queryKey: ['knowledge', 'evaluations', token, workspaceId],
      })
    },
  })

  const sources = useQuery({
    queryKey: ['knowledge', 'sources', token, workspaceId],
    queryFn: ({ signal }) => listKnowledgeSources(token ?? '', workspaceId ?? '', signal),
    enabled: Boolean(token && workspaceId),
    refetchInterval: (query) =>
      query.state.data?.some((source) => ['Pending', 'Syncing'].includes(source.status))
        ? 5_000
        : false,
  })

  const upload = useMutation({
    mutationFn: (file: File) =>
      uploadKnowledgeDocument(token ?? '', workspaceId ?? '', file, category, isPrivate),
    onSuccess: async () => {
      await queryClient.invalidateQueries({
        queryKey: ['knowledge', 'documents', token, workspaceId, category],
      })
    },
  })

  const reindex = useMutation({
    mutationFn: (documentId: string) =>
      reindexKnowledgeDocument(token ?? '', workspaceId ?? '', documentId),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['knowledge', 'documents', token, workspaceId] })
    },
  })

  const remove = useMutation({
    mutationFn: (documentId: string) =>
      deleteKnowledgeDocument(token ?? '', workspaceId ?? '', documentId),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['knowledge', 'documents', token, workspaceId] })
    },
  })

  const registerSource = useMutation({
    mutationFn: () =>
      registerConnectedKnowledgeSource(token ?? '', workspaceId ?? '', sourceProvider, sourceId.trim()),
    onSuccess: async () => {
      setSourceId('')
      await queryClient.invalidateQueries({ queryKey: ['knowledge', 'sources', token, workspaceId] })
    },
  })

  const syncSource = useMutation({
    mutationFn: (sourceId: string) =>
      syncKnowledgeSource(token ?? '', workspaceId ?? '', sourceId),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['knowledge', 'sources', token, workspaceId] })
    },
  })

  const removeSource = useMutation({
    mutationFn: (sourceId: string) =>
      deleteKnowledgeSource(token ?? '', workspaceId ?? '', sourceId),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['knowledge', 'sources', token, workspaceId] })
    },
  })

  if (!workspaceId) {
    return <p className="empty-state">Create a workspace before adding knowledge documents.</p>
  }

  const handleFileChange = (event: ChangeEvent<HTMLInputElement>) => {
    const file = event.currentTarget.files?.[0]
    if (file) {
      upload.mutate(file)
      event.currentTarget.value = ''
    }
  }

  const sourceIdDescription: Record<string, { label: string; placeholder: string; guidance: string }> = {
    GitHub: {
      label: 'Public repository',
      placeholder: 'owner/repository',
      guidance: 'Only public repositories are synchronized; the repository README is indexed.',
    },
    Gmail: {
      label: 'Gmail Message-ID',
      placeholder: '<CAAbc123…@mail.gmail.com>',
      guidance:
        'In Gmail open the email, choose ⋮ → Show original, and copy the value next to "Message ID". ' +
        'Works for received and sent mail. A Gmail API message ID also works.',
    },
    Slack: {
      label: 'Public Slack channel ID',
      placeholder: 'C0123456789',
      guidance: 'The connected user must be a member of the public channel.',
    },
    Notion: {
      label: 'Notion page ID',
      placeholder: 'xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx',
      guidance: 'Share the page with your connected Notion integration before registering it.',
    },
    GoogleDrive: {
      label: 'Google Drive file ID',
      placeholder: 'File ID from the Drive URL',
      guidance: 'Reauthorize Drive with read-only file access; Docs, Sheets, Slides, and text files are supported.',
    },
  }
  const selectedSource = sourceIdDescription[sourceProvider]

  return (
    <section className="integration-list mb-4" aria-labelledby="knowledge-heading">
      <h3 id="knowledge-heading" className="mb-3">Knowledge base</h3>
      <p className="small text-muted" aria-live="polite">
        {realtimeStatus === 'connected'
          ? 'Live document updates connected.'
          : realtimeStatus === 'connecting'
            ? 'Connecting to live document updates.'
            : realtimeStatus === 'reconnecting'
              ? 'Reconnecting to live document updates.'
              : 'Live updates unavailable; pending documents refresh automatically.'}
      </p>
      <div className="workspace-item mb-3">
        <div>
          <h4>Connect an application source</h4>
          <p>Indexed content is private to the user who connected the application.</p>
        </div>
        <form
          className="row g-2 align-items-end"
          onSubmit={(event) => {
            event.preventDefault()
            registerSource.mutate()
          }}
        >
          <div className="col-md-8">
            <label className="form-label" htmlFor="knowledge-source-provider">Provider</label>
            <select
              id="knowledge-source-provider"
              className="form-select"
              value={sourceProvider}
              onChange={(event) => {
                setSourceProvider(event.currentTarget.value)
                setSourceId('')
              }}
            >
              <option value="GitHub">GitHub</option>
              <option value="Gmail">Gmail</option>
              <option value="Slack">Slack</option>
              <option value="Notion">Notion</option>
              <option value="GoogleDrive">Google Drive</option>
            </select>
          </div>
          <div className="col-md-8">
            <label className="form-label" htmlFor="knowledge-source-id">{selectedSource.label}</label>
            <input
              id="knowledge-source-id"
              className="form-control"
              value={sourceId}
              onChange={(event) => setSourceId(event.currentTarget.value)}
              placeholder={selectedSource.placeholder}
              required
            />
          </div>
          <div className="col-md-4">
            <button type="submit" className="btn btn-sm btn-outline-primary" disabled={registerSource.isPending}>
              {registerSource.isPending ? 'Registering…' : 'Register source'}
            </button>
          </div>
          <p className="col-12 form-text mb-0">{selectedSource.guidance}</p>
        </form>
        {registerSource.error ? (
          <p className="text-danger mt-2 mb-0" role="alert">{registerSource.error.message}</p>
        ) : null}
      </div>
      {sources.error ? (
        <p className="text-danger" role="alert">{sources.error.message}</p>
      ) : sources.data?.map((source) => (
        <article className="workspace-item mt-2" key={source.id}>
          <div>
            <h4>{source.name}</h4>
            <p className="mb-1">{source.provider} · {source.status}{source.lastSyncedAtUtc ? ` · Synced ${new Date(source.lastSyncedAtUtc).toLocaleString()}` : ''}</p>
            {source.lastError ? <p className="text-danger mb-0">{source.lastError}</p> : null}
            {source.sourceUri ? <a href={source.sourceUri} target="_blank" rel="noreferrer">Open source page</a> : null}
          </div>
          <div className="d-flex gap-2">
            <button
              type="button"
              className="btn btn-sm btn-outline-secondary"
              disabled={!source.isActive || syncSource.isPending}
              onClick={() => syncSource.mutate(source.id)}
            >
              Sync now
            </button>
            <button
              type="button"
              className="btn btn-sm btn-outline-danger"
              disabled={!source.isActive || removeSource.isPending}
              onClick={() => removeSource.mutate(source.id)}
            >
              Disconnect
            </button>
          </div>
        </article>
      ))}
      {syncSource.error || removeSource.error ? (
        <p className="text-danger mt-2" role="alert">{syncSource.error?.message ?? removeSource.error?.message}</p>
      ) : null}

      <div className="workspace-item mb-3">
        <div>
          <h4>Upload a document</h4>
          <p>PDF, DOCX, TXT, and Markdown files up to 10 MiB.</p>
        </div>
        <div className="row g-2 mb-3">
          <div className="col-md-6">
            <label className="form-label" htmlFor="knowledge-category">Category</label>
            <select id="knowledge-category" className="form-select" value={category} onChange={(event) => setCategory(event.currentTarget.value)}>
              <option>General</option>
              <option>Policies</option>
              <option>Runbooks</option>
              <option>Technical</option>
              <option>Reference</option>
            </select>
          </div>
          <div className="col-md-6 d-flex align-items-end">
            <div className="form-check">
              <input id="knowledge-private" className="form-check-input" type="checkbox" checked={isPrivate} onChange={(event) => setIsPrivate(event.currentTarget.checked)} />
              <label className="form-check-label" htmlFor="knowledge-private">Private to uploader and workspace administrators</label>
            </div>
          </div>
        </div>
        <label className="btn btn-sm btn-outline-primary">
          {upload.isPending ? 'Uploading…' : 'Choose file'}
          <input
            type="file"
            accept=".pdf,.docx,.txt,.md"
            className="visually-hidden"
            onChange={handleFileChange}
            disabled={upload.isPending}
            aria-label="Upload a knowledge document"
          />
        </label>
      </div>

      {upload.error ? (
        <p className="text-danger" role="alert">{upload.error.message}</p>
      ) : upload.isSuccess ? (
        <p className="text-success" role="status">
          {upload.data.name} was queued for indexing.
        </p>
      ) : null}

      <div className="mb-3">
        <label className="form-label" htmlFor="knowledge-search">Search indexed documents</label>
        <input
          id="knowledge-search"
          className="form-control"
          type="search"
          value={searchText}
          onChange={(event) => setSearchText(event.currentTarget.value)}
          placeholder="Search at least 2 characters"
        />
        {search.error ? (
          <p className="text-danger mt-2" role="alert">{search.error.message}</p>
        ) : null}
        {search.isFetching ? <p className="text-secondary mt-2">Searching…</p> : null}
        {search.data?.map((hit) => (
          <article className="workspace-item mt-2" key={`${hit.documentId}-${hit.chunkOrdinal}`}>
            <div>
              <h4>{hit.documentName}</h4>
              <p className="mb-1">
                Citation: {hit.sourceType} · {hit.sourceId} · Chunk {hit.chunkOrdinal + 1}
                {hit.sourceUri ? (
                  <>
                    {' · '}
                    <a href={hit.sourceUri} target="_blank" rel="noreferrer">
                      Open source
                    </a>
                  </>
                ) : null}
              </p>
              <p className="mb-0">{hit.excerpt}</p>
            </div>
          </article>
        ))}
        {search.data?.length === 0 ? (
          <p className="empty-state mt-2">No matching indexed passages were found.</p>
        ) : null}
      </div>

      <div className="workspace-item mb-3">
        <div>
          <h4>Ask your knowledge base</h4>
          <p>Answers use only indexed evidence the current user is authorized to read.</p>
        </div>
        <form
          onSubmit={(event) => {
            event.preventDefault()
            answer.mutate()
          }}
        >
          <label className="form-label" htmlFor="knowledge-question">Question</label>
          <div className="input-group">
            <input
              id="knowledge-question"
              className="form-control"
              value={answerQuestion}
              onChange={(event) => setAnswerQuestion(event.currentTarget.value)}
              minLength={2}
              maxLength={200}
              required
            />
            <button
              className="btn btn-primary"
              type="submit"
              disabled={answer.isPending || answerQuestion.trim().length < 2}
            >
              {answer.isPending ? 'Answering…' : 'Ask'}
            </button>
          </div>
        </form>
        {answer.error ? (
          <p className="text-danger mt-2 mb-0" role="alert">{answer.error.message}</p>
        ) : null}
        {answer.data ? (
          <div className="mt-3" aria-live="polite">
            <h5>Answer</h5>
            <p className="text-secondary small mb-1">Trace: {answer.data.traceId}</p>
            <p className="mb-1">{answer.data.answer}</p>
            {!answer.data.isGrounded ? (
              <p className="text-secondary">No supporting evidence was found.</p>
            ) : null}
            {answer.data.citations.map((citation) => (
              <article className="border rounded p-2 mt-2" key={citation.citationId}>
                <h6>
                  [{citation.citationId}] {citation.documentName}
                </h6>
                <p className="mb-1">
                  {citation.sourceType} · {citation.sourceId} · Chunk {citation.chunkOrdinal + 1}
                  {citation.sourceUri ? (
                    <>
                      {' · '}
                      <a href={citation.sourceUri} target="_blank" rel="noreferrer">Open source</a>
                    </>
                  ) : null}
                </p>
                <p className="mb-0">{citation.excerpt}</p>
              </article>
            ))}
          </div>
        ) : null}
      </div>

      <div className="workspace-item mb-3">
        <div>
          <h4>RAG evaluation</h4>
          <p>Persist retrieval and citation metrics using workspace-authorized evidence.</p>
        </div>
        <form
          onSubmit={(event) => {
            event.preventDefault()
            try {
              const cases = JSON.parse(evaluationJson) as { query: string; relevantDocumentIds: string[] }[]
              runEvaluation.mutate(cases)
            } catch {
              runEvaluation.reset()
            }
          }}
        >
          <label className="form-label" htmlFor="rag-evaluation-cases">Evaluation cases JSON</label>
          <textarea
            id="rag-evaluation-cases"
            className="form-control font-monospace"
            rows={5}
            value={evaluationJson}
            onChange={(event) => setEvaluationJson(event.currentTarget.value)}
            placeholder={'[{\"query\":\"What is the access policy?\",\"relevantDocumentIds\":[\"document-guid\"]}]'}
          />
          <button
            className="btn btn-sm btn-outline-primary mt-2"
            type="submit"
            disabled={runEvaluation.isPending}
          >
            {runEvaluation.isPending ? 'Evaluating…' : 'Run evaluation'}
          </button>
        </form>
        {runEvaluation.error ? (
          <p className="text-danger mt-2 mb-0" role="alert">{runEvaluation.error.message}</p>
        ) : null}
        {runEvaluation.data ? (
          <p className="mt-2 mb-0" role="status">
            Context precision@K {(runEvaluation.data.contextPrecisionAtK * 100).toFixed(1)}% ·
            recall@K {(runEvaluation.data.contextRecallAtK * 100).toFixed(1)}% ·
            MRR {(runEvaluation.data.meanReciprocalRank * 100).toFixed(1)}% ·
            grounded {(runEvaluation.data.groundedAnswerRate * 100).toFixed(1)}%
          </p>
        ) : null}
        {evaluations.error ? (
          <p className="text-danger mt-2" role="alert">{evaluations.error.message}</p>
        ) : evaluations.data?.map((evaluation) => (
          <article className="border rounded p-2 mt-2" key={evaluation.id}>
            <strong>{evaluation.caseCount} cases</strong>
            <span className="small text-secondary d-block">
              {new Date(evaluation.createdAtUtc).toLocaleString()} ·
              precision {(evaluation.contextPrecisionAtK * 100).toFixed(1)}% ·
              recall {(evaluation.contextRecallAtK * 100).toFixed(1)}% ·
              MRR {(evaluation.meanReciprocalRank * 100).toFixed(1)}% ·
              grounded {(evaluation.groundedAnswerRate * 100).toFixed(1)}%
            </span>
          </article>
        ))}
      </div>

      <div className="workspace-item">
        <div>
          <h4>{category} documents</h4>
          <p>{documents.data?.length ?? 0} most recent documents</p>
        </div>
      </div>
      <div className="workspace-item mt-3">
        <div>
          <h4>Recent retrieval traces</h4>
          <p>Trace history stores result status and citation references, not prompts, answers, or excerpts.</p>
        </div>
        {traces.isFetching ? <p className="text-secondary">Loading trace history…</p> : null}
        {traces.error ? <p className="text-danger" role="alert">{traces.error.message}</p> : null}
        {traces.data?.length === 0 ? <p className="empty-state">No retrieval traces yet.</p> : null}
        {traces.data?.map((trace) => (
          <article className="border rounded p-2 mt-2" key={trace.id}>
            <h5 className="mb-1">{trace.resultCode} · {trace.isGrounded ? 'Grounded' : 'Not grounded'}</h5>
            <p className="small text-secondary mb-1">
              {new Date(trace.createdAtUtc).toLocaleString()} · Trace {trace.id}
            </p>
            {trace.citations.length ? (
              <ul className="small mb-0">
                {trace.citations.map((citation) => (
                  <li key={`${trace.id}-${citation.citationId}`}>
                    [{citation.citationId}] {citation.sourceType} · {citation.sourceId} · Chunk {citation.chunkOrdinal + 1}
                  </li>
                ))}
              </ul>
            ) : <p className="small mb-0">No citations were retrieved.</p>}
          </article>
        ))}
      </div>
      {documents.error ? (
        <p className="text-danger" role="alert">{documents.error.message}</p>
      ) : documents.data?.map((document) => (
        <article className="workspace-item mt-2" key={document.id}>
          <div>
            <h4>{document.name} · v{document.versionNumber}</h4>
            <p className="mb-1">{document.status} · {(document.sizeBytes / 1024).toFixed(1)} KiB{document.isPrivate ? ' · Private' : ''}{document.isCurrent ? '' : ' · Older version'}</p>
            {document.processingError ? (
              <p className="text-danger mb-0">{document.processingError}</p>
            ) : null}
          </div>
          <div className="d-flex gap-2">
            <button type="button" className="btn btn-sm btn-outline-secondary" disabled={reindex.isPending} onClick={() => reindex.mutate(document.id)}>Re-index</button>
            <button
              type="button"
              className="btn btn-sm btn-outline-danger"
              disabled={remove.isPending}
              onClick={() => {
                if (window.confirm(`Delete ${document.name} and its indexed content?`)) {
                  remove.mutate(document.id)
                }
              }}
            >
              Delete
            </button>
          </div>
        </article>
      ))}
      {reindex.error || remove.error ? (
        <p className="text-danger mt-2" role="alert">{reindex.error?.message ?? remove.error?.message}</p>
      ) : null}
    </section>
  )
}
