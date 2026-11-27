import { beforeEach, describe, expect, it, vi } from 'vitest'
import { listKnowledgeTraces } from '../src/features/knowledge/services/knowledge'

const { get } = vi.hoisted(() => ({ get: vi.fn() }))

vi.mock('../src/shared/apiClient', () => ({
  apiClient: { get },
}))

describe('knowledge retrieval traces', () => {
  beforeEach(() => {
    get.mockReset()
  })

  it('requests bounded trace history with the caller token and workspace', async () => {
    const data = [{
      id: 'trace-1',
      createdAtUtc: '2026-11-14T00:00:00Z',
      isGrounded: true,
      resultCode: 'grounded',
      citations: [{
        citationId: 'C1',
        documentId: 'document-1',
        sourceType: 'Notion',
        sourceId: 'page-1',
        chunkOrdinal: 0,
      }],
    }]
    get.mockResolvedValue({ data })

    await expect(listKnowledgeTraces('token-1', 'workspace-1')).resolves.toEqual(data)

    expect(get).toHaveBeenCalledWith(
      '/api/v1/workspaces/workspace-1/knowledge/traces',
      {
        headers: { Authorization: 'Bearer token-1' },
        params: { limit: 25 },
        signal: undefined,
      },
    )
  })
})
