(() => {
  const $ = selector => document.querySelector(selector);
  const all = selector => document.querySelectorAll(selector);
  const repo = 'AlexZander-666/Lefty';
  const description = $('meta[name="description"]');
  const chineseDescription = description.content;
  const release = 'v1.1';
  const packages = {
    win: {
      pattern: '*-win-x64.zip',
      advice: [
        '适用于 Windows 11 x64。v1.1 发布于更名前，完整解压后打开 ZBW.exe，保留同目录文件。标准版自带运行时，程序尚未签名。',
        'For Windows 11 x64. Extract the entire ZIP and keep the files together. The v1.1 release predates the rename, so open ZBW.exe. This unsigned build includes its runtime.'
      ]
    },
    mac: {
      pattern: '*-macos-universal.zip',
      advice: [
        '适用于 macOS 13 及以上的 Apple 芯片和 Intel Mac。v1.1 发布于更名前，解压后在 Finder 打开 ZBW.app。此预览版未经 Apple 公证，系统可能限制打开。',
        'For Apple silicon and Intel Macs on macOS 13 or later. The v1.1 release predates the rename, so extract the ZIP and open ZBW.app in Finder. macOS may block this preview because it is not notarized.'
      ]
    },
    source: {
      advice: [
        'Git 会把默认分支克隆到当前目录下的 Lefty 文件夹。需先安装 Git。源码需要自行构建，内容可能与发布版不同。',
        'Install Git first. The command clones the default branch into a Lefty folder. Build it from source following the repository instructions. It may differ from the release.'
      ]
    }
  };
  const command = $('#command');
  const copy = $('#copy');
  const version = $('#version');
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
    const {pattern, advice} = packages[os];
    for (const button of all('[data-os]')) button.setAttribute('aria-pressed', String(button.dataset.os === os));
    command.textContent = pattern
      ? 'gh release download ' + release + ' -R ' + repo + ' -p "' + pattern + '"'
      : 'gh repo clone ' + repo;
    $('#version span').textContent = pattern ? release : 'main';
    $('#manual').href = version.href = 'https://github.com/' + repo + (pattern ? '/releases/tag/' + release : '');
    $('#instructions').textContent = t(...advice);
  }
  for (const button of all('[data-os]')) button.onclick = () => selectPlatform(button.dataset.os);
  $('#help').onclick = () => download.showModal();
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
    description.content = t(chineseDescription, 'Lefty is a bilingual writing assistant for Windows and macOS. Jot down ideas with Ctrl+1, capture text from your screen and edit drafts on your device.');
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
