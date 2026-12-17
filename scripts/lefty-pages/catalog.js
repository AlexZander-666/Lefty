const source = 'https://alexzander-666.github.io/Lefty/downloads.json';
const mirror = 'https://cnb.cool/lefty-downloads/lefty/-/releases';

function verified(rows, html) {
  const copies = new Map();
  for (const [, payload] of html.matchAll(/Lefty mirror v1\\n(\{.*?\}) --/g)) {
    const record = JSON.parse(JSON.parse('"' + payload + '"'));
    for (const [name, [, digest, size]] of Object.entries(record.files))
      copies.set(name, [digest, size]);
  }
  const result = [];
  for (const row of rows) {
    const tag = row.tag_name;
    if (row.draft || row.prerelease || !/^v\d+(\.\d+){1,3}$/.test(tag) ||
        !Number.isFinite(Date.parse(row.published_at))) continue;
    const get = suffix => {
      const name = 'Lefty-' + tag + '-' + suffix + '.zip';
      const matches = row.assets.filter(a => a.name === name);
      const asset = matches[0], copy = copies.get(name);
      if (matches.length !== 1 || !copy || asset.state !== 'uploaded' ||
          !/^sha256:[a-f0-9]{64}$/.test(asset.digest) || asset.digest !== copy[0] ||
          !Number.isSafeInteger(asset.size) || asset.size <= 0 || asset.size !== copy[1]) return;
      return {name, digest:asset.digest, size:asset.size, state:'uploaded'};
    };
    const win = get('win-x64'), lite = get('win-x64-lite'), mac = get('macos-universal');
    const assets = win && lite ? [win,lite] : [];
    if (mac) assets.push(mac);
    if (assets.length) result.push({tag_name:tag, published_at:row.published_at, assets});
  }
  if (!result.length) throw Error('No matching assets');
  return result;
}

async function read(url) {
  const response = await fetch(url, {signal:AbortSignal.timeout(8000),cf:{cacheTtl:120}});
  if (!response.ok) throw Error('Upstream unavailable');
  return response.text();
}

export default {
  async fetch(request, env, ctx) {
    const url = new URL(request.url);
    if (url.pathname !== '/downloads.json') return env.ASSETS.fetch(request);
    if (!['GET','HEAD'].includes(request.method)) return new Response(null,{status:405});
    const key = new Request(url.origin + '/downloads.json');
    const cache = caches.default;
    let data = await (await cache.match(key))?.json();
    if (!data || Date.now() - data.checked > 300000) {
      try {
        const [json, html] = await Promise.all([read(source),read(mirror)]);
        const rows = verified(JSON.parse(json), html);
        data = {checked:Date.now(), rows};
        ctx.waitUntil(cache.put(key, Response.json(data, {headers:{'Cache-Control':'public, max-age=86400'}})));
      } catch {
        if (!data) return new Response('Mirror check pending',{status:503,headers:{'Cache-Control':'no-store'}});
      }
    }
    return Response.json(data.rows,{headers:{'Cache-Control':'no-store','X-Lefty-Checked':new Date(data.checked).toISOString()}});
  }
};
