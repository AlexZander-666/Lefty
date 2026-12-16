// The examples use only the illustrated card and agenda on this page.
(() => {
  const $ = selector => document.querySelector(selector);
  const all = selector => [...document.querySelectorAll(selector)];
  const t = (zh, en) => document.documentElement.lang === 'en' ? en : zh;
  const tabs = all('.scenes button');
  const reader = $('#reader');
  const sample = $('#sample');
  const undo = $('#undo-mark');
  const marks = all('[data-mark]');
  const actions = [];
  let photo;

  // Reuse the same sample at full resolution for undo, mosaic and PNG export.
  function nightSky() {
    const image = document.createElement('canvas');
    image.width = sample.width;
    image.height = sample.height;
    const c = image.getContext('2d');
    const sky = c.createLinearGradient(0, 0, 0, 340);
    for (const [at, color] of [[0, '#132457'], [.52, '#426698'], [.82, '#d78d91'], [1, '#ffd099']])
      sky.addColorStop(at, color);
    c.fillStyle = sky;
    c.fillRect(0, 0, 960, 384);
    let seed = 2112;
    const random = () => (seed = seed * 16807 % 2147483647) / 2147483647;
    c.fillStyle = 'white';
    for (let i = 0; i < 580; ++i) {
      const r = .6 + random() ** 5 * 2.7;
      c.globalAlpha = .2 + .8 * random();
      c.fillRect(random() * 960, random() * 236, r, r);
    }
    c.globalAlpha = 1;
    c.fillStyle = '#fffadf';
    c.shadowColor = '#fffadf';
    c.shadowBlur = 38;
    c.beginPath();
    c.arc(725, 103, 41, 0, 2 * Math.PI);
    c.fill();
    c.shadowBlur = 0;
    for (const [color, base] of [['#665880', 266], ['#34395e', 298]]) {
      c.fillStyle = color;
      c.beginPath();
      c.moveTo(0, 384);
      for (let x = 0; x <= 975; x += 13)
        c.lineTo(x, base + 20 * Math.sin(x / 75 + base) + random() * 12);
      c.lineTo(960, 384);
      c.fill();
    }
    for (let x = 0; x < 960; x += 44) {
      const y = 285 + Math.floor(random()*68);
      c.fillStyle = '#121e38';
      c.fillRect(x, y, 45, 120);
      c.fillStyle = '#ffc986';
      for (let j = 0; j < 9; ++j)
        if (random() > .55) c.fillRect(x + 6 + j % 3 * 12, y + 12 + Math.floor(j / 3) * 16, 6, 8);
    }
    c.fillStyle = '#101b34';
    c.fillRect(87, 268, 184, 120);
    c.fillRect(112, 232, 7, 38);
    c.fillRect(102, 237, 52, 4);
    c.fillStyle = '#ffc986';
    c.fillRect(125, 293, 63, 39);
    c.fillStyle = '#0c1327bf';
    c.fillRect(718, 295, 208, 64);
    c.font = '600 32px Consolas, monospace';
    c.fillStyle = '#fff';
    c.fillText('21:12', 773, 338);
    return image;
  }

  function paint() {
    const c = sample.getContext('2d');
    if (!c) return;
    photo ??= nightSky();
    c.drawImage(photo, 0, 0);
    c.lineWidth = 7;
    c.strokeStyle = '#ffdb65';
    c.lineCap = c.lineJoin = 'round';
    const activeMarks = new Set();
    for (const mark of actions) {
      if (!activeMarks.delete(mark)) activeMarks.add(mark);
    }
    for (const mark of activeMarks) {
      if (mark === 'box') c.strokeRect(660, 38, 130, 130);
      if (mark === 'pen') {
        c.beginPath();
        c.moveTo(65, 178);
        c.bezierCurveTo(120, 148, 256, 190, 361, 160);
        c.stroke();
      }
      if (mark === 'arrow') {
        c.beginPath();
        c.moveTo(478, 218);
        c.lineTo(632, 124);
        c.lineTo(598, 126);
        c.moveTo(632, 124);
        c.lineTo(616, 154);
        c.stroke();
      }
      if (mark === 'text') {
        c.fillStyle = 'white';
        c.font = '600 40px "Segoe UI", "Microsoft YaHei", sans-serif';
        c.fillText(t('周六，天台见', 'See you on the roof'), 66, 136);
      }
      if (mark === 'mosaic') {
        const tile = document.createElement('canvas');
        tile.width = 12;
        tile.height = 4;
        tile.getContext('2d').drawImage(photo, 718, 295, 208, 64, 0, 0, 12, 4);
        c.imageSmoothingEnabled = false;
        c.drawImage(tile, 718, 295, 208, 64);
      }
    }
    undo.disabled = !actions.length;
    for (const button of marks) button.setAttribute('aria-pressed', String(activeMarks.has(button.dataset.mark)));
  }

  for (const button of marks) button.onclick = () => {
    actions.push(button.dataset.mark);
    paint();
  };
  undo.onclick = () => { actions.pop(); paint(); };
  $('#save-sample').onclick = () => {
    sample.toBlob(blob => {
      if (!blob) return;
      const link = document.createElement('a');
      link.href = URL.createObjectURL(blob);
      link.download = 'Lefty-demo.png';
      link.click();
      setTimeout(() => URL.revokeObjectURL(link.href), 30000);
    }, 'image/png');
  };

  // The preview grows only past the furthest row seen, including partial rows.
  const feed = $('#feed');
  const rail = $('#rail');
  const strip = $('#strip');
  const tip = $('#scroll-tip');
  let furthest = 0, zoom = 1;
  function extend() {
    if (!feed.clientHeight) return;
    furthest = Math.max(furthest, Math.min(1, (feed.scrollTop + feed.clientHeight) / feed.scrollHeight));
    strip.style.height = (furthest * feed.scrollHeight * zoom) + 'px';
  }
  function fitPage() {
    if (!feed.clientWidth || !rail.clientWidth) return;
    zoom = Math.min(rail.clientWidth / feed.clientWidth, rail.clientHeight / feed.scrollHeight);
    const copy = strip.firstElementChild;
    copy.style.width = feed.clientWidth + 'px';
    copy.style.setProperty('--row', getComputedStyle(feed).getPropertyValue('--row'));
    copy.style.transform = 'scale(' + zoom + ')';
    strip.style.width = (feed.clientWidth * zoom) + 'px';
    strip.style.setProperty('--view', (feed.clientHeight * zoom) + 'px');
    extend();
  }
  function resetPage() {
    feed.style.overflowY = '';
    feed.scrollTop = 0;
    furthest = 0;
    tip.textContent = t(tip.dataset.zh, tip.dataset.en);
    strip.replaceChildren(feed.firstElementChild.cloneNode(true));
    fitPage();
  }
  feed.onscroll = extend;
  feed.addEventListener('wheel', () => feed.focus({preventScroll: true}), {passive: true});
  const size = new ResizeObserver(fitPage);
  size.observe(rail);
  size.observe(feed);

  // One physical item moves between the workspace and More. No system hotkeys run here.
  const token = $('#token');
  const dock = $('#dock');
  const drawer = $('#drawer');
  const more = $('.desk-top span');
  const hint = $('#drag-tip');
  let drag;
  function place(slot) {
    slot.append(token);
    token.focus({preventScroll: true});
    hint.textContent = slot === dock
      ? t('已移到首页。再拖回右侧菜单试试。', 'On the workspace. Drag it back to the menu.')
      : t('已收回「还有呢」。快捷键保持不变。', 'Back in More Goodies. The shortcut stays the same.');
  }
  function destination() { return token.parentElement === drawer ? dock : drawer; }
  function cancelDrag() {
    if (!drag) return;
    drag.to.classList.remove('over');
    token.classList.remove('dragging');
    token.style.transform = '';
    drag = null;
  }
  function over(e) {
    function inside(target) {
      const rect = target.getBoundingClientRect();
      return e.clientX >= rect.left && e.clientX <= rect.right && e.clientY >= rect.top && e.clientY <= rect.bottom;
    }
    if (inside(more)) return drag.to === drawer;
    return inside(drag.to.parentElement);
  }
  token.onpointerdown = e => {
    if (!e.isPrimary || e.button !== 0) return;
    token.setPointerCapture(e.pointerId);
    drag = {id: e.pointerId, x: e.clientX, y: e.clientY, to: destination()};
  };
  token.onpointermove = e => {
    if (drag?.id !== e.pointerId) return;
    const dx = e.clientX - drag.x, dy = e.clientY - drag.y;
    if (Math.hypot(dx, dy) > 5) drag.moved = true;
    if (!drag.moved) return;
    token.classList.add('dragging');
    token.style.transform = 'translate(' + dx + 'px,' + dy + 'px)';
    drag.to.classList.toggle('over', over(e));
  };
  token.onpointerup = e => {
    if (drag?.id !== e.pointerId) return;
    const move = over(e) || (!drag.moved && Math.hypot(e.clientX - drag.x, e.clientY - drag.y) <= 5);
    cancelDrag();
    if (move) place(destination());
  };
  token.onlostpointercapture = token.onpointercancel = cancelDrag;
  token.onclick = e => { if (!e.detail) place(destination()); };

  function choose(tab) {
    cancelDrag();
    for (const button of tabs) {
      button.setAttribute('aria-pressed', String(button === tab));
      document.getElementById(button.getAttribute('aria-controls')).hidden = button !== tab;
    }
    if (!$('#stitch').hidden) resetPage();
    if (!$('#annotate').hidden) paint();
  }
  for (const tab of tabs) tab.onclick = () => choose(tab);
  function active() { return reader.open && location.hash === '#preview'; }
  function show() { if (active()) choose($('.scenes [aria-pressed=true]')); }
  window.addEventListener('hashchange', show);
  document.addEventListener('lefty-language', show);
  reader.addEventListener('close', () => {
    cancelDrag();
    actions.length = 0;
    drawer.append(token);
    hint.textContent = t(hint.dataset.zh, hint.dataset.en);
    for (const tab of tabs) tab.setAttribute('aria-pressed', String(tab === tabs[0]));
  });
  reader.addEventListener('keydown', e => {
    if (!active() || e.altKey || e.metaKey || e.shiftKey || e.isComposing) return;
    const key = e.key.toLowerCase();
    if (drag && key === 'escape') {
      e.preventDefault();
      cancelDrag();
    } else if (!$('#annotate').hidden) {
      const action = e.ctrlKey ? {s: '#save-sample', z: '#undo-mark'}[key] :
        {t: '[data-mark="text"]', m: '[data-mark="mosaic"]'}[key];
      if (!action) return;
      e.preventDefault();
      if (!e.repeat) $(action).click();
    } else if (e.target === feed && key === 'enter') {
      e.preventDefault();
      extend();
      feed.style.overflowY = 'hidden';
      tip.textContent = t('长图已完成。再点「滚动长截图」可重新体验。', 'Capture complete. Select Long shot to try again.');
    }
  });
  show();
})();
