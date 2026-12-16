// Camera, seeded spiral and beacon light adapted from AlexZander-666/site. See README.md.
(() => {
  const canvas = document.querySelector('#galaxy');
  const ctx = canvas.getContext('2d');
  if (!ctx) return;

  let seed = 666;
  const random = () => (seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0) / 4294967296;
  const jitter = () => random() + random() + random() - 1.5;
  const tau = Math.PI * 2;
  const colors = ['103,183,235', '144,198,240', '227,245,255', '255,199,143'];

  function glow(c, x, y, r, rgb, gain) {
    const light = c.createRadialGradient(x, y, 0, x, y, r);
    for (const [offset, alpha] of [[0, 1], [.12, .76], [.32, .28], [.58, .08], [1, 0]]) {
      light.addColorStop(offset, 'rgba(' + rgb + ',' + alpha * gain + ')');
    }
    c.fillStyle = light;
    c.fillRect(x-r, y-r, r*2, r*2);
  }

  // Cache fine dust on the disc. The brighter stars get individual 3D projections.
  function disc(size) {
    const image = document.createElement('canvas');
    image.width = image.height = size;
    const c = image.getContext('2d');
    c.translate(size / 2, size / 2);
    c.scale(size / 2000, size / 2000);
    c.globalCompositeOperation = 'lighter';
    // A warm central bulge and three spiral arms with narrow, irregular filaments.
    glow(c, 0, 0, 850, '35,98,144', .55);
    glow(c, 0, 0, 495, '251,199,143', .35);
    glow(c, 0, 0, 260, '255,247,214', .65);
    const arm = (r, i) => i % 3 * tau/3 + 3.6*Math.log(1 + r/235) + .09*Math.sin(r/64 + i%3);
    for (let i = 0; i < 2300; i++) {
      const r = 65 + random() * 825;
      const a = arm(r,i) + jitter()*.34;
      const x = r * Math.cos(a), y = r * Math.sin(a);
      const color = r < 265 || random() < .12 ? '255,179,112' : '69,147,212';
      glow(c, x, y, 18 + random()*144, color, .078 * (1 - (r/900)**3));
    }
    const inks = colors.map(rgb => 'rgb(' + rgb + ')');
    for (let i = 0; i < 174000; i++) {
      const r = 30 + 935 * Math.sqrt(random());
      const spread = random();
      const a = arm(r,i) + jitter()*(.1 + spread**2 * 1.6) +
        (i % 5 - 2)*.071 + .026*Math.sin(r*.045 + i%5);
      const k = Math.min(1, (965-r)/290, .32+r/380);
      const x = r * Math.cos(a), y = r * Math.sin(a);
      const color = random() < (r < 320 ? .57 : .14) ? 3 : random() < .4 ? 2 : i%2;
      const size = .55 + random()**5*1.9;
      c.fillStyle = inks[color];
      c.globalAlpha = k * (.23 + random()**2 * .77);
      c.fillRect(x, y, size, size);
    }
    // Dust lanes break up the luminous gas without darkening the foreground stars.
    c.globalAlpha = 1;
    c.globalCompositeOperation = 'destination-out';
    for (let i = 0; i < 1900; i++) {
      const r = 126 + random()*690;
      const a = arm(r,i) + .19 + jitter()*.09 + .045*Math.sin(r*.049);
      glow(c, r*Math.cos(a), r*Math.sin(a), 10 + random()*46, '0,0,0', .095);
    }
    return image;
  }

  function camera(yaw, pitch) {
    const s = Math.sin(yaw), c = Math.cos(yaw), t = Math.sin(pitch), d = Math.cos(pitch);
    return [c, s*t, -s*d, 0, d, t, s, -c*t, c*d];
  }

  function project(m, x, y, z) {
    const depth = m[2]*x + m[5]*y + m[8]*z;
    const scale = 1 / (1 - .12*depth);
    return [(m[0]*x + m[6]*z)*rx*scale, (m[1]*x + m[4]*y + m[7]*z)*ry*scale];
  }

  function beacon(color, rays) {
    const image = document.createElement('canvas');
    image.width = image.height = 140;
    const c = image.getContext('2d');
    c.translate(70, 70);
    c.globalCompositeOperation = 'lighter';
    glow(c, 0, 0, 70, color, .44);
    glow(c, 0, 0, 25, color, .9);
    c.fillStyle = 'white';
    c.beginPath();
    c.arc(0, 0, 5, 0, tau);
    c.fill();
    if (!rays) return image;
    c.rotate(.23);
    for (let i = 0; i < 4; i++) {
      c.rotate(Math.PI / 2);
      const length = i % 2 ? 40 : 60;
      const beam = c.createLinearGradient(0, 0, length, 0);
      beam.addColorStop(0, '#fff');
      beam.addColorStop(1, '#c3d8ff00');
      c.fillStyle = beam;
      c.beginPath();
      c.moveTo(0, -2.4);
      c.lineTo(length, 0);
      c.lineTo(0, 2.4);
      c.fill();
    }
    return image;
  }

  const stars = [...document.querySelectorAll('nav .star')];
  const home = document.querySelector('#home');
  const motion = document.querySelector('#motion');
  const reduced = matchMedia('(prefers-reduced-motion: reduce)');
  let w, h, rx, ry, tilt, density, trackX, trackY, clearance, bend, shade;
  let pending = false, paused = reduced.matches, held = false;
  let yaw = -.3, pitch = .86, time = 0, phase = 0, last = 0, velocity = 0;
  let pointer, ripple;

  const dust = disc(innerWidth < 650 ? 1280 : 2100);
  const sprites = colors.map(color => [beacon(color, false), beacon(color, true)]);
  const lights = Array.from({length: 460}, (_, i) => {
    const r = .18 + .72 * Math.sqrt(random());
    const a = i%3 * tau/3 + 3.6*Math.log(1 + r/.235) + jitter()*.73;
    const size = .45 + random()**6*1.94;
    return [r*Math.cos(a), jitter()*.09, -r*Math.sin(a), size, sprites[i%6 === 0 ? 3 : i%3][size > 2.05 ? 1 : 0]];
  });

  // Short or narrow screens have no safe path around the ends of the command.
  // There, keep three stars on each side of the disc, drifting along separate arcs.
  function positionStars() {
    stars.forEach((star, i) => {
      const base = Math.PI + (i+.5)*tau/6;
      let x, y;
      if (bend) {
        const a = base + phase + .055*Math.sin(phase*2 + i);
        x = Math.cos(a)*trackX;
        const rise = Math.sin(a);
        y = trackY*rise/Math.sqrt(bend + (1-bend)*rise*rise) - .05*h*Math.cos(a);
      } else {
        const a = base + (w <= 365 ? .045 : .13)*Math.sin(phase*3 + i*2);
        x = Math.cos(a)*trackX;
        const altitude = clearance + (trackY-clearance)*Math.abs(Math.sin(a));
        y = Math.sign(Math.sin(a))*altitude - Math.cos(a)*(trackY-clearance)*.24;
      }
      star.style.transform = 'translate3d(' + (w/2+x) + 'px,' + (h/2+y) + 'px,0)';
    });
  }

  function requestFrame() {
    if (!pending && !document.hidden) {
      pending = true;
      requestAnimationFrame(draw);
    }
  }

  // A thin moving arc of light follows the rotation rather than crossing the text.
  function trail(angle, distance, rgb) {
    const x = rx * distance, y = ry * Math.sin(pitch) * distance;
    ctx.lineWidth = .9;
    for (let i = 0; i < 28; i++) {
      const end = angle - i*.014;
      ctx.strokeStyle = 'rgba(' + rgb + ',' + (.52*(1-i/28)**2) + ')';
      ctx.beginPath();
      ctx.ellipse(0, 0, x, y, 0, end-.015, end);
      ctx.stroke();
    }
    glow(ctx, x*Math.cos(angle), y*Math.sin(angle), 9, rgb, .92);
  }

  function draw(now) {
    pending = false;
    const dt = Math.min(.07, (now - last) / 1000);
    if (!paused && dt < .031) return requestFrame();
    last = now;
    if (!paused) {
      time += dt;
      if (!pointer) {
        yaw += dt*(.032 + velocity);
        velocity *= Math.exp(-dt*3);
      }
      if (!held && !pointer) phase += dt * (.029 + velocity);
    }
    positionStars();
    ctx.setTransform(density, 0, 0, density, 0, 0);
    ctx.clearRect(0, 0, w, h);
    ctx.globalCompositeOperation = 'lighter';
    ctx.save();
    ctx.translate(w/2, h/2);
    ctx.rotate(tilt);
    ctx.save();
    ctx.scale(rx, ry*Math.sin(pitch));
    ctx.rotate(yaw);
    ctx.drawImage(dust, -1, -1, 2, 2);
    ctx.restore();
    trail(time*.21 + yaw, .73, colors[2]);
    trail(time*.16 + yaw + 3.5, .85, colors[3]);
    ctx.restore();

    const view = camera(yaw, pitch);
    const c = Math.cos(tilt), s = Math.sin(tilt);
    lights.forEach(([x, y, z, size, sprite], i) => {
      const [u, v] = project(view, x, y, z);
      let px = w/2 + c*u - s*v, py = h/2 + c*v + s*u;
      if (px < -36 || px > w+36 || py < -36 || py > h+36) return;
      let r = size * (.82 + .18*Math.sin(i + time*1.7)) * (w < 650 ? .7 : 1);
      if (ripple) {
        const dx = px-ripple.x, dy = py-ripple.y;
        const wave = Math.hypot(dx,dy)/Math.max(w,h) - (time-ripple.start)*.52;
        const amount = Math.exp(-wave*wave*1300) * Math.max(0, 1-(time-ripple.start)*.65);
        px += dx * amount * .045;
        py += dy * amount * .045;
        r *= 1 + amount*2;
      }
      ctx.drawImage(sprite, px - r*14, py - r*14, r*28, r*28);
    });
    if (ripple && time-ripple.start > 1.6) ripple = null;
    // Keep the platform controls and status line legible through every rotation.
    ctx.globalCompositeOperation = 'source-over';
    ctx.drawImage(shade, 0, 0, w, h);
    if (!paused && !document.querySelector('dialog[open]')) requestFrame();
  }

  function makeShade(terminal) {
    const image = document.createElement('canvas');
    image.width = Math.ceil(w/4);
    image.height = Math.ceil(h/4);
    const c = image.getContext('2d');
    c.scale(.25, .25);
    const edge = c.createLinearGradient(0, 0, 0, h);
    edge.addColorStop(0, '#020609');
    edge.addColorStop(.13, '#02060900');
    edge.addColorStop(.87, '#02060900');
    edge.addColorStop(1, '#020609');
    c.fillStyle = edge;
    c.fillRect(0, 0, w, h);
    const band = terminal.height/2 + 45;
    c.translate(w/2, h/2);
    const fade = c.createLinearGradient(0, -band-55, 0, band+55);
    const stop = 55/(2*band+110);
    fade.addColorStop(0, '#02060900');
    fade.addColorStop(stop, '#02060996');
    fade.addColorStop(.5, '#02060977');
    fade.addColorStop(1-stop, '#02060996');
    fade.addColorStop(1, '#02060900');
    c.fillStyle = fade;
    c.fillRect(-w/2,-band-55,w,2*band+110);
    c.globalCompositeOperation = 'destination-in';
    const side = terminal.width/2;
    const mask = c.createLinearGradient(-side-82,0,side+82,0);
    mask.addColorStop(0, 'transparent');
    mask.addColorStop(82/(terminal.width+164), 'black');
    mask.addColorStop(1-82/(terminal.width+164), 'black');
    mask.addColorStop(1, 'transparent');
    c.fillStyle = mask;
    c.fillRect(-w/2,-band-55,w,2*band+110);
    return image;
  }

  function resize() {
    w = canvas.clientWidth;
    h = canvas.clientHeight;
    const portrait = w < h*.88;
    tilt = portrait ? -.29 : -.16;
    rx = w * (portrait ? .81 : .63);
    ry = h * (portrait ? .69 : .72);
    density = Math.min(devicePixelRatio, 1.6, 2600 / w);
    canvas.width = Math.round(w*density);
    canvas.height = Math.round(h*density);
    const terminal = home.getBoundingClientRect();
    shade = makeShade(terminal);
    clearance = terminal.height/2 + 102;
    trackX = Math.min(w*.427, w/2 - (w <= 610 ? 46 : 56));
    trackY = Math.min(h/2 - 55, Math.max(h*.33, clearance));
    // Bend the ellipse just enough to clear the command's corners. At the
    // horizontal limit, its rise must cover the label, controls and inclination.
    const limit = (terminal.width/2 + 62)/trackX;
    const rise = (clearance + .05*h)/trackY;
    const safe = (1/limit**2 - 1)*(1/rise**2 - 1);
    bend = limit < 1 && rise < 1 && safe >= .12 ? Math.min(1, safe) : 0;
    positionStars();
    requestFrame();
  }

  function motionLabel() {
    const english = document.documentElement.lang === 'en';
    motion.title = paused ? (english ? 'Play galaxy' : '播放星系') : (english ? 'Pause galaxy' : '暂停星系');
    motion.setAttribute('aria-label', motion.title);
    motion.querySelector('use').setAttribute('href', paused ? '#play' : '#pause');
  }
  function setPaused(value) {
    paused = value;
    velocity = 0;
    ripple = null;
    motionLabel();
    requestFrame();
  }
  function burst(x, y) {
    if (!paused) ripple = {x, y, start:time};
  }

  reduced.addEventListener('change', e => setPaused(e.matches));
  motion.hidden = false;
  motion.onclick = () => setPaused(!paused);
  document.addEventListener('lefty-language', motionLabel);
  document.addEventListener('copied', () => burst(w/2,h/2));
  document.addEventListener('visibilitychange', requestFrame);
  for (const popup of document.querySelectorAll('dialog')) popup.addEventListener('close', requestFrame);
  window.addEventListener('resize', resize);
  new ResizeObserver(resize).observe(home);
  for (const star of stars) {
    if (!star.matches('a, button')) continue;
    star.onpointerenter = () => { held = true; };
    star.onfocus = () => { held = held || star.matches(':focus-visible'); };
    star.onpointerleave = star.onblur = e => {
      held = e.pointerType !== 'touch' && !!document.querySelector('.star:is(a, button):is(:hover, :focus-visible)');
    };
  }
  canvas.onpointerdown = e => {
    if (!e.isPrimary) return;
    canvas.setPointerCapture(e.pointerId);
    pointer = {x:e.clientX, y:e.clientY, at:e.timeStamp};
    velocity = 0;
    burst(e.clientX, e.clientY);
  };
  canvas.onpointermove = e => {
    if (!pointer || !e.isPrimary) return;
    const change = (e.clientX - pointer.x) * .005;
    yaw += change;
    if (!held) phase += change;
    if (!paused) velocity = Math.max(-1.6, Math.min(1.6, change*1000 / Math.max(8,e.timeStamp-pointer.at)));
    pitch = Math.max(.57, Math.min(1.34, pitch + (e.clientY - pointer.y) * .004));
    pointer = {x:e.clientX, y:e.clientY, at:e.timeStamp};
    requestFrame();
  };
  canvas.onlostpointercapture = () => { pointer = null; };
  resize();
  setPaused(paused);
})();
