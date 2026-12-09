#!/usr/bin/env node
// Films the browser editor (Editor/) building an arena and reshaping a ship, for the launch trailer: drives a real headless Chrome with
// scripted mouse moves (and a drawn pointer, which a headless screenshot lacks) and saves a picture after every step.
//
//     node itch/video/capture-editor.mjs <output folder>        (itch/video/capture-trailer.sh editor runs this)
//
// Needs Node 22 or later (for the built-in WebSocket and fetch) and Google Chrome. Writes arena/NNNN.png and ship/NNNN.png, 1920x1080.
import { spawn } from 'node:child_process';
import { mkdirSync, rmSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:http';
import { readFile } from 'node:fs/promises';
import { dirname, extname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { tmpdir } from 'node:os';

const out = resolve(process.argv[2] ?? 'video/capture/editor');
const editorDir = resolve(dirname(fileURLToPath(import.meta.url)), '..', '..', 'Editor');
const CHROME = process.env.CHROME ?? '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome';
const types = { '.html': 'text/html', '.js': 'text/javascript', '.css': 'text/css', '.svg': 'image/svg+xml', '.ttf': 'font/ttf', '.woff2': 'font/woff2' };
const wait = (ms) => new Promise((r) => setTimeout(r, ms));

// the editor needs a web server (modules do not load from file://)
const server = createServer(async (req, res) => {
  try {
    const path = join(editorDir, decodeURIComponent(new URL(req.url, 'http://x').pathname).replace(/\/$/, '/index.html'));
    res.writeHead(200, { 'content-type': types[extname(path)] ?? 'application/octet-stream' });
    res.end(await readFile(path));
  } catch { res.writeHead(404).end(); }
}).listen(0);
const port = server.address().port;
const DEBUG_PORT = 9300 + (process.pid % 600);       // a port of its own, so that a Chrome left over from a failed run cannot get in the way

const profile = join(tmpdir(), `vr-editor-capture-${process.pid}`);
const chrome = spawn(CHROME, ['--headless=new', `--remote-debugging-port=${DEBUG_PORT}`, `--user-data-dir=${profile}`, '--window-size=1920,1080',
  '--hide-scrollbars', '--force-device-scale-factor=1', `http://localhost:${port}/`], { stdio: 'ignore' });
let target;
for (let i = 0; i < 100 && !target; i++) {
  await wait(200);
  try { target = (await (await fetch(`http://localhost:${DEBUG_PORT}/json`)).json()).find((t) => t.type === 'page' && t.url.startsWith(`http://localhost:${port}`)); } catch { /* not up yet */ }
}
if (!target) throw new Error('Chrome did not start');
const socket = new WebSocket(target.webSocketDebuggerUrl);
await new Promise((r) => socket.addEventListener('open', r));
let id = 0;
const pending = new Map();
socket.addEventListener('message', (e) => { const m = JSON.parse(e.data); if (m.id && pending.has(m.id)) { pending.get(m.id)(m); pending.delete(m.id); } });
const send = (method, params = {}) => new Promise((resolve_, reject) => {
  const n = ++id;
  pending.set(n, (m) => (m.error ? reject(new Error(m.error.message)) : resolve_(m.result)));
  socket.send(JSON.stringify({ id: n, method, params }));
});
const run = async (expression) => {
  const r = await send('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true });
  if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description ?? 'script failed');
  return r.result.value;
};

await send('Emulation.setDeviceMetricsOverride', { width: 1920, height: 1080, deviceScaleFactor: 1, mobile: false });
await send('Page.enable');
for (let i = 0; i < 100 && !(await run('!!window.vrEditor?.ready')); i++) await wait(100);

// a pointer for the picture, drawn into the page
await run(`(() => { const c = document.createElement('div'); c.id = 'film-cursor';
  c.style.cssText = 'position:fixed;z-index:99999;width:26px;height:26px;pointer-events:none;left:-50px;top:-50px;';
  c.innerHTML = '<svg viewBox="0 0 24 24" width="26" height="26"><path d="M3 2l16 9-7 2-3 7z" fill="#fff" stroke="#000" stroke-width="1.5" stroke-linejoin="round"/></svg>';
  document.body.appendChild(c); })()`);

let folder, frame, pointer = [960, 540];
const shot = async () => {
  const r = await send('Page.captureScreenshot', { format: 'png' });
  writeFileSync(join(folder, `${String(frame++).padStart(4, '0')}.png`), Buffer.from(r.data, 'base64'));
};
const hold = async (n) => { for (let i = 0; i < n; i++) await shot(); };
const mouse = (type, [x, y], buttons = 0) => send('Input.dispatchMouseEvent', { type, x, y, button: 'left', buttons, clickCount: type === 'mouseMoved' ? 0 : 1 });
const showPointer = ([x, y]) => run(`(() => { const c = document.getElementById('film-cursor'); c.style.left = '${x - 3}px'; c.style.top = '${y - 2}px'; })()`);
const glide = async (to, steps, buttons = 0) => {
  const from = pointer;
  for (let i = 1; i <= steps; i++) {
    const t = i / steps, e = t * t * (3 - 2 * t);
    pointer = [from[0] + (to[0] - from[0]) * e, from[1] + (to[1] - from[1]) * e];
    await mouse('mouseMoved', pointer, buttons);
    await showPointer(pointer);
    await shot();
  }
};
const drag = async (a, b, steps = 10) => { await glide(a, 8); await mouse('mousePressed', a, 1); await glide(b, steps, 1); await mouse('mouseReleased', b); await shot(); };
const click = async (selector) => {
  const [x, y] = await run(`(() => { const r = document.querySelector(${JSON.stringify(selector)}).getBoundingClientRect(); return [r.left + r.width / 2, r.top + r.height / 2]; })()`);
  await glide([x, y], 12); await mouse('mousePressed', [x, y], 1); await mouse('mouseReleased', [x, y]); await wait(120); await shot();
};
const level = (nx, ny) => run(`(() => { const r = document.getElementById('canvas').getBoundingClientRect(); const [x, y] = vrEditor.view.toScreen(${nx} * 1280, ${ny} * 720); return [r.left + x, r.top + y]; })()`);

// ---- the arena
folder = join(out, 'arena'); rmSync(folder, { recursive: true, force: true }); mkdirSync(folder, { recursive: true }); frame = 0;
await hold(14);                                                  // the first-arena dialog
await click('.cards .card');                                     // Empty frame
await run(`(() => { const s = document.getElementById('symmetry'); s.value = 'both'; s.dispatchEvent(new Event('change')); })()`);
await hold(12);
await click('[data-tool="wall"]');
for (const [a, b] of [[[0.30, 0.22], [0.42, 0.22]], [[0.42, 0.22], [0.42, 0.40]], [[0.20, 0.50], [0.34, 0.50]], [[0.30, 0.34], [0.30, 0.44]]]) {
  await drag(await level(...a), await level(...b)); await hold(6);
}
await click('[data-tool="shapes"]');
const stamp = await level(0.5, 0.5);
await drag(stamp, await level(0.56, 0.5), 14); await hold(6);
await click('[data-tool="select"]');
await glide(await level(0.5, 0.8), 14);
await mouse('mousePressed', pointer, 1); await mouse('mouseReleased', pointer); await wait(150);
await hold(40);
await glide([1000, 700], 12); await hold(10);

// ---- the ship
folder = join(out, 'ship'); rmSync(folder, { recursive: true, force: true }); mkdirSync(folder, { recursive: true }); frame = 0;
await click('#tab-ships');
await hold(4);
await run(`(() => { document.querySelectorAll('.card')[3].id = 'pick'; })()`);   // a ship that comes with the game, to remix
await hold(8);
await click('#pick');
await wait(300);
await hold(14);
const shipAt = (x, y) => run(`(() => { const r = document.getElementById('ship-canvas').getBoundingClientRect(); const [sx, sy] = vrEditor.ships.view.toScreen(${x}, ${y}); return [r.left + sx, r.top + sy]; })()`);
const points = await run('JSON.stringify(vrEditor.ships.editor.points)');
writeFileSync(join(folder, 'points.json'), points);
const pts = JSON.parse(points);
// pull the nose out, then the wings back: each point is dragged by its own handle (mirror keeps the two sides alike)
for (const [i, dx, dy] of [[0, 0, -8], [1, 6, 4], [2, 5, 9]]) {
  if (!pts[i]) continue;
  const from = await shipAt(...pts[i]), to = await shipAt(pts[i][0] + dx, pts[i][1] + dy);
  await drag(from, to, 14); await hold(8);
}
await hold(40);

await send('Browser.close').catch(() => {});
chrome.kill();
server.close();
rmSync(profile, { recursive: true, force: true });
console.log(`pictures in ${out}`);
process.exit(0);
