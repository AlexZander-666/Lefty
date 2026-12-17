// Serve a single seekable media URL using content-addressed Pages assets.
function byteRange(header, size) {
  const match = /^bytes=(\d*)-(\d*)$/i.exec(header.trim());
  if (!match || !(match[1] || match[2])) return null;
  const start = match[1] ? Number(match[1]) : Math.max(0, size - Number(match[2]));
  const end = match[1] && match[2] ? Math.min(Number(match[2]), size - 1) : size - 1;
  return start <= end ? [start, end] : null;
}

async function sendParts(assets, origin, video, start, end, writable) {
  try {
    for (let i = Math.floor(start / video.chunk); i <= Math.floor(end / video.chunk); ++i) {
      const base = i * video.chunk;
      const size = Math.min(video.chunk, video.size - base);
      const lo = Math.max(0, start - base), hi = Math.min(size - 1, end - base);
      const all = !lo && hi === size - 1;
      const headers = all ? {} : {Range:'bytes=' + lo + '-' + hi};
      const response = await assets.fetch(new Request(origin + video.parts[i], {headers}));
      if (response.status === 200 && !all) {
        // Some Pages asset backends ignore Range. Limit buffering to one part.
        const data = new Uint8Array(await response.arrayBuffer());
        if (data.length !== size) throw Error('Unexpected part length');
        const writer = writable.getWriter();
        try { await writer.write(data.subarray(lo, hi + 1)); }
        finally { writer.releaseLock(); }
      } else {
        if (response.status !== 200 && !(response.status === 206 &&
            response.headers.get('Content-Range') === 'bytes ' + lo + '-' + hi + '/' + size))
          throw Error('Unexpected part response');
        await response.body.pipeTo(writable, {preventClose:true});
      }
    }
    await writable.close();
  } catch (error) {
    await writable.abort(error).catch(() => {});
  }
}

export default {
  async fetch(request, env, ctx) {
    const url = new URL(request.url);
    const video = mediaFiles[url.pathname];
    if (!video) return catalogHandler.fetch(request, env, ctx);
    if (!['GET','HEAD'].includes(request.method))
      return new Response(null, {status:405,headers:{Allow:'GET, HEAD'}});
    const etag = '"' + video.digest + '"';
    const headers = {'Content-Type':video.mime, 'Accept-Ranges':'bytes', ETag:etag,
                     'Cache-Control':'public, max-age=0, must-revalidate'};
    if (request.headers.get('If-None-Match') === etag)
      return new Response(null, {status:304, headers});
    const validator = request.headers.get('If-Range');
    const range = (!validator || validator === etag) && request.headers.get('Range');
    const span = range ? byteRange(range, video.size) : [0, video.size - 1];
    if (!span) return new Response(null, {status:416,
      headers:{...headers,'Content-Range':'bytes */' + video.size}});
    const [start,end] = span, length = end - start + 1;
    const options = {status:range ? 206 : 200, headers};
    headers['Content-Length'] = String(length);
    if (range) headers['Content-Range'] = 'bytes ' + start + '-' + end + '/' + video.size;
    if (request.method === 'HEAD') return new Response(null, options);
    const {readable, writable} = new FixedLengthStream(length);
    ctx.waitUntil(sendParts(env.ASSETS, url.origin, video, start, end, writable));
    return new Response(readable, options);
  }
};
