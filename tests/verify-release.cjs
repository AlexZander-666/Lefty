// From the repository root, run against public release metadata or a saved response:
// gh api 'repos/AlexZander-666/Lefty/releases?per_page=100' | node tests/verify-release.cjs
// Pass the deployed site directory as the first argument to check downloaded files.
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const {catalog, domestic} = require('../site/downloads.js');

const root = process.argv[2] || path.join(__dirname, '../site');
const read = name => fs.readFileSync(path.join(root, name), 'utf8');
const html = read('index.html');
const app = read('app.js');
const releases = JSON.parse(fs.readFileSync(0, 'utf8').replace(/^\uFEFF/, ''));
const latest = catalog(releases);

// Parse only JSON literals. Never execute scripts downloaded from a public site.
function embedded(name) {
  const match = app.match(new RegExp('const ' + name + ' = ([^;]+);'));
  assert.ok(match, 'Missing embedded ' + name);
  return JSON.parse(match[1]);
}
const pinned = catalog(embedded('bundled'), embedded('bundledWindows'));
const links = [...html.matchAll(/<a\s+data-direct="([^"]+)"[^>]*?\shref="([^"]+)"/g)];
assert.equal(links.length, 3);
for (const key of ['mac', 'win', 'lite']) {
  const file = latest[key];
  assert.ok(file, 'Missing published ZIP for ' + key);
  assert.deepEqual(pinned[key], file, key + ' embedded metadata differs from GitHub');
  assert.equal(links.find(m => m[1] === key)?.[2], domestic(file), key + ' mirror URL');
  console.log(key, file.tag, file.size, file.digest);
}
assert.equal(html.match(/<code id="command"[^>]*>([^<]+)<\/code>/)?.[1],
  'explorer.exe "' + latest.win.url + '"', 'Default command differs from GitHub');
