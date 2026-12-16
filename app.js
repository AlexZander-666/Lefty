(() => {
  const $ = selector => document.querySelector(selector);
  const all = selector => document.querySelectorAll(selector);
  const repo = 'AlexZander-666/Lefty';
  const description = $('meta[name="description"]');
  const chineseDescription = description.content;
  const github = 'https://github.com/' + repo;
  const suffixes = { win: 'win-x64', mac: 'macos-universal', source: 'source' };
  const links = all('#download [data-package]');
  const latest = github + '/releases/latest';
  const command = $('#command');
  const copy = $('#copy');
  const language = $('#language');
  const reader = $('#reader');
  const download = $('#download');
  const support = $('#support');
  const english = () => document.documentElement.lang === 'en';
  const t = (zh, en) => english() ? en : zh;
  let platform = /Mac/.test(navigator.userAgentData?.platform || navigator.platform) ? 'mac' : 'win';
  let timer, attempt = 0;

  function resetCopy() {
    attempt++;
    clearTimeout(timer);
    copy.classList.remove('done');
    $('#copy use').setAttribute('href', '#copy-icon');
    $('#copy span').textContent = t('复制', 'Copy');
    copy.title = t('复制命令', 'Copy command');
    $('#fallback').hidden = true;
  }
  copy.onclick = async () => {
    resetCopy();
    const id = attempt;
    try {
      await navigator.clipboard.writeText(command.textContent);
      if (id !== attempt) return;
      copy.classList.add('done');
      document.dispatchEvent(new Event('copied'));
      $('#copy use').setAttribute('href', '#tick');
      $('#copy span').textContent = t('已复制', 'Copied');
    } catch {
      if (id !== attempt) return;
      command.focus();
      window.getSelection().selectAllChildren(command);
      $('#fallback').hidden = false;
    }
    timer = setTimeout(resetCopy, 3000);
  };

  function selectPlatform(os) {
    platform = os;
    resetCopy();
    const link = [...links].find(a => !a.hidden && a.dataset.package === suffixes[os]);
    for (const button of all('[data-os]')) button.setAttribute('aria-pressed', String(button.dataset.os === os));
    const mac = os === 'mac' || (os === 'source' && /Mac/.test(navigator.platform));
    command.textContent = (mac ? 'open' : 'explorer.exe') + ' "' + (link?.href || latest) + '"';
  }
  for (const button of all('[data-os]')) button.onclick = () => selectPlatform(button.dataset.os);
  function showRelease(tag, assets) {
    $('#lite-note').hidden = true;
    const releaseNumber = tag.replace(/^v/, '');
    let binaries = 0;
    for (const link of links) {
      const suffix = link.dataset.package;
      link.hidden = true;
      link.removeAttribute('href');
      if (suffix === 'source') {
        link.href = github + '/archive/refs/tags/' + tag + '.zip';
      } else {
        const matches = assets.filter(asset => asset.state === 'uploaded' && asset.size > 0 &&
          ['Lefty', 'ZBW', 'Luobi'].some(name =>
            asset.name === name + '-v' + releaseNumber + '-' + suffix + '.zip' ||
            asset.name === name + '-' + releaseNumber + '-' + suffix + '.zip'));
        if (matches.length !== 1) continue;
        link.href = github + '/releases/download/' + tag + '/' + matches[0].name;
        binaries++;
        if (suffix === 'win-x64-lite') $('#lite-note').hidden = false;
      }
      link.querySelector('small').textContent = tag;
      link.hidden = false;
    }
    $('#release-link').hidden = binaries > 0;
    selectPlatform(platform);
  }
  // Keep a verified version available even when the release API is unreachable.
  showRelease('v1.3', [{name: 'Lefty-v1.3-win-x64.zip', state: 'uploaded', size: 194853783}]);
  $('#release-link').hidden = false;
  let request;
  async function refreshRelease() {
    request?.abort();
    const controller = new AbortController();
    request = controller;
    const timeout = setTimeout(() => controller.abort(), 8000);
    try {
      const response = await fetch('https://api.github.com/repos/' + repo + '/releases/latest', {
        cache: 'no-store', signal: controller.signal
      });
      if (!response.ok) return;
      const {tag_name: tag, assets, prerelease, draft} = await response.json();
      if (controller.signal.aborted || prerelease || draft || !Array.isArray(assets) ||
          !assets.every(a => a && typeof a.name === 'string') ||
          typeof tag !== 'string' || !/^v?\d+(?:\.\d+){1,3}$/.test(tag)) return;
      showRelease(tag, assets);
    } catch {
      // Keep the last known links.
    } finally {
      clearTimeout(timeout);
    }
  }
  $('#version').onclick = event => {
    if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
    event.preventDefault();
    download.showModal();
    return refreshRelease();
  };
  refreshRelease();
  const supportKey = 'lefty.support.v1';
  const status = $('#support-status');
  let vote = '', sending = false;
  for (const star of all('.support-star')) {
    star.onclick = async () => {
      if (!support.open) support.showModal();
      if (sending) return;
      sending = true;
      const controller = new AbortController();
      const timeout = setTimeout(() => controller.abort(), 10000);
      try {
        if (vote !== 'done') {
          try { vote = localStorage.getItem(supportKey) || vote; } catch {}
        }
        const recorded = vote === 'done';
        status.textContent = t('正在获取支持数…', 'Checking website support…');
        if (!vote) vote = crypto.randomUUID();
        if (!recorded) {
          try { localStorage.setItem(supportKey, vote); } catch {}
        }
        const response = await fetch('https://lefty-support-az666.pure-lucky666.chatgpt.site/support', {
          method: recorded ? 'GET' : 'POST',
          body: recorded ? undefined : vote,
          credentials: 'omit', referrerPolicy: 'no-referrer', signal: controller.signal
        });
        if (!response.ok) throw new Error();
        const {count} = await response.json();
        if (!Number.isSafeInteger(count) || count < 1) throw new Error();
        vote = 'done';
        try { localStorage.setItem(supportKey, vote); } catch {}
        status.textContent = t('已支持 · 网站支持数 ', 'Supported · Website total ') + count.toLocaleString();
      } catch {
        status.textContent = t('暂时无法确认支持数，请稍后再试。', 'Could not confirm the count. Try again later.');
      } finally {
        clearTimeout(timeout);
        sending = false;
      }
    };
  }
  reader.onclose = () => {
    if (!reader.open && page() !== 'home') location.replace('#home');
  };
  const tutorial = $('#tutorial');
  const video = $('#tutorial video');
  $('#watch').onclick = () => {
    tutorial.showModal();
    $('#tutorial a').hidden = true;
    video.play().catch(error => {
      if (error.name !== 'AbortError') $('#tutorial a').hidden = false;
    });
  };
  video.onerror = () => { $('#tutorial a').hidden = false; };
  tutorial.onclose = () => video.pause();
  for (const popup of [reader, download, support, tutorial]) {
    popup.addEventListener('click', event => {
      if (event.target !== popup) return;
      const box = popup.getBoundingClientRect();
      if (event.clientX < box.left || event.clientX > box.right ||
          event.clientY < box.top || event.clientY > box.bottom) popup.close();
    });
  }

  function page() {
    const key = location.hash.slice(1);
    if (key === 'preview') return 'features';
    return ['features', 'alex'].includes(key) ? key : 'home';
  }

  function showPage(navigate = false) {
    const current = page();
    const home = current === 'home';
    const preview = location.hash === '#preview';
    $('#guide').hidden = preview;
    $('#preview').hidden = !preview;
    for (const link of all('.editions a')) {
      if (link.hash === (preview ? '#preview' : '#features')) link.setAttribute('aria-current', 'page');
      else link.removeAttribute('aria-current');
    }
    for (const section of all('#reader section')) section.hidden = section.id !== current;
    if (home) {
      document.title = t('左助 · Léfty', 'Léfty · Quick notes');
      if (reader.open) reader.close();
      return;
    }
    const title = $('#' + current + '-title');
    reader.setAttribute('aria-labelledby', title.id);
    document.title = title.textContent + t(' · 左助 · Léfty', ' · Léfty');
    if (download.open) download.close();
    if (!reader.open) reader.showModal();
    if (navigate) {
      reader.scrollTop = 0;
      title.focus({preventScroll:true});
    }
  }
  window.addEventListener('hashchange', () => showPage(true));

  for (const node of all('[data-en]')) node.dataset.zh = node.textContent;
  function translate() {
    for (const node of all('[data-en]')) node.textContent = t(node.dataset.zh, node.dataset.en);
    description.content = t(chineseDescription, 'Léfty is a bilingual writing assistant for Windows and macOS. Jot down ideas, capture text from your screen and edit drafts on your device.');
    $('#home h1 a').setAttribute('aria-label', t('左助 · Léfty', 'Léfty'));
    language.lang = t('en', 'zh-CN');
    $('#language span').textContent = t('English', '中文');
    language.setAttribute('aria-label', t('Switch to English', '切换到中文'));
    $('.platforms').setAttribute('aria-label', t('下载选项','Download options'));
    $('nav').setAttribute('aria-label', t('星系导航', 'Galaxy navigation'));
    for (const star of all('.support-star')) {
      star.title = t('点我支持左助，网站支持数加一', 'Click me to support Léfty on this site');
      star.setAttribute('aria-label', star.title);
    }
    for (const button of all('dialog form button')) button.setAttribute('aria-label', t('关闭','Close'));
    selectPlatform(platform);
    showPage();
  }
  language.onclick = () => {
    document.documentElement.lang = t('en', 'zh-CN');
    translate();
  };
  translate();
})();
