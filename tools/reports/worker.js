// Takes the reports people send from Cantos PC Tuner ("Report a problem", "My part isn't in the list") and keeps them for half a year.
// What's kept: the text they saw before sending it, the program's version and language, and the day. No address, no cookie, no log.
const KINDS = ['problem', 'part'], MOST = 20000, A_DAY = 200, HALF_A_YEAR = 180 * 86400, LETTERS = 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789';

const say = (status, body) => new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json; charset=utf-8', 'cache-control': 'no-store', 'x-content-type-options': 'nosniff' } });

// The body, but never more than MOST bytes of it. null: too long.
async function read(request) {
  if (!request.body) return '';
  const r = request.body.getReader(), parts = []; let n = 0;
  for (;;) { const { done, value } = await r.read(); if (done) break; n += value.length; if (n > MOST) { await r.cancel(); return null; } parts.push(value); }
  const all = new Uint8Array(n); let at = 0; for (const p of parts) { all.set(p, at); at += p.length; }
  return new TextDecoder('utf-8', { fatal: true }).decode(all);
}

// A report as it's kept, or null when it isn't one.
export function check(d) {
  if (!d || typeof d !== 'object' || d.v !== 1 || !KINDS.includes(d.kind) || !/^\d{1,3}\.\d{1,3}\.\d{1,3}$/.test(d.app) || !['en', 'es'].includes(d.lang) || typeof d.text !== 'string') return null;
  const text = d.text.replace(/[\u0000-\u0009\u000b-\u001f\u007f\u202a-\u202e\u2066-\u2069]/g, ' ').trim();
  return text.length < 3 || text.length > 12000 ? null : { kind: d.kind, app: d.app, lang: d.lang, text };
}

export default {
  async fetch(request, env, ctx) {
    if (new URL(request.url).pathname !== '/api/report') return say(404, { error: 'not found' });
    if (request.method !== 'POST') return say(405, { error: 'only POST' });
    if (!(request.headers.get('content-type') || '').startsWith('application/json')) return say(415, { error: 'only JSON' });
    // The address is only used to count, for a minute, and isn't kept.
    const { success } = await env.PACE.limit({ key: request.headers.get('cf-connecting-ip') || 'none' });
    if (!success) return say(429, { error: 'too many' });
    let report; try { const body = await read(request); if (body === null) return say(413, { error: 'too long' }); report = check(JSON.parse(body)); } catch { return say(400, { error: 'not JSON' }); }
    if (!report) return say(400, { error: 'not a report' });
    const day = new Date().toISOString().slice(0, 10), count = 'n:' + day, n = Number(await env.REPORTS.get(count)) || 0;
    if (n >= A_DAY) return say(429, { error: 'too many today' });
    const id = Array.from(crypto.getRandomValues(new Uint8Array(6)), b => LETTERS[b % LETTERS.length]).join('');
    await env.REPORTS.put('r:' + day + ':' + id, JSON.stringify({ id, day, ...report }), { expirationTtl: HALF_A_YEAR });
    await env.REPORTS.put(count, String(n + 1), { expirationTtl: 2 * 86400 });
    if (env.TG_TOKEN && env.TG_CHAT) ctx.waitUntil(tell(env, id, report));
    return say(200, { id });
  },
};

// A word to the maker's own Telegram, if that was set up. Plain text, so nothing in it can be a link in disguise.
async function tell(env, id, r) {
  try { await fetch('https://api.telegram.org/bot' + env.TG_TOKEN + '/sendMessage', { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify({ chat_id: env.TG_CHAT, disable_web_page_preview: true, text: 'Cantos PC Tuner ' + r.app + ': ' + (r.kind === 'part' ? 'a part is missing' : 'a problem') + ' (' + id + ')\n\n' + r.text.slice(0, 600) }) }); } catch { /* it's kept all the same */ }
}
