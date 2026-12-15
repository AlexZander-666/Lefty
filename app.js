(() => {
  const $ = selector => document.querySelector(selector);
  const all = selector => document.querySelectorAll(selector);
  const repo = 'AlexZander-666/Lefty';
  const description = $('meta[name="description"]');
  const chineseDescription = description.content;
  const github = 'https://github.com/' + repo;
  const patterns = { win: '*-win-x64.zip', mac: '*-macos-universal.zip' };
  const command = $('#command');
  const copy = $('#copy');
  const language = $('#language');
  const reader = $('#reader');
  const download = $('#download');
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
    const pattern = patterns[os];
    for (const button of all('[data-os]')) button.setAttribute('aria-pressed', String(button.dataset.os === os));
    command.textContent = 'gh release download -R ' + repo +
      (pattern ? ' -p "' + pattern + '"' : ' --archive zip');
  }
  for (const button of all('[data-os]')) button.onclick = () => selectPlatform(button.dataset.os);
  let request;
  $('#help').onclick = async () => {
    request?.abort();
    const controller = new AbortController();
    request = controller;
    const links = all('#download [data-package]');
    for (const link of links) {
      link.hidden = true;
      link.removeAttribute('href');
    }
    $('#release-link').hidden = false;
    $('#lite-note').hidden = true;
    download.showModal();
    const timeout = setTimeout(() => controller.abort(), 8000);
    try {
      const response = await fetch('https://api.github.com/repos/' + repo + '/releases/latest', {
        cache: 'no-store', signal: controller.signal
      });
      if (!response.ok) return;
      const {tag_name: tag, assets, prerelease, draft} = await response.json();
      if (controller.signal.aborted || prerelease || draft || !Array.isArray(assets) ||
          !/^v?\d+(?:\.\d+){1,3}$/.test(tag)) return;
      const releaseNumber = tag.replace(/^v/, '');
      let binaries = 0;
      for (const link of links) {
        const suffix = link.dataset.package;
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
    } catch {
      // Keep the latest release link visible if the API is unreachable or rate-limited.
    } finally {
      clearTimeout(timeout);
    }
  };
  reader.onclose = () => {
    if (!reader.open && page() !== 'home') location.replace('#home');
  };
  for (const popup of [reader, download]) {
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
      document.title = t('左助 · Lefty', 'Lefty · Quick notes');
      if (reader.open) reader.close();
      return;
    }
    const title = $('#' + current + '-title');
    reader.setAttribute('aria-labelledby', title.id);
    document.title = title.textContent + t(' · 左助 · Lefty', ' · Lefty');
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
    description.content = t(chineseDescription, 'Lefty is a bilingual writing assistant for Windows and macOS. Jot down ideas, capture text from your screen and edit drafts on your device.');
    $('#home h1 a').setAttribute('aria-label', t('左助 · Lefty', 'Lefty'));
    language.lang = t('en', 'zh-CN');
    $('#language span').textContent = t('English', '中文');
    language.setAttribute('aria-label', t('Switch to English', '切换到中文'));
    $('.platforms').setAttribute('aria-label', t('下载选项','Download options'));
    $('nav').setAttribute('aria-label', t('星系导航', 'Galaxy navigation'));
    for (const button of all('dialog form button')) button.setAttribute('aria-label', t('关闭','Close'));
    $('#motion').dataset.play = t('播放动画','Play');
    $('#motion').dataset.pause = t('暂停动画','Pause');
    document.dispatchEvent(new Event('languagechange'));
    selectPlatform(platform);
    showPage();
  }
  language.onclick = () => {
    document.documentElement.lang = t('en', 'zh-CN');
    translate();
  };
  translate();
})();
