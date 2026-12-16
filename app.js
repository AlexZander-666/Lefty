(() => {
  const $ = selector => document.querySelector(selector);
  const all = selector => document.querySelectorAll(selector);
  const repo = 'AlexZander-666/Lefty';
  const description = $('meta[name="description"]');
  const chineseDescription = description.content;
  const github = 'https://github.com/' + repo;
  const {catalog, receive, domestic} = window.LeftyDownloads;
  const links = all('#download [data-package]');
  const command = $('#command');
  const note = $('#route-status');
  const cancel = $('#cancel-download');
  const manual = $('#manual');
  let active, files = {}, generation = 0;
  const copy = $('#copy');
  const language = $('#language');
  const reader = $('#reader');
  const download = $('#download');
  const support = $('#support');
  const english = () => document.documentElement.lang === 'en';
  const t = (zh, en) => english() ? en : zh;
  const system = navigator.userAgentData?.platform || navigator.platform || '';
  let desktop = /mac/i.test(system) && !(navigator.maxTouchPoints > 1) ? 'mac' :
    /win/i.test(system) ? 'win' : 'other';
  let platform = desktop === 'other' ? 'source' : desktop;
  // A new Mac release can predate the hourly CNB sync. Pin the verified
  // mirror by digest and keep newer builds on their official URL until checked.
  const mirrorMac = 'sha256:0328e0cd6eb2bd05a604a916bcb60411c837280dd0d327110615f5fe2ccd3935';
  const packageUrl = file => file.name.endsWith('-macos-universal.zip') && file.digest !== mirrorMac
    ? file.url : domestic(file);
  const suspended = file => file?.digest === 'sha256:3a9672b898cf61daacc3c8c1132dc546b69cd47a4fd1fccf8b192e75d7840a47' ||
    file?.name === 'Lefty-native-v0.3.0-win-x64.zip';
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
    if (os !== 'source') desktop = os;
    document.documentElement.dataset.desktop = desktop;
    const mac = desktop === 'mac';
    for (const node of [...all('[data-direct]'), ...links]) {
      const key = node.dataset.direct || node.dataset.package;
      node.hidden = !files[key] || (key !== 'source' && (desktop === 'other' || (key === 'mac') !== mac));
    }
    for (const node of all('[data-for]')) node.hidden = node.dataset.for !== desktop;
    $('#mac-note').hidden = !mac || !!files.mac;
    $('#lite-note').hidden = desktop !== 'win' || !!files.lite;
    $('#watch span').textContent = mac ? t('Mac 指南','Mac guide') : t('视频教程','Tutorial');
    $('#watch').setAttribute('aria-controls',mac ? 'reader' : 'tutorial');
    resetCopy();
    for (const button of all('[data-os]')) button.setAttribute('aria-pressed', String(button.dataset.os === os));
    const file = files[os] || (os === 'win' && files.lite);
    const target = os === 'source' ? files.source?.url || github + '/releases/latest'
      : file ? packageUrl(file) : 'https://cnb.cool/lefty-downloads/lefty/-/releases';
    command.textContent = (mac ? 'open' : 'explorer.exe') + ' "' + target + '"';
  }
  for (const button of all('[data-os]')) button.onclick = () => selectPlatform(button.dataset.os);

  function showPackages(items) {
    if (!items.source) return;
    if (suspended(items.lite)) delete items.lite;
    files = items;
    for (const direct of all('[data-direct]')) {
      const file = files[direct.dataset.direct];
      direct.hidden = !file;
      if (file) {
        direct.href = packageUrl(file);
        if (direct.dataset.direct === 'mac') direct.textContent = 'macOS ' + file.tag.replace(/^v/, '');
      }
      else direct.removeAttribute('href');
    }
    for (const link of links) {
      const key = link.dataset.package;
      const file = files[key];
      link.hidden = !file;
      if (!file) {
        link.removeAttribute('href');
        continue;
      }
      link.href = key === 'source' ? file.url : packageUrl(file);
      link.rel = 'noreferrer';
      link.querySelector('small').textContent = file.tag;
    }
    selectPlatform(platform);
  }
  async function refreshRelease() {
    const id = ++generation;
    const controller = new AbortController();
    const timer = setTimeout(() => controller.abort(), 8000);
    const sources = [bundled];
    await Promise.all(['downloads.json','https://api.github.com/repos/' + repo + '/releases?per_page=100'].map(async (url,index) => {
      try {
        const response = await fetch(url, {cache:'no-store', signal:controller.signal, credentials:'omit'});
        if (!response.ok) return;
        const rows = await response.json();
        if (!Array.isArray(rows) || id !== generation) return;
        // Merge per platform. Cached metadata may predate a later Mac upload.
        sources[index + 1] = rows;
        showPackages(catalog(sources.slice().reverse().flat()));
      } catch {
        // The embedded release is usable without either metadata endpoint.
      }
    }));
    clearTimeout(timer);
  }

  async function start(file) {
    if (active || !file || suspended(file)) return;
    const controller = new AbortController();
    active = controller;
    manual.hidden = false;
    $('#domestic').href = domestic(file);
    $('#official').href = file.url;
    cancel.hidden = false;
    $('#save-zip').hidden = true;
    try {
      const bytes = await receive(file,controller.signal,(host,percent) => {
        note.textContent = file.name + ' · ' + host + ' · ' +
          (percent === 100 ? t('校验中…','Verifying…') : percent + '%');
      });
      if (controller.signal.aborted) return;
      const save = $('#save-zip');
      const url = URL.createObjectURL(new Blob([bytes],{type:'application/zip'}));
      save.href = url;
      save.download = file.name;
      save.hidden = false;
      note.textContent = file.name + t(' · SHA-256 校验通过',' · SHA-256 verified');
      save.click();
      setTimeout(() => {
        URL.revokeObjectURL(url);
        if (save.href === url) save.hidden = true;
      }, 120000);
    } catch {
      note.textContent = controller.signal.aborted ? t('已取消下载','Download cancelled') :
        t('自动下载未通过，请选择下方直链。','Automatic download failed. Choose a direct link below.');
    } finally {
      active = null;
      cancel.hidden = true;
    }
  }
  cancel.onclick = () => active?.abort();
  download.onclose = () => {
    active?.abort();
    manual.hidden = true;
    note.textContent = '';
    $('#save-zip').hidden = true;
  };
  for (const link of links) link.onclick = event => {
    if (!$('#auto-route').checked || link.dataset.package === 'source' ||
        event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
    event.preventDefault();
    start(files[link.dataset.package]);
  };
  $('#version').onclick = event => {
    if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
    event.preventDefault();
    download.showModal();
    refreshRelease();
  };
  const bundled = [
    {
      "assets": [
        {
          "digest": "sha256:60c710ce6521e712aa843d932d6ab8b66440f0b23f8980a1d37b20d13aff8049",
          "name": "Lefty-native-v0.3.0-win-x64-full.zip",
          "size": 125367035,
          "state": "uploaded"
        },
        {
          "digest": "sha256:3a9672b898cf61daacc3c8c1132dc546b69cd47a4fd1fccf8b192e75d7840a47",
          "name": "Lefty-native-v0.3.0-win-x64.zip",
          "size": 1976434,
          "state": "uploaded"
        },
        {
          "digest": "sha256:b88a97983af3a6b7ef1a941ef165ed68dc1e80ab77837ebc1ad292ebbc93d3dc",
          "name": "Lefty-Translation-win-x64.zip",
          "size": 123389669,
          "state": "uploaded"
        }
      ],
      "prerelease": false,
      "published_at": "2026-12-16T11:33:15Z",
      "tag_name": "native-v0.3.0"
    },
    {
      "tag_name": "v1.3.2",
      "published_at": "2026-12-16T13:38:18Z",
      "prerelease": false,
      "assets": [
        {
          "digest": "sha256:0328e0cd6eb2bd05a604a916bcb60411c837280dd0d327110615f5fe2ccd3935",
          "name": "Lefty-v1.3.2-macos-universal.zip",
          "size": 3168574,
          "state": "uploaded"
        }
      ]
    }
  ];
  showPackages(catalog(bundled));
  const ready = refreshRelease();
  async function requestedDownload() {
    const key = location.hash.match(/^#download-(win|mac)$/)?.[1];
    if (!key) return;
    history.replaceState(null,'',location.pathname + location.search + '#home');
    selectPlatform(key);
    download.showModal();
    note.textContent = t('正在查找版本…','Checking releases…');
    await Promise.race([ready,new Promise(resolve => setTimeout(resolve,3000))]);
    if (!download.open || active) return;
    const file = files[key] || (key === 'win' && files.lite);
    if (file) start(file);
    else note.textContent = t('当前平台暂未发布安装包。','No package is published for this platform yet.');
  }
  window.addEventListener('hashchange', requestedDownload);
  requestedDownload();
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
    if (desktop === 'mac') { location.hash = '#features'; return; }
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
    const preview = desktop !== 'mac' && location.hash === '#preview';
    $('#guide').hidden = preview || desktop === 'mac';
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
