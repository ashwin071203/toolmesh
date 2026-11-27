import type {
  KnowledgeAnswer,
  KnowledgeRagEvaluation,
  KnowledgeDocument,
  KnowledgeRetrievalTrace,
  KnowledgeSearchHit,
  KnowledgeSource,
} from '../../../shared/types'
import { apiClient } from '../../../shared/apiClient'

export async function listKnowledgeDocuments(
  token: string,
  workspaceId: string,
  category?: string,
  signal?: AbortSignal,
): Promise<KnowledgeDocument[]> {
  const response = await apiClient.get<KnowledgeDocument[]>(
    `/api/v1/workspaces/${workspaceId}/knowledge/documents`,
    {
      headers: { Authorization: `Bearer ${token}` },
      params: { page: 1, pageSize: 50, category },
      signal,
    },
  )
  return response.data
}

export async function uploadKnowledgeDocument(
  token: string,
  workspaceId: string,
  file: File,
  category: string,
  isPrivate: boolean,
): Promise<KnowledgeDocument> {
  const formData = new FormData()
  formData.append('file', file)
  formData.append('category', category)
  formData.append('isPrivate', String(isPrivate))
  const response = await apiClient.post<KnowledgeDocument>(
    `/api/v1/workspaces/${workspaceId}/knowledge/documents`,
    formData,
    {
      headers: {
        Authorization: `Bearer ${token}`,
        'Content-Type': 'multipart/form-data',
      },
    },
  )
  return response.data
}

export async function searchKnowledge(
  token: string,
  workspaceId: string,
  query: string,
  category?: string,
  signal?: AbortSignal,
): Promise<KnowledgeSearchHit[]> {
  const response = await apiClient.get<KnowledgeSearchHit[]>(
    `/api/v1/workspaces/${workspaceId}/knowledge/search`,
    {
      headers: { Authorization: `Bearer ${token}` },
      params: { query, limit: 20, category },
      signal,
    },
  )
  return response.data
}

export async function askKnowledge(
  token: string,
  workspaceId: string,
  question: string,
): Promise<KnowledgeAnswer> {
  const response = await apiClient.post<KnowledgeAnswer>(
    `/api/v1/workspaces/${workspaceId}/knowledge/answers`,
    { question },
    { headers: { Authorization: `Bearer ${token}` } },
  )
  return response.data
}

export async function listKnowledgeTraces(
  token: string,
  workspaceId: string,
  limit = 25,
  signal?: AbortSignal,
): Promise<KnowledgeRetrievalTrace[]> {
  const response = await apiClient.get<KnowledgeRetrievalTrace[]>(
    `/api/v1/workspaces/${workspaceId}/knowledge/traces`,
    {
      headers: { Authorization: `Bearer ${token}` },
      params: { limit },
      signal,
    },
  )
  return response.data
}

export async function runKnowledgeRagEvaluation(
  token: string,
  workspaceId: string,
  cases: { query: string; relevantDocumentIds: string[] }[],
): Promise<KnowledgeRagEvaluation> {
  const response = await apiClient.post<KnowledgeRagEvaluation>(
    `/api/v1/workspaces/${workspaceId}/knowledge/evaluations`,
    { cases },
    { headers: { Authorization: `Bearer ${token}` } },
  )
  return response.data
}

export async function listKnowledgeRagEvaluations(
  token: string,
  workspaceId: string,
  signal?: AbortSignal,
): Promise<KnowledgeRagEvaluation[]> {
  const response = await apiClient.get<KnowledgeRagEvaluation[]>(
    `/api/v1/workspaces/${workspaceId}/knowledge/evaluations`,
    {
      headers: { Authorization: `Bearer ${token}` },
      params: { limit: 25 },
      signal,
    },
  )
  return response.data
}

export async function reindexKnowledgeDocument(
  token: string,
  workspaceId: string,
  documentId: string,
): Promise<void> {
  await apiClient.post(
    `/api/v1/workspaces/${workspaceId}/knowledge/documents/${documentId}/reindex`,
    {},
    { headers: { Authorization: `Bearer ${token}` } },
  )
}

export async function deleteKnowledgeDocument(
  token: string,
  workspaceId: string,
  documentId: string,
): Promise<void> {
  await apiClient.delete(
    `/api/v1/workspaces/${workspaceId}/knowledge/documents/${documentId}`,
    { headers: { Authorization: `Bearer ${token}` } },
  )
}

export async function listKnowledgeSources(
  token: string,
  workspaceId: string,
  signal?: AbortSignal,
): Promise<KnowledgeSource[]> {
  const response = await apiClient.get<KnowledgeSource[]>(
    `/api/v1/workspaces/${workspaceId}/knowledge/sources`,
    { headers: { Authorization: `Bearer ${token}` }, signal },
  )
  return response.data
}

export async function registerNotionKnowledgeSource(
  token: string,
  workspaceId: string,
  pageId: string,
): Promise<KnowledgeSource> {
  const response = await apiClient.post<KnowledgeSource>(
    `/api/v1/workspaces/${workspaceId}/knowledge/sources`,
    { pageId },
    { headers: { Authorization: `Bearer ${token}` } },
  )
  return response.data
}

export async function registerConnectedKnowledgeSource(
  token: string,
  workspaceId: string,
  provider: string,
  sourceId: string,
): Promise<KnowledgeSource> {
  const response = await apiClient.post<KnowledgeSource>(
    `/api/v1/workspaces/${workspaceId}/knowledge/sources/connected`,
    { provider, sourceId },
    { headers: { Authorization: `Bearer ${token}` } },
  )
  return response.data
}

export async function syncKnowledgeSource(
  token: string,
  workspaceId: string,
  sourceId: string,
): Promise<KnowledgeSource> {
  const response = await apiClient.post<KnowledgeSource>(
    `/api/v1/workspaces/${workspaceId}/knowledge/sources/${sourceId}/sync`,
    {},
    { headers: { Authorization: `Bearer ${token}` } },
  )
  return response.data
}

export async function deleteKnowledgeSource(
  token: string,
  workspaceId: string,
  sourceId: string,
): Promise<void> {
  await apiClient.delete(
    `/api/v1/workspaces/${workspaceId}/knowledge/sources/${sourceId}`,
    { headers: { Authorization: `Bearer ${token}` } },
  )
}
