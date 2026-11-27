import { beforeEach, describe, expect, it, vi } from 'vitest'
import { sendAgentMessage } from '../src/features/agents/services/agents'

const { post } = vi.hoisted(() => ({ post: vi.fn() }))

vi.mock('../src/shared/apiClient', () => ({
  apiClient: { post },
}))

describe('agent execution cancellation', () => {
  beforeEach(() => {
    post.mockReset()
  })

  it('passes the caller abort signal to the in-flight agent request', async () => {
    const signal = new AbortController().signal
    post.mockResolvedValue({ data: { conversation: {}, messages: [], executions: [] } })

    await sendAgentMessage('token-1', 'workspace-1', 'conversation-1', 'Research', signal)

    expect(post).toHaveBeenCalledWith(
      '/api/v1/workspaces/workspace-1/agent-conversations/conversation-1/messages',
      { content: 'Research' },
      {
        headers: { Authorization: 'Bearer token-1' },
        signal,
      },
    )
  })
})
