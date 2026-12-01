import { afterEach, describe, expect, it, vi } from 'vitest'
import { proxyToRenderApi } from '../functions/_proxy'

describe('Pages API proxy', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it('forwards the request path, query, method, and body to Render', async () => {
    const fetchMock = vi.fn().mockResolvedValue(new Response('ok'))
    vi.stubGlobal('fetch', fetchMock)
    const request = new Request('https://toolmesh-web.pages.dev/api/v1/example?cursor=next', {
      method: 'POST',
      body: 'payload',
    })

    const response = await proxyToRenderApi({
      request,
      env: { RENDER_API_ORIGIN: 'https://toolmesh-api.onrender.com' },
    })

    expect(response.status).toBe(200)
    const [forwardedRequest] = fetchMock.mock.calls[0] ?? []
    if (!(forwardedRequest instanceof Request)) {
      throw new Error('The Pages proxy did not forward a Request.')
    }

    expect(forwardedRequest.url).toBe(
      'https://toolmesh-api.onrender.com/api/v1/example?cursor=next',
    )
    expect(forwardedRequest.method).toBe('POST')
    expect(forwardedRequest.redirect).toBe('manual')
    expect(await forwardedRequest.text()).toBe('payload')
  })

  it('returns a clear error when the Render origin is missing', async () => {
    const fetchMock = vi.fn()
    vi.stubGlobal('fetch', fetchMock)

    const response = await proxyToRenderApi({
      request: new Request('https://toolmesh-web.pages.dev/api/v1/health/ready'),
      env: {},
    })

    expect(response.status).toBe(503)
    expect(await response.text()).toContain('RENDER_API_ORIGIN is not configured')
    expect(fetchMock).not.toHaveBeenCalled()
  })
})
