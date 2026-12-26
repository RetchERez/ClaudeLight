// Runs the packed deck plugins against a pretend Ulanzi Studio, Stream Deck and Stream Dock, all three at the same
// time, and checks what each key is told to show. Run build.ps1 first, it packs them.
//   node tools/test-deck.js
'use strict';
const http = require('http'), crypto = require('crypto'), fs = require('fs'), os = require('os'), path = require('path');
const { spawn } = require('child_process');
const root = path.dirname(__dirname);
const which = process.argv[2];
if (!which) {
  Promise.all(['ulanzi', 'streamdeck', 'streamdock'].map(w => new Promise(r => spawn(process.execPath, [__filename, w], { stdio: 'inherit' }).on('exit', r))))
    .then(codes => process.exit(codes.some(c => c !== 0) ? 1 : 0));
  return;
}
const U = which === 'ulanzi';
const plugin = path.join(root, 'dist', 'decks', which, U ? 'com.ulanzi.claudealert.ulanziPlugin' : 'com.retch.claudealert.sdPlugin');
const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'deck-test-'));
const sleep = ms => new Promise(r => setTimeout(r, ms));
const ACT = 'com.ulanzi.ulanzistudio.claudealert.session';
let sock, got = [], bytes = 0, checks = 0, fails = 0;
const check = (ok, what) => { checks++; if (!ok) { fails++; console.log('FAIL ' + what); } };
const deck = o => fs.writeFileSync(path.join(dir, 'deck.json'), '\uFEFF' + JSON.stringify({ running: true, pid: process.pid, claude: 'working', pets: [], ...o }));
const big = 'x'.repeat(70000);               // forces the long WebSocket frame size
const pulse = n => ({ title: 'T-' + n, color: 'working', pulse: true, blink: false, frames: [0, 1, 2, 3, 4, 5, 6].map(i => n + i) });

function say(o) {
  const b = Buffer.from(JSON.stringify(o)), h = b.length < 126 ? Buffer.from([0x81, b.length]) : Buffer.from([0x81, 126, b.length >> 8, b.length & 255]);
  sock.write(Buffer.concat([h, b]));
}
function parse(state) {
  while (state.buf.length >= 6) {
    const b = state.buf; let n = b[1] & 127, at = 2;
    if (n === 126) { n = b.readUInt16BE(2); at = 4; } else if (n === 127) { n = Number(b.readBigUInt64BE(2)); at = 10; }
    if (b.length < at + 4 + n) return;
    const mask = b.subarray(at, at + 4), body = Buffer.from(b.subarray(at + 4, at + 4 + n));
    for (let i = 0; i < n; i++) body[i] ^= mask[i & 3];
    state.buf = b.subarray(at + 4 + n); bytes += n;
    if ((b[0] & 15) === 1) got.push(JSON.parse(body));
  }
}
const shows = key => got.filter(m => U ? m.cmd === 'state' && m.key === key : m.event === 'setImage' && m.context === 'ctx' + key)
  .map(m => (U ? m.param.statelist[0].data : m.payload.image).replace('data:image/png;base64,', ''));
// What the deck's app says when a key is put on the page, shown, hidden or pressed
const id = key => ({ uuid: ACT, key, actionid: 'id' + key });
const sd = (event, key, device = 'deck1') => { const [column, row] = key.replace(/^b/, '').split('_').map(Number);
  say({ event, action: 'com.retch.claudealert.session', context: 'ctx' + key, device, payload: { controller: 'Keypad', coordinates: { column, row }, isInMultiAction: false, settings: {} } }); };
const add = key => U ? say({ cmd: 'add', ...id(key), param: {} }) : sd('willAppear', key);
const hide = key => U ? say({ cmd: 'setactive', ...id(key), active: false }) : sd('willDisappear', key);
const show = key => U ? say({ cmd: 'setactive', ...id(key), active: true }) : sd('willAppear', key);
const hit = key => U ? say({ cmd: 'run', ...id(key), param: {} }) : sd('keyDown', key);
const last = key => shows(key).pop();
const pic = n => fs.readFileSync(path.join(plugin, 'resources', n + '.png')).toString('base64');

const server = http.createServer();
server.on('upgrade', (req, s) => {
  sock = s; s.on('error', () => {});
  s.write('HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: ' +
    crypto.createHash('sha1').update(req.headers['sec-websocket-key'] + '258EAFA5-E914-47DA-95CA-C5AB0DC85B11').digest('base64') + '\r\n\r\n');
  const st = { buf: Buffer.alloc(0) };
  s.on('data', d => { st.buf = Buffer.concat([st.buf, d]); parse(st); });
});
server.listen(0, '127.0.0.1', async () => {
  deck({ pets: [pulse('a'), { title: 'Ünï "B"', color: 'done', pulse: false, blink: true, frames: ['green', 'white'] }, { title: 'C', color: 'needs', pulse: false, blink: false, frames: [big] }] });
  const child = spawn(process.execPath, [path.join(plugin, 'plugin', 'app.js'), ...(U ? ['127.0.0.1', String(server.address().port), 'en'] :
    ['-port', String(server.address().port), '-pluginUUID', 'ABC123', '-registerEvent', 'registerPlugin', '-info', '{"devices":[]}'])],
    { env: { ...process.env, CLAUDEALERT_DIR: dir }, stdio: 'inherit' });
  let exited = false; child.on('exit', () => { exited = true; });
  await sleep(700);
  check(got[0] && (U ? got[0].cmd === 'connected' && got[0].uuid === 'com.ulanzi.ulanzistudio.claudealert' : got[0].event === 'registerPlugin' && got[0].uuid === 'ABC123'), 'says hello first');
  // Every picture and program the manifest names is really in the package.
  const man = JSON.parse(fs.readFileSync(path.join(plugin, 'manifest.json'), 'utf8')), has = f => fs.existsSync(path.join(plugin, f));
  const pics = [man.Icon, man.CategoryIcon, man.Actions[0].Icon, man.Actions[0].States[0].Image];
  check(has(man.CodePath || man.CodePathWin) && pics.every(f => which === 'streamdeck' ? has(f + '.png') && has(f + '@2x.png') : has(f)), 'the manifest names files that exist');
  // Added out of order: the keys must still fill left to right, top to bottom.
  for (const k of ['0_1', '2_0', '0_0', '1_0']) add(k);
  await sleep(3600);
  const a = shows('0_0');
  check([0, 1, 2, 3, 4, 5, 6].every(i => a.includes('a' + i)), 'a working session pulses through every step');
  check(shows('1_0').includes('white') && shows('1_0').includes('green'), 'a finished session blinks');
  check(last('2_0') === big, 'a waiting session shows steady red');
  check(last('0_1') === pic('blank'), 'spare keys stay dark');
  const n = got.length; hide('0_0'); await sleep(100);
  const hidden = shows('0_0').length; await sleep(900);
  check(shows('0_0').length === hidden, 'nothing is sent to a page that is not showing');
  show('0_0'); await sleep(400);
  check(shows('0_0').length > hidden, 'drawn again when the page comes back');
  hit('1_0'); await sleep(200);
  check(fs.readFileSync(path.join(dir, 'deck-open.txt'), 'utf8') === 'Ünï "B"', 'pressing a key asks for that session');
  deck({ pets: ['g1', 'g2', 'g3', 'g4'].map(x => ({ title: x, color: 'done', frames: [x] })).concat([{ title: 'r', color: 'needs', frames: ['red'] }]) }); await sleep(600);
  check(last('0_0') === 'red' && last('1_0') === 'g1' && last('0_1') === 'g3', 'with too many sessions, red goes first');
  deck({ claude: 'off' }); await sleep(600);
  check(last('0_0') === pic('closed') && last('1_0') === pic('blank'), 'Claude closed');
  deck({ pid: 999999 }); await sleep(5500);
  check(last('0_0') === pic('off'), 'Claude Alert not running');
  if (!U) {
    // A second deck shows all the sessions too, from its own first key.
    deck({ pets: [{ title: 'one', color: 'done', frames: ['p1'] }, { title: 'two', color: 'done', frames: ['p2'] }] });
    sd('willAppear', 'b3_1', 'deck2'); await sleep(600);
    check(last('0_0') === 'p1' && last('1_0') === 'p2' && last('b3_1') === 'p1', 'two decks each show the sessions');
    sd('willDisappear', 'b3_1', 'deck2');
  }
  // Broken or hostile files: the plugin keeps running and shows only pets that make sense.
  const file = path.join(dir, 'deck.json');
  for (const bad of ['', 'null', '[]', '"x"', '{', '{"running":true}', '{"running":true,"pid":-1,"pets":[{}]}', '\0\0\0', '['.repeat(50000), JSON.stringify({ running: true, pid: process.pid, claude: {}, pets: 'x' })]) {
    fs.writeFileSync(file, bad); await sleep(300);
  }
  check(!exited, 'keeps running through broken files');
  const good = { title: 'ok', color: 'done', frames: ['fine'] };
  deck({ pets: [null, 7, { title: 'a' }, { title: 'b', color: 'constructor', frames: ['x'] }, { title: 'c', color: 'done', frames: [{}] }, { title: 'd', color: 'done', frames: ['"><script>'] },
    { title: 'e', color: 'working', pulse: true, frames: ['one'] }, good] }); await sleep(600);
  check(last('0_0') === 'fine' && last('1_0') === pic('blank'), 'only well-formed pets are shown');
  got = []; say({ cmd: 'x' }); say({ event: 'willAppear', context: 5 }); say({ event: 'willAppear', context: 'multi', payload: { isInMultiAction: true } }); say({ event: 'keyDown', context: 'nobody' }); say([]); say(null); say({ cmd: 'clear', param: [null, 5] }); await sleep(300);
  check(!exited, 'keeps running through odd messages');
  if (U) {
  const away = spawn(process.execPath, [path.join(plugin, 'plugin', 'app.js'), '192.0.2.1', '3906'], { stdio: 'ignore' });
  check(await Promise.race([new Promise(r => away.on('exit', c => r(c === 1))), sleep(3000)]) === true, 'refuses to connect to another computer');
  away.kill();
  }
  got = []; bytes = 0; deck({ pets: [pulse('q')] }); await sleep(3000);
  check(got.length <= 20, 'at most about 4 pictures a second per pulsing key, got ' + got.length + ' in 3 s');
  sock.destroy(); await sleep(500);
  check(exited, 'quits when the deck\'s app closes');
  if (!exited) child.kill();
  fs.rmSync(dir, { recursive: true, force: true });
  console.log(fails ? `${which}: ${fails} of ${checks} deck checks failed` : `All ${checks} deck checks passed (${which})`);
  process.exit(fails ? 1 : 0);
});
