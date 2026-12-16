// Shared by the download page and the release catalog generator.
(() => {
  const origin = 'https://github.com/AlexZander-666/Lefty/releases/download/';
  // Chrome reported kDangerousHost on the CNB route for this release.
  const liteName = 'Lefty-native-v0.3.0-win-x64.zip';
  const liteDigest = 'sha256:3a9672b898cf61daacc3c8c1132dc546b69cd47a4fd1fccf8b192e75d7840a47';
  const officialOnly = file => file?.name === liteName || file?.digest === liteDigest;
  function catalog(releases) {
    const files = {};
    const stable = releases.filter(r => r && !r.draft && !r.prerelease &&
      typeof r.tag_name === 'string' && /^(native-)?v?\d+(?:\.\d+){1,3}$/.test(r.tag_name) &&
      Array.isArray(r.assets) && Number.isFinite(Date.parse(r.published_at)));
    stable.sort((a,b) => Date.parse(b.published_at) - Date.parse(a.published_at));
    for (const release of stable) {
      const tag = release.tag_name;
      const native = tag.startsWith('native-');
      const number = tag.replace(/^(native-)?v?/, '');
      const prefixes = native ? ['Lefty-native-v' + number] :
        ['Lefty','Luobi','ZBW'].flatMap(p => [p + '-v' + number, p + '-' + number]);
      const suffixes = {win:native ? 'win-x64-full' : 'win-x64',
        lite:native ? 'win-x64' : 'win-x64-lite', mac:'macos-universal'};
      const entries = {};
      for (const [key,suffix] of Object.entries({...suffixes, translation:null})) {
        const names = suffix ? prefixes.map(p => p + '-' + suffix + '.zip') :
          native ? ['Lefty-Translation-win-x64.zip'] : [];
        const matches = release.assets.filter(a => a && names.includes(a.name) && a.state === 'uploaded');
        if (matches.length !== 1) continue;
        const {name,size,digest} = matches[0];
        if (officialOnly(matches[0]) && (tag !== 'native-v0.3.0' || name !== liteName ||
            size !== 1976434 || digest !== liteDigest)) continue;
        if (!Number.isSafeInteger(size) || size <= 0 || size > 2**30 ||
            typeof digest !== 'string' || !/^sha256:[a-f0-9]{64}$/.test(digest)) continue;
        entries[key] = {tag,name,size,digest,url:origin + tag + '/' + name};
      }
      // Keep optional Windows components on the same release as their app.
      if (!files.win && !files.lite && (entries.win || entries.lite)) {
        for (const key of ['win','lite','translation']) if (entries[key]) files[key] = entries[key];
      }
      if (!files.mac && entries.mac) files.mac = entries.mac;
      if (!files.source && (entries.mac || entries.win || entries.lite)) {
        files.source = {tag,url:'https://github.com/AlexZander-666/Lefty/archive/refs/tags/' + tag + '.zip'};
      }
    }
    return files;
  }

  const domestic = file => 'https://cnb.cool/lefty-downloads/lefty/-/releases/download/' + file.tag + '/' + file.name;
  async function receive(file, signal, progress, request = fetch) {
    if (officialOnly(file)) throw Error('Use the direct GitHub release link');
    const routes = [domestic(file), 'https://gh-proxy.org/' + file.url, 'https://gh-proxy.com/' + file.url];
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
          credentials:'omit', referrerPolicy:'no-referrer', cache:'no-store'});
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
