// Claude Alert for Ulanzi Studio: shows Claude Alert's pets on the deck's keys.
// Talks only to Ulanzi Studio on this computer (127.0.0.1) and to two files in Claude Alert's own folder:
//   deck.json       written by Claude Alert: the pets and their pictures
//   deck-open.txt   written here when a key is pressed: the session to open
'use strict';
const net = require('net'), fs = require('fs'), path = require('path'), crypto = require('crypto');
const { spawn } = require('child_process');

const HOST = process.argv[2] || '127.0.0.1', PORT = Number(process.argv[3]) || 3906;
if (!['127.0.0.1', 'localhost', '::1'].includes(HOST)) { console.error('Claude Alert only talks to this computer.'); process.exit(1); }
const MAIN = 'com.ulanzi.ulanzistudio.claudealert';
const LOCAL = process.env.LOCALAPPDATA || '';
const DIR = process.env.CLAUDEALERT_DIR || path.join(LOCAL, 'ClaudeAlert');
const EXE = path.join(LOCAL, 'Programs', 'ClaudeAlert', 'ClaudeAlert.exe');
const ROOT = path.dirname(__dirname);
const pic = n => fs.readFileSync(path.join(ROOT, 'resources', n + '.png')).toString('base64');
const BLANK = pic('blank'), CLOSED = pic('closed'), OFF = pic('off');
const STEP_MS = 250, STEPS = 12;             // one pulse = 12 steps = 3 seconds, like the taskbar

const keys = new Map();                      // context -> { uuid, key, actionid, active, sent }
let data = null, stamp = '', step = 0;

// ---- A small WebSocket client (Ulanzi's Node 20 has none built in) ----
const MAX_MESSAGE = 4 << 20;                 // Studio's messages are a few hundred bytes
let sock = null, ready = false, buf = Buffer.alloc(0), parts = [];
function connect() {
  sock = net.connect(PORT, HOST, () => sock.write(
    `GET / HTTP/1.1\r\nHost: ${HOST}:${PORT}\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n` +
    `Sec-WebSocket-Key: ${crypto.randomBytes(16).toString('base64')}\r\nSec-WebSocket-Version: 13\r\n\r\n`));
  sock.setNoDelay(true);
  sock.on('data', d => { buf = Buffer.concat([buf, d]); read(); });
  sock.on('error', e => console.error(e.message));
  sock.on('close', () => process.exit(0));   // Ulanzi Studio closed; it starts the plugin again itself
}
function frame(op, body) {
  const n = body.length, mask = crypto.randomBytes(4);
  const head = Buffer.alloc(n < 126 ? 2 : n < 65536 ? 4 : 10);
  head[0] = 0x80 | op;
  if (n < 126) head[1] = 0x80 | n;
  else if (n < 65536) { head[1] = 0x80 | 126; head.writeUInt16BE(n, 2); }
  else { head[1] = 0x80 | 127; head.writeBigUInt64BE(BigInt(n), 2); }
  const out = Buffer.from(body);
  for (let i = 0; i < n; i++) out[i] ^= mask[i & 3];
  sock.write(Buffer.concat([head, mask, out]));
}
const send = o => { if (ready) frame(1, Buffer.from(JSON.stringify(o))); };
function read() {
  if (!ready) {
    const i = buf.indexOf('\r\n\r\n');
    if (i < 0) return buf.length > 16384 ? sock.destroy() : undefined;
    if (!buf.toString('latin1', 0, 12).endsWith(' 101')) return sock.destroy();
    buf = buf.subarray(i + 4); ready = true;
    send({ code: 0, cmd: 'connected', uuid: MAIN });
  }
  while (buf.length >= 2) {
    const op = buf[0] & 15, fin = buf[0] & 128;
    let n = buf[1] & 127, at = 2;
    if (n === 126) { if (buf.length < 4) return; n = buf.readUInt16BE(2); at = 4; }
    else if (n === 127) { if (buf.length < 10) return; n = Number(buf.readBigUInt64BE(2)); at = 10; }
    if (n > MAX_MESSAGE) return sock.destroy();
    if (buf.length < at + n) return;
    const body = buf.subarray(at, at + n);
    buf = buf.subarray(at + n);
    if (op === 8) return sock.end();
    if (op === 9) { frame(10, body); continue; }
    if (op === 10) continue;
    parts.push(body);
    if (parts.reduce((s, p) => s + p.length, 0) > MAX_MESSAGE) return sock.destroy();
    if (!fin) continue;
    const text = Buffer.concat(parts).toString('utf8'); parts = [];
    try { onMessage(JSON.parse(text)); } catch (e) { console.error(e); }
  }
}

// ---- Ulanzi Studio ----
const ctx = m => `${m.uuid}___${m.key}___${m.actionid}`;
function onMessage(m) {
  // Studio's own messages get an acknowledgement; its replies (which carry a code) don't.
  if (!m || typeof m !== 'object' || m.code !== undefined || !m.cmd) return;
  send({ code: 0, ...m });
  if (m.cmd === 'clear') {
    for (const p of Array.isArray(m.param) ? m.param : []) keys.delete(ctx({ uuid: m.uuid, ...p }));
    return draw();
  }
  if (!m.key || !m.actionid || m.uuid === MAIN) return;
  if (!keys.has(ctx(m)) && keys.size >= 200) return;
  let k = keys.get(ctx(m));
  if (m.cmd === 'add' || !k) keys.set(ctx(m), k = { uuid: m.uuid, key: m.key, actionid: m.actionid, active: true, sent: '' });
  if (m.cmd === 'setactive') { k.active = m.active !== false && m.active !== 'false'; k.sent = ''; }
  if (m.cmd === 'run') return press(k);
  draw();
}

const place = key => { const [c, r] = String(key).split('_').map(Number); return r * 100 + c; };
const RANK = Object.assign(Object.create(null), { needs: 0, working: 1, done: 2 });

// key position -> what it shows. Keys fill left to right, top to bottom, in taskbar order.
function layout() {
  const spots = [...new Set([...keys.values()].map(k => k.key))].sort((a, b) => place(a) - place(b));
  const map = new Map();
  if (!data || !data.running) { map.set(spots[0], { still: OFF, start: true }); return map; }
  if (data.claude === 'off') { map.set(spots[0], { still: CLOSED }); return map; }
  let pets = data.pets;
  // More sessions than keys: the red and yellow ones go first (sort keeps the order within a color).
  if (pets.length > spots.length) pets = [...pets].sort((a, b) => RANK[a.color] - RANK[b.color]);
  spots.forEach((s, i) => { if (pets[i]) map.set(s, { pet: pets[i] }); });
  return map;
}
function picture(x) {
  if (!x) return BLANK;
  if (x.still) return x.still;
  const f = x.pet.frames, s = step % STEPS;
  if (x.pet.pulse) return f[s <= 6 ? s : STEPS - s];
  return x.pet.blink && step % 10 === 0 ? f[1] : f[0];
}
function draw() {
  if (!ready || !keys.size) return;
  const map = layout();
  for (const k of keys.values()) {
    if (!k.active) continue;
    const img = picture(map.get(k.key));
    if (img === k.sent) continue;            // only send what changed
    k.sent = img;
    const id = { uuid: k.uuid, key: k.key, actionid: k.actionid };
    send({ cmd: 'state', ...id, param: { statelist: [{ ...id, type: 1, data: 'data:image/png;base64,' + img, textData: '', showtext: false }] } });
  }
}
function press(k) {
  const x = layout().get(k.key);
  if (!x) return;
  if (x.start) spawn(EXE, [], { detached: true, stdio: 'ignore' }).on('error', e => console.error(e.message)).unref();
  if (x.pet) fs.writeFile(path.join(DIR, 'deck-open.txt'), x.pet.title, () => {});
}

// ---- Claude Alert ----
const alive = pid => { try { process.kill(pid, 0); return true; } catch (e) { return e.code === 'EPERM'; } };
// Only what a deck.json from Claude Alert can hold; anything else is left out.
const PICTURE = /^[A-Za-z0-9+/]+={0,2}$/, MAX_FILE = 32 << 20;
function checked(d) {
  if (!d || typeof d !== 'object') return null;
  const pets = (Array.isArray(d.pets) ? d.pets : []).slice(0, 100).filter(p =>
    p && typeof p === 'object' && typeof p.title === 'string' && p.title.length <= 1000 && p.color in RANK &&
    Array.isArray(p.frames) && p.frames.length >= (p.pulse ? 7 : p.blink ? 2 : 1) && p.frames.length <= 8 &&
    p.frames.every(f => typeof f === 'string' && f.length < 400000 && PICTURE.test(f)));
  return { running: d.running === true && Number.isInteger(d.pid) && d.pid > 0, pid: d.pid, claude: String(d.claude), pets };
}
function load() {
  const file = path.join(DIR, 'deck.json');
  try {
    const st = fs.statSync(file), s = st.mtimeMs + ':' + st.size;
    if (st.size > MAX_FILE) { data = null; stamp = s; return; }
    if (s !== stamp) { data = checked(JSON.parse(fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, ''))); stamp = s; }
    if (data && data.running && step % 20 === 0 && !alive(data.pid)) data.running = false;
  } catch (e) { if (e.code === 'ENOENT') { data = null; stamp = ''; } }   // caught mid-write: next time
}
load();
setInterval(() => { step++; load(); draw(); }, STEP_MS);
connect();
