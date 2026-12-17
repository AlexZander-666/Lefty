const test = require('node:test');
const assert = require('node:assert/strict');
const {createHash} = require('node:crypto');
const root = process.env.LEFTY_SITE || 'site';
const downloads = require(require('node:path').resolve(root,'downloads.js'));
const {catalog, receive} = downloads;

test('Star dialog links to GitHub without counting visits or showing a footer', () => {
  const fs = require('node:fs');
  const popup = fs.readFileSync(root+'/index.html','utf8').match(/<dialog id="support"[\s\S]*?<\/dialog>/)[0];
  assert.doesNotMatch(popup, /<small|<p\b|support-status/);
  assert.match(popup, /href="https:\/\/github.com\/AlexZander-666\/Lefty"/);
  assert.match(popup, /去 GitHub 点 Star/);
  assert.doesNotMatch(fs.readFileSync(root+'/app.js','utf8'), /lefty-support|lefty\.support|support-status|支持数/);
});

test('published pages use the new tutorial and the intended download hosts', () => {
  const fs = require('node:fs');
  const html = fs.readFileSync(root + '/index.html','utf8');
  assert.doesNotMatch(html, /交互演示|Interactive demo|支持左助|preview\.js|cnb\.cool/);
  assert.equal((html.match(/href="https:\/\/gh-proxy\.com\/https:\/\/github\.com\//g) || []).length, 3);
  const player = html.match(/<dialog id="tutorial"[\s\S]*?<\/dialog>/)[0];
  assert.match(player, /<video [^>]*src="lefty-link\.mp4/);
  assert.doesNotMatch(player, /<h2|<track|chapters|film-note|lefty-tutorial\.mp4/);
  assert.match(player, /<button type="submit"/);
  assert.doesNotMatch(fs.readFileSync(root + '/app.js','utf8'), /cnb\.cool/);
});

test('both guides explain reset and repeat downloads in both languages', () => {
  const html = require('node:fs').readFileSync(root + '/index.html','utf8');
  const [macGuide, windowsGuide] = html.split('id="mac-guide"')[1].split('id="guide"');
  for (const guide of [macGuide, windowsGuide]) {
    assert.match(guide, /Back to Basics[^"]*">[^<]*打回原形/);
    assert.match(guide, /download the same version again[^"]*">[^<]*重新下载当前版本/);
  }
  assert.match(macGuide, /Screen Grabs[^"]*">[^<]*拍点啥/);
  assert.doesNotMatch(windowsGuide, /拍点啥|Screen Grabs|Ctrl\+Shift\+B/);
});

const zip = Buffer.from('PK\x03\x04fixture');
const digest = 'sha256:' + createHash('sha256').update(zip).digest('hex');
const asset = name => ({name, state:'uploaded', size:zip.length, digest});
const release = (tag, ...names) => ({tag_name:tag, assets:names.map(asset), draft:false,
  prerelease:false, published_at:tag.startsWith('native') ? '2026-12-16T00:00:00Z' : '2026-12-15T00:00:00Z'});
const native = release('native-v0.4.0', 'Lefty-native-v0.4.0-win-x64-full.zip',
  'Lefty-native-v0.4.0-win-x64.zip', 'Lefty-Translation-win-x64.zip');
const windows = tag => release(tag, 'Lefty-'+tag+'-win-x64.zip', 'Lefty-'+tag+'-win-x64-lite.zip');
const win = windows('v1.3.8');
const github = 'https://github.com/AlexZander-666/Lefty/releases/download/';
const mirror = 'https://gh-proxy.com/';
const mac = release('v1.3', 'Lefty-v1.3-macos-universal.zip','Lefty-v1.3-win-x64.zip');

test('Pages index keeps Mac independently and emits only complete C# Windows pairs', () => {
  const releases = [native, mac, win, {...windows('v1.3.4'), assets: [windows('v1.3.4').assets[0]]}];
  const raw = require('node:child_process').execFileSync(process.platform === 'win32' ? 'python' : 'python3',
    ['-I','scripts/download-catalog.py'], {input:JSON.stringify(releases),encoding:'utf8'});
  const rows = JSON.parse(raw);
  assert.deepEqual(rows.flatMap(r=>r.assets.map(a=>a.name)).sort(),
    [mac.assets[0].name,...win.assets.map(a=>a.name)].sort());
  assert.equal(catalog(rows).win.tag,'v1.3.8');
});

test('select matching C# editions independently of Mac and never substitute Native', () => {
  const items = catalog([native,mac,win]);
  assert.equal(items.win.name,win.assets[0].name);
  assert.equal(items.lite.name,win.assets[1].name);
  assert.equal(items.translation,undefined);
  assert.equal(items.mac.name,mac.assets[0].name);
  assert.equal(items.source.tag,win.tag_name);
  assert.deepEqual(catalog([native]),{});
  assert.equal(catalog([mac]).win.tag,'v1.3');
  assert.equal(catalog([release('native-v0.4.0','Lefty-native-v0.4.0-macos-universal.zip')]).mac.tag,'native-v0.4.0');
});
test('each edition advances independently while invalid metadata and downgrades are ignored', () => {
  const next = windows('v1.3.10');
  const [full,lite] = next.assets;
  const later = {...windows('v1.3.2'),published_at:'2026-12-18T00:00:00Z'};
  for(const bad of [{...next,draft:true},{...next,prerelease:true},{...next,published_at:null},
    ...[[full,full,lite,lite],[{...full,state:'new'},{...lite,digest:null}],
      [{...full,size:0},win.assets[1]]].map(assets=>({...next,assets}))]) {
    const files = catalog([later,bad,win,native]);
    assert.equal(files.win.tag,win.tag_name);
    assert.equal(files.lite.tag,win.tag_name);
  }
  assert.equal(catalog([later,win,next]).win.tag,next.tag_name);
  for (const [key,file,other] of [['win',full,'lite'],['lite',lite,'win']]) {
    const items = catalog([{...next,assets:[file]},win]);
    assert.equal(items[key].tag,next.tag_name);
    assert.equal(items[other].tag,win.tag_name);
  }
});
test('prefer the embedded pair over same-tag replacements while allowing later Mac uploads', () => {
  const changed = {...win,assets:win.assets.map(a=>({...a,size:a.size+1}))};
  const newerMac = release('v1.3.4','Lefty-v1.3.4-macos-universal.zip');
  const files = catalog([native,changed,newerMac],win);
  assert.equal(files.win.size,win.assets[0].size);
  assert.equal(files.lite.size,win.assets[1].size);
  assert.equal(files.mac.tag,newerMac.tag_name);
  assert.equal(files.source.tag,win.tag_name);
});
test('reject draft, prerelease, invalid digest, ambiguous or unrelated packages', () => {
  for (const item of [{...mac,draft:true},{...mac,prerelease:true},{...mac,tag_name:'../../x'},
    {...mac,assets:[mac.assets[0],mac.assets[0]]}, {...mac,assets:[{...mac.assets[0], digest:null}]},
    {...mac,assets:[{...mac.assets[0],size:2**31}]},release('v2.0',mac.assets[0].name)]) {
    assert.equal(catalog([item]).mac,undefined);
  }
});
test('skip unavailable and corrupted responses and save only the verified file',async()=>{
  const item = catalog([mac]).mac;
  const urls=[];
  const data = await receive(item,new AbortController().signal,()=>{},async url=>{
    urls.push(url);
    if (urls.length===1) throw new Error('offline');
    return new Response(zip);
  });
  assert.equal(urls.length,2);
  assert.deepEqual(Buffer.from(data),zip);
  for(const bad of [Buffer.alloc(zip.length),zip.subarray(1),Buffer.alloc(100)]) {
    await assert.rejects(receive(item,new AbortController().signal,()=>{},async()=>new Response(bad)));
  }
});
test('cancellation does not retry', async()=>{
  const controller=new AbortController();
  let calls=0;
  await assert.rejects(receive(catalog([mac]).mac,controller.signal,()=>{},async()=>{
    calls++; controller.abort(); return new Response(zip);
  }));
  assert.equal(calls,1);
});

test('GH-Proxy wraps official desktop assets but never the legacy native ZIP', async () => {
  const items = catalog([win]);
  let calls=0;
  assert.equal(downloads.domestic(items.win),mirror+items.win.url);
  assert.equal(downloads.domestic(items.lite),mirror+items.lite.url);
  for(const item of [native.assets[1],asset('Lefty-native-v0.3.0-win-x64.zip')]) {
    assert.ok(downloads.officialOnly(item));
    await assert.rejects(receive(item,new AbortController().signal,()=>{},async()=>{ calls++; }));
  }
  assert.equal(calls,0);
});

test('three mirror buttons, original GitHub commands and one centered language control', async () => {
  const fs = require('node:fs');
  const vm = require('node:vm');
  const element = () => ({dataset:{},classList:{remove(){}},setAttribute(){},removeAttribute(){},
    addEventListener(){},showModal(){this.open=true;},querySelector(){return {}}});
  const nodes = {}, get = s => nodes[s] ??= element();
  const html = fs.readFileSync(root+'/index.html','utf8');
  const links = [...html.matchAll(/data-package="([^"]+)"/g)].map(m=>({...element(),dataset:{package:m[1]}}));
  assert.deepEqual(links.map(a=>a.dataset.package),['win','lite','mac','source']);
  const header = html.match(/<header class="direct">([\s\S]*?)<\/header>/)[1];
  const pinned = [...header.matchAll(/data-direct="([^"]+)"/g)].map(m=>({...element(),dataset:{direct:m[1]}}));
  assert.deepEqual(pinned.map(a=>a.dataset.direct),['mac','win','lite']);
  assert.equal((header.match(/<a\s/g)||[]).length,3);
  assert.doesNotMatch(html,/支持左助|随手快写，随时截图|id="(?:lite-direct|try|motion)"/);
  assert.equal((html.match(/data-en="Click me!">点我！/g)||[]).length,4);
  const access=html.match(/<div class="access">([\s\S]*?)<\/div>/)[1];
  assert.equal((access.match(/<(?:a|button)\s/g)||[]).length,1);
  assert.match(access,/id="language"/);
  assert.deepEqual([...html.matchAll(/data-os="([^"]+)"/g)].map(m=>m[1]),['win','lite','mac','source']);
  const galaxy = fs.readFileSync(root+'/galaxy.js','utf8');
  assert.doesNotMatch(galaxy,/#motion|motionLabel/);
  assert.match(galaxy,/prefers-reduced-motion/);
  const surfaces = fs.readFileSync(root+'/surfaces.css','utf8');
  assert.match(surfaces,/grid-template-columns:repeat\(3,/);
  assert.match(surfaces,/#home \.access \{ justify-content:center/);
  assert.match(surfaces,/max-width:710px[\s\S]+?\.edition-detail \{ display:none/);
  assert.doesNotMatch(html,/id="version"|下载与语音模型|Downloads & models/);
  assert.ok(html.includes('<header class="direct">') && html.indexOf('<header') < html.indexOf('<main>'));
  assert.doesNotMatch(html,/Lefty-native|Lefty-Translation|native-v|独立翻译组件/);
  const [full,lite] = win.assets.map(a=>github+win.tag_name+'/'+a.name);
  assert.ok(header.includes('href="'+mirror+full+'"'));
  assert.ok(header.includes('href="'+mirror+github+'v1.3.8/Lefty-v1.3.8-macos-universal.zip"'));
  assert.ok(html.includes('explorer.exe "'+full+'"'));
  assert.ok(header.includes('href="'+mirror+lite+'"'));
  assert.ok(html.includes('Both editions include the .NET 8 Desktop Runtime'));
  assert.doesNotMatch(html,/Lite requires|精简版需要另装/);
  assert.match(html,/<label data-for="mac" hidden [^>]*><input [^>]*id="auto-route"/);
  assert.equal((html.match(/href="https:\/\/hf-mirror\.com\//g)||[]).length,2);
  const os = ['win','mac','source','lite'].map(os=>({...element(),dataset:{os}}));
  const stars = Array.from({length:3},element);
  const document = {documentElement:{dataset:{}},querySelector:get,dispatchEvent(){},
    querySelectorAll:s=>s==='[data-os]'?os:s==='[data-direct]'?pinned:s==='.support-star'?stars:s.includes('data-package')?links:[]};
  const window = {...element(),LeftyDownloads:downloads};
  const script = fs.readFileSync(root+'/app.js','utf8');
  assert.doesNotMatch(script,/#lite-direct|#motion|#try\b|支持左助/);
  assert.match(script,/https:\/\/api.github.com\/repos\/.*releases\?per_page=100/);
  async function render(rows,hash='') {
    const assigned=[];
    const location={hash,assign:url=>assigned.push(url)};
    const history={replaceState(){location.hash='#home';}};
    vm.runInNewContext(script,{document,navigator:{platform:'Win32'},location,history,
      window,AbortController,Event,setTimeout:(fn,ms)=>setTimeout(fn,ms).unref(),clearTimeout,
      fetch:async()=>({ok:!!rows,json:async()=>rows})});
    await new Promise(resolve=>setImmediate(resolve));
    return assigned;
  }
  for(const rows of [null,[native,mac,windows('v1.3.2')],[native,win]]) {
    assert.deepEqual(await render(rows,'#download-win'),[full]);
    assert.equal(pinned[1].href,mirror+full);
    assert.equal(get('#command').textContent,'explorer.exe "'+full+'"');
    assert.equal(pinned[2].href,mirror+lite);
    assert.deepEqual(links.slice(0,2).map(a=>a.href),[full,lite]);
    get('#auto-route').checked=true;
    for (const link of links.slice(0,2)) {
      assert.equal(link.hidden,false);
      link.onclick({preventDefault(){assert.fail('Official download was intercepted');}});
    }
  }
  const next = windows('v1.3.10');
  await render([native,next]);
  for (const star of stars) {
    get('#support').open = false;
    star.onclick();
    assert.equal(get('#support').open,true);
  }
  assert.equal(pinned[1].href,mirror+github+next.tag_name+'/'+next.assets[0].name);
  assert.equal(pinned[2].href,mirror+github+next.tag_name+'/'+next.assets[1].name);
  os[3].onclick();
  assert.equal(get('#command').textContent,'explorer.exe "'+links[1].href+'"');
  os[1].onclick();
  assert.ok(!links[2].hidden && links.slice(0,2).every(x=>x.hidden));
  assert.equal(pinned[0].href,mirror+links[2].href);
  assert.ok(pinned.every(x=>!x.hidden));
  assert.match(links[2].href,/^https:\/\/github\.com\/.+macos-universal\.zip$/);
  assert.equal(get('#command').textContent,'open "'+links[2].href+'"');
  assert.match(links[3].href,/^https:\/\/github\.com\//);
  os[0].onclick();
  assert.equal(get('#command').textContent,'explorer.exe "'+links[0].href+'"');
  assert.ok(links[2].hidden);
  os[2].onclick();
  assert.equal(get('#command').textContent,'explorer.exe "'+links[3].href+'"');
  assert.ok(stars.every(star => typeof star.onclick === 'function' && star.title === '点我！'));
  get('#language').onclick();
  assert.ok(stars.every(star => star.title === 'Click me!'));
  get('#language').onclick();
  const laterLite = release('v1.3.11','Lefty-v1.3.11-win-x64-lite.zip');
  const laterMac = release('v1.4.0','Lefty-v1.4.0-macos-universal.zip');
  assert.deepEqual(await render([next,laterLite,laterMac],'#download-lite'),[github+'v1.3.11/'+laterLite.assets[0].name]);
  for(const [button,index,tag] of [[os[0],1,'v1.3.10'],[os[3],2,'v1.3.11'],[os[1],0,'v1.4.0']]){
    button.onclick();
    const origin = pinned[index].href.slice(mirror.length);
    assert.ok(origin.startsWith(github+tag+'/'));
    assert.equal(get('#command').textContent,(index ? 'explorer.exe' : 'open')+' "'+origin+'"');
  }
  for (const [system,points,expected] of [['macOS',0,'mac'],['MacIntel',0,'mac'],['MacIntel',5,'other'],['Windows',0,'win']]) {
    const navigator={userAgentData:{platform:system},maxTouchPoints:points};
    vm.runInNewContext(fs.readFileSync(root+'/app.js','utf8'),{document,navigator,location:{hash:''},
      window,AbortController,Event,setTimeout,clearTimeout,fetch:async()=>({ok:false})});
    await new Promise(resolve=>setImmediate(resolve));
    assert.equal(document.documentElement.dataset.desktop,expected);
    assert.deepEqual(pinned.filter(x=>!x.hidden).map(x=>x.dataset.direct),['mac','win','lite']);
  }
});
