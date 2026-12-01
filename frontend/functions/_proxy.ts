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
  const upstreamRequest = new Request(destination, request)
  const headers = new Headers(upstreamRequest.headers)
  headers.delete('host')

  return fetch(new Request(upstreamRequest, { headers, redirect: 'manual' }))
}
