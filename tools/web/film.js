// Only the two pages and the films come through here (see run_worker_first in make-web.py); everything else is served directly.
// Pages: http goes to https. Films: Safari on iPhone and Mac plays a video only when it can ask for it in pieces, and plain assets always send the whole file.
export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    if (url.protocol === 'http:') { url.protocol = 'https:'; return Response.redirect(url.href, 301); }
    if (!url.pathname.startsWith('/img/')) return env.ASSETS.fetch(request);
    const range = /^bytes=(\d*)-(\d*)$/.exec(request.headers.get('Range') || '');
    const whole = await env.ASSETS.fetch(new Request(request.url, { method: request.method === 'HEAD' ? 'HEAD' : 'GET' }));
    const headers = new Headers(whole.headers);
    if (whole.status !== 200) return whole;
    headers.set('Accept-Ranges', 'bytes');
    if (!range || request.method !== 'GET' || (!range[1] && !range[2])) return new Response(whole.body, { status: 200, headers });
    const all = await whole.arrayBuffer(), size = all.byteLength;
    const from = range[1] ? Number(range[1]) : Math.max(0, size - Number(range[2]));
    const to = range[1] && range[2] ? Math.min(Number(range[2]), size - 1) : size - 1;
    headers.delete('Content-Length');
    if (from > to || from >= size) { headers.set('Content-Range', 'bytes */' + size); return new Response(null, { status: 416, headers }); }
    headers.set('Content-Range', `bytes ${from}-${to}/${size}`);
    return new Response(all.slice(from, to + 1), { status: 206, headers });
  },
};
