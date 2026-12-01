export interface PagesEnvironment {
  RENDER_API_ORIGIN?: string
}

export interface PagesFunctionContext {
  request: Request
  env: PagesEnvironment
}

export async function proxyToRenderApi({
  request,
  env,
}: PagesFunctionContext): Promise<Response> {
  if (!env.RENDER_API_ORIGIN) {
    return new Response('RENDER_API_ORIGIN is not configured for this Pages environment.', {
      status: 503,
    })
  }

  let apiOrigin: URL
  try {
    apiOrigin = new URL(env.RENDER_API_ORIGIN)
  } catch {
    return new Response('RENDER_API_ORIGIN must be a valid HTTPS origin.', { status: 500 })
  }

  if (
    apiOrigin.protocol !== 'https:' ||
    apiOrigin.pathname !== '/' ||
    apiOrigin.search ||
    apiOrigin.hash ||
    apiOrigin.username ||
    apiOrigin.password
  ) {
    return new Response('RENDER_API_ORIGIN must be a valid HTTPS origin.', { status: 500 })
  }

  const requestUrl = new URL(request.url)
  const destination = new URL(requestUrl.pathname + requestUrl.search, apiOrigin)
  const headers = new Headers(request.headers)
  headers.delete('host')
  // Buffer the body so the request can be replayed if the edge never reached Render.
  const body =
    request.method === 'GET' || request.method === 'HEAD' ? undefined : await request.arrayBuffer()

  let response: Response | undefined
  for (let attempt = 0; attempt < MAX_ATTEMPTS; attempt++) {
    response = await fetch(
      new Request(destination, { method: request.method, headers, body, redirect: 'manual' }),
    )
    // 522 is emitted by Cloudflare's edge when the connection to Render failed, so the
    // request never reached the API and replaying it is safe even for non-idempotent methods.
    if (response.status !== 522) {
      return response
    }
  }

  return response as Response
}

const MAX_ATTEMPTS = 3
