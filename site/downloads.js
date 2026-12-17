// Shared by the download page and the release catalog generator.
(() => {
  const origin = 'https://github.com/AlexZander-666/Lefty/releases/download/';
  // Legacy native builds must never be routed through a mirror.
  const officialOnly = file => /^Lefty-native-/i.test(file?.name) || /^native-/.test(file?.tag);
  function catalog(releases, bundledWindows) {
    const files = {};
    const stable = releases.filter(r => r && !r.draft && !r.prerelease &&
      typeof r.tag_name === 'string' && /^(native-)?v?\d+(?:\.\d+){1,3}$/.test(r.tag_name) &&
      Array.isArray(r.assets) && Number.isFinite(Date.parse(r.published_at)));
    stable.sort((a,b) => Date.parse(b.published_at) - Date.parse(a.published_at));
    // Full, Lite and macOS can be published separately. Compare their numeric
    // versions independently, retaining the pinned asset on an equal tag.
    if (bundledWindows) stable.unshift(bundledWindows);
    for (const release of stable) {
      const tag = release.tag_name;
      const native = tag.startsWith('native-');
      const number = tag.replace(/^(native-)?v?/, '');
      const prefixes = native ? ['Lefty-native-v' + number] :
        ['Lefty','Luobi','ZBW'].flatMap(p => [p + '-v' + number, p + '-' + number]);
      function find(names) {
        const matches = release.assets.filter(a => a && names.includes(a.name) && a.state === 'uploaded');
        if (matches.length !== 1) return;
        const {name,size,digest} = matches[0];
        if (!Number.isSafeInteger(size) || size <= 0 || size > 2**30 ||
            typeof digest !== 'string' || !/^sha256:[a-f0-9]{64}$/.test(digest)) return;
        return {tag,name,size,digest,url:origin + tag + '/' + name};
      }
      function select(key, names) {
        const current = files[key];
        if (current) {
          if (native !== officialOnly(current)) {
            if (native) return;
          } else if (number.localeCompare(current.tag.replace(/^(native-)?v?/, ''),'en',{numeric:true}) <= 0) return;
        }
        const file = find(names);
        if (file) files[key] = file;
      }
      select('mac',prefixes.map(p => p + '-macos-universal.zip'));
      if (native) continue;
      select('win',['Lefty-v' + number + '-win-x64.zip']);
      select('lite',['Lefty-v' + number + '-win-x64-lite.zip']);
    }
    const tag = files.win?.tag || files.lite?.tag || files.mac?.tag;
    if (tag) files.source = {tag,url:'https://github.com/AlexZander-666/Lefty/archive/refs/tags/' + tag + '.zip'};
    return files;
  }

  const domestic = file => officialOnly(file) ? file.url : 'https://gh-proxy.com/' + file.url;
  async function receive(file, signal, progress, request = fetch) {
    if (officialOnly(file)) throw Error('Use the direct GitHub release link');
    const routes = [domestic(file), 'https://gh-proxy.org/' + file.url];
    const bytes = new Uint8Array(file.size);
    for (const route of routes) {
      signal.throwIfAborted();
      const controller = new AbortController();
      const abort = () => controller.abort();
      signal.addEventListener('abort', abort, {once:true});
      let timer;
      const arm = ms => { clearTimeout(timer); timer = setTimeout(abort, ms); };
      try {
        const host = new URL(route).hostname;
        progress(host,0);
        arm(15000);
        const result = await request(route, {signal:controller.signal,
          credentials:'omit', referrerPolicy:'no-referrer', cache:'no-store', redirect:'error'});
        if (result.status !== 200 || !result.body) throw Error('Unavailable');
        const length = result.headers.get('content-length');
        if (length !== null && Number(length) !== file.size) throw Error('Invalid size');
        const reader = result.body.getReader();
        let offset = 0, last = 0;
        while (true) {
          arm(25000);
          const {done,value} = await reader.read();
          if (done) break;
          if (offset + value.length > file.size) throw Error('Oversize');
          bytes.set(value,offset);
          offset += value.length;
          const percent = Math.floor(offset * 100 / file.size);
          if (percent !== last) progress(host,last = percent);
        }
        clearTimeout(timer);
        if (offset !== file.size) throw Error('Truncated');
        const hash = new Uint8Array(await crypto.subtle.digest('SHA-256',bytes));
        const hex = Array.from(hash,b => b.toString(16).padStart(2,'0')).join('');
        if ('sha256:' + hex !== file.digest) throw Error('Invalid SHA-256');
        signal.throwIfAborted();
        return bytes;
      } catch {
        signal.throwIfAborted();
      } finally {
        clearTimeout(timer);
        signal.removeEventListener('abort',abort);
        abort();
      }
    }
    throw Error('No verified download available');
  }
  const api = {catalog,receive,domestic,officialOnly};
  if (typeof module !== 'undefined') module.exports = api;
  else window.LeftyDownloads = api;
})();
