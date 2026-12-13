// winomarchy bar for Zebar 3 + GlazeWM.
//
// layout.json (edited by Winomarchy Settings) says which widgets show where; theme.css (written by
// Set-OmarchyTheme.ps1) holds the colours. OmarchyHelper keeps state.json up to date (their write stamps,
// hidden tray icons, workspaces without tiling); the bar reads only that small file every two seconds and
// fetches the others when their stamp changes. Clicks run GlazeWM commands, so the bar needs no shell privileges.
//
// Kept cheap on purpose: providers poll slowly, the clock is formatted here once a minute (not every second),
// a provider update re-renders only the widgets that use it, and a widget's DOM is touched only when it changed.
import * as zebar from './vendor/zebar@3.3.1/es2022/zebar.bundle.mjs';      // bundled, see vendor/README.md
import { DateTime } from './vendor/luxon@3.4.4/es2022/luxon.bundle.mjs';   // the version Zebar itself uses

const HELPER = '%LOCALAPPDATA%\\OmarchyHelper';
const SETTINGS = HELPER + '\\OmarchySettings.exe';
const FLOW = '%LOCALAPPDATA%\\FlowLauncher\\Flow.Launcher.exe';
const PER_MONITOR = 10;   // workspaces per monitor (see config.yaml)
const POLL_MS = 2000;     // state.json

const DEFAULT_LAYOUT = {
  left: ['launcher', 'workspaces'],
  center: ['time', 'date', 'media'],
  right: ['tray', 'spacer1', 'memory', 'battery', 'keyboard', 'cpu', 'network', 'bluetooth', 'sound'],
  hidden: ['keyboard', 'network'],
  spacers: { spacer1: 16 },
  font_size: 12.5,
  widget_spacing: 12,
  // time_format / date_format / locale: written by the installer from Windows' regional format; without them
  // the clock uses the Windows locale and its usual short time and long weekday + short date
};

// Nerd Font icons (JetBrainsMono NF)
const ICON = {
  apps: '\u{F003B}',
  memory: '\u{F035B}',
  keyboard: '\u{F030C}',
  play: '\u{F040A}',
  pause: '\u{F03E4}',
  bolt: '\u{F0241}',
  battery: ['\u{F008E}', '\u{F007A}', '\u{F007C}', '\u{F007E}', '\u{F0080}', '\u{F0079}'],
  wifi: ['\u{F091F}', '\u{F0922}', '\u{F0925}', '\u{F0928}'],   // 1-4 bars
  wifiOff: '\u{F092E}',
  ethernet: '\u{F0200}',
  volume: ['\u{F057F}', '\u{F0580}', '\u{F057E}'],              // low, medium, high
  muted: '\u{F0581}',
  bluetooth: '\u{F00AF}',
  bluetoothConnected: '\u{F00B1}',
  bluetoothOff: '\u{F00B2}',
};

const out = {};          // provider outputs by name
let layout = DEFAULT_LAYOUT;
const stamps = { layout: null, theme: null };   // from state.json
let trayHidden = new Set();                      // owner windows of tray icons behind the arrow
let trayOpen = false;
let floatingWs = new Set();                      // workspaces without tiling
let bluetooth = null;                            // { radio: 'on' | 'off', connected: [names] } from OmarchyHelper
const clock = { time: '', date: '' };

// ------------------------------------------------------------------ helpers
const esc = s =>
  String(s == null ? '' : s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]);

function point(cx, cy, r, deg) {
  const a = (deg * Math.PI) / 180;
  return [cx + r * Math.cos(a), cy + r * Math.sin(a)];
}

// SVG arc from deg0 to deg1 (clockwise, 0 = 3 o'clock, y down)
function arc(cx, cy, r, deg0, deg1) {
  const [x0, y0] = point(cx, cy, r, deg0);
  const [x1, y1] = point(cx, cy, r, deg1);
  const large = deg1 - deg0 > 180 ? 1 : 0;
  return `M${x0.toFixed(2)} ${y0.toFixed(2)} A${r} ${r} 0 ${large} 1 ${x1.toFixed(2)} ${y1.toFixed(2)}`;
}

// Font icons advance by one character (8.25 px at the default size), but their shapes are 7-15 px wide and start at
// different points, so they overlapped their neighbours unevenly. ic() puts every icon into a box of the same width
// (.icon, see bar.css) and shifts it so that its shape is centred there; the shape is measured once per icon in the
// bar's font, in em, so it holds at every font size.
const ICON_BOX = 1.15;   // em, as .icon in bar.css
const inkShift = new Map();
function shiftOf(ch) {
  if (inkShift.has(ch)) return inkShift.get(ch);
  const c = document.createElement('canvas').getContext('2d');
  c.font = '100px ' + getComputedStyle(document.body).fontFamily;
  const m = c.measureText(ch);
  const centre = (m.actualBoundingBoxRight - m.actualBoundingBoxLeft) / 2 / 100;
  const shift = ICON_BOX / 2 - centre;
  if (document.fonts.status === 'loaded') inkShift.set(ch, shift);   // measured in the real font: keep it
  return shift;
}
const ic = (ch, color) =>
  `<span class="icon"${color ? ` style="color:${color}"` : ''}><span style="margin-left:${shiftOf(ch).toFixed(3)}em">${ch}</span></span>`;
// once the bar's font is there, measure again and redraw
document.fonts.addEventListener('loadingdone', () => { inkShift.clear(); schedule(); });

function run(command) {
  const g = out.glazewm;
  if (g && g.runCommand) g.runCommand(command).catch(e => console.warn(command, e));
}

const open = (exe, args) => run('shell-exec ' + exe + (args ? ' ' + args : ''));

// ------------------------------------------------------------------ widgets
// Each widget returns { html, cls, click, right, wheel } (all optional); html '' hides it.
const widgets = {
  launcher() {
    return { html: ic(ICON.apps), cls: 'launcher click', click: () => open(FLOW) };
  },

  // Every monitor has its own workspaces 1-10: a block of GlazeWM workspaces (1-10, 11-20, ...; OmarchyHelper
  // gives each monitor its own, see config.yaml); the block is the one of the workspace this monitor shows. 1-5 always show, 6-10 once used on this monitor. Workspaces without
  // tiling (Win+Shift+T) are underlined with dots.
  workspaces() {
    const g = out.glazewm;
    if (!g || !g.currentMonitor) return { html: '' };
    const base = monitorBlock() * PER_MONITOR;
    const here = new Map(g.currentWorkspaces.map(w => [w.name, w]));
    const active = new Map(g.allWorkspaces.map(w => [w.name, w]));
    const focused = g.focusedWorkspace ? g.focusedWorkspace.name : null;
    const names = [];
    for (let n = 1; n <= PER_MONITOR; n++) {
      const name = String(base + n);
      if (n <= 5 || here.has(name)) names.push(name);
    }
    for (const w of g.currentWorkspaces) if (!names.includes(w.name)) names.push(w.name);   // moved here from another monitor
    let html = '';
    for (const name of names) {
      const w = active.get(name);
      const cls = ['ws'];
      if (w && w.children && w.children.length) cls.push('occupied');
      if (w && here.has(name) && w.isDisplayed) cls.push('displayed');
      if (name === focused) cls.push('focused');
      if (w && !here.has(name)) cls.push('elsewhere');
      if (floatingWs.has(name)) cls.push('floating');
      const n = Number(name);
      const label = w && w.displayName ? w.displayName : n > 0 ? String((n - 1) % PER_MONITOR + 1) : name;
      html += `<button class="${cls.join(' ')}" data-ws="${esc(name)}">${esc(label)}</button>`;
    }
    if (g.isPaused) html += `<span class="badge" data-cmd="wm-toggle-pause">PAUSED</span>`;
    for (const m of g.bindingModes || [])
      html += `<span class="badge mode" data-cmd="wm-disable-binding-mode --name ${esc(m.name)}">${esc(m.displayName || m.name)}</span>`;
    return { html, cls: 'workspaces' };
  },

  time() {
    return { html: esc(clock.time) };
  },

  date() {
    return { html: esc(clock.date), cls: 'dim' };
  },

  media() {
    const m = out.media;
    const s = m && (m.currentSession || m.session);
    if (!s || !s.title) return { html: '' };
    const text = s.artist ? `${s.artist} - ${s.title}` : s.title;
    return {
      html: `${ic(s.isPlaying ? ICON.pause : ICON.play)}<span class="title">${esc(text)}</span>`,
      cls: 'media click',
      click: () => m.togglePlayPause(),
      right: () => m.next(),
      title: 'Click: play / pause   Right-click: next',
    };
  },

  // Hidden icons wait behind the arrow: whole apps (Settings > Tray) and single icons (Ctrl+click an icon;
  // Ctrl+click it behind the arrow to bring it back). Zebar names an icon "<owner window>:<uid>" or by its GUID;
  // OmarchyHelper lists the matching "<window>", "<window>:<uid>" and GUIDs in state.json.
  tray() {
    const t = out.systray;
    if (!t || !t.icons || !t.icons.length || !isPrimaryBar()) return { html: '' };
    const img = i => `<img src="${esc(i.iconUrl)}" title="${esc(i.tooltip)}" data-tray="${esc(i.id)}" draggable="false" />`;
    const isHidden = i => {
      const id = String(i.id).toLowerCase();
      return trayHidden.has(id) || trayHidden.has(id.split(':')[0]);
    };
    const shown = t.icons.filter(i => !isHidden(i)), hidden = t.icons.filter(isHidden);
    let html = shown.map(img).join('');
    if (hidden.length) {
      html += `<span class="tray-more" data-tray-toggle title="${hidden.length} hidden - Ctrl+click an icon to hide or show it">${trayOpen ? '\u2039' : '\u203A'}</span>`;
      if (trayOpen) html += `<span class="tray-hidden">${hidden.map(img).join('')}</span>`;
    }
    return { html, cls: 'tray' };
  },

  memory() {
    const m = out.memory;
    if (!m) return { html: '' };
    return {
      html: `${ic(ICON.memory)}<span class="num num-left">${Math.round(m.usage)}%</span>`,
      cls: 'click',
      click: () => open('taskmgr'),
    };
  },

  battery() {
    const b = out.battery;
    if (!b || b.state === 'unknown' || b.chargePercent == null) return { html: '' };
    const p = Math.round(b.chargePercent);
    const icon = b.isCharging ? ICON.bolt : ICON.battery[Math.min(5, Math.floor(p / 20))];
    return { html: `${ic(icon)}<span>${p}%</span>`, cls: p <= 15 && !b.isCharging ? 'alert' : '' };
  },

  keyboard() {
    const k = out.keyboard;
    if (!k || !k.layout) return { html: '' };
    return { html: `${ic(ICON.keyboard)}<span>${esc(k.layout)}</span>` };
  },

  // needle gauge: arc from 7 to 5 o'clock, bright up to the load, needle on the load
  cpu() {
    const c = out.cpu;
    const load = c ? Math.max(0, Math.min(100, Math.round(c.usage))) : -1;
    const hot = load >= 90 ? 'var(--alert)' : 'var(--text)';
    const cx = 9, cy = 10, r = 8;
    const end = 135 + (270 * Math.max(0, load)) / 100;
    const [nx, ny] = point(cx, cy, r - 2.5, end);
    const svg =
      `<span class="icon gauge"><svg viewBox="0 0 18 18">` +
      `<path d="${arc(cx, cy, r, 135, 405)}" stroke="var(--dim)" stroke-width="2.2" fill="none"/>` +
      (load > 0 ? `<path d="${arc(cx, cy, r, 135, end)}" stroke="${hot}" stroke-width="2.2" fill="none"/>` : '') +
      `<line x1="${cx}" y1="${cy}" x2="${nx.toFixed(2)}" y2="${ny.toFixed(2)}" stroke="${hot}" stroke-width="1.8" stroke-linecap="round"/>` +
      `<circle cx="${cx}" cy="${cy}" r="2" fill="${hot}"/></svg></span>`;
    return {
      html: `${svg}<span class="num num-left" style="color:${hot}">${load < 0 ? '--' : load + '%'}</span>`,
      cls: 'click',
      click: () => open('taskmgr'),
      title: 'CPU - click for Task Manager',
    };
  },

  // Network and Bluetooth are separate widgets. The icons are font icons, like memory / battery / keyboard, so
  // they all have the same size.
  network() {
    const n = out.network;
    const iface = n && n.defaultInterface;
    const kind = !iface ? 'none' : iface.type === 'wifi' ? 'wifi' : 'ethernet';
    let icon;
    if (kind === 'ethernet') icon = ic(ICON.ethernet);
    else if (kind === 'none') icon = ic(ICON.wifiOff, 'var(--alert)');
    else {
      const s = n.defaultGateway ? n.defaultGateway.signalStrength || 0 : 0;
      icon = ic(ICON.wifi[s >= 75 ? 3 : s >= 50 ? 2 : s >= 25 ? 1 : 0]);
    }
    const ssid = n && n.defaultGateway && n.defaultGateway.ssid;
    return {
      html: icon,
      cls: 'click',
      click: () => open(SETTINGS, '--panel network --anchor cursor'),
      title: kind === 'none' ? 'Not connected' : ssid ? ssid : iface.friendlyName || 'Connected',
    };
  },

  // State from OmarchyHelper (Zebar has no Bluetooth provider); hidden without a Bluetooth radio.
  bluetooth() {
    const b = bluetooth;
    if (!b || !b.radio) return { html: '' };
    const on = b.radio === 'on', names = (b.connected || []).map(String);
    const icon = !on ? ICON.bluetoothOff : names.length ? ICON.bluetoothConnected : ICON.bluetooth;
    return {
      html: ic(icon, on ? 'var(--text)' : 'var(--dim)'),
      cls: 'click',
      click: () => open('ms-settings:bluetooth'),
      right: () => open(HELPER + '\\OmarchyHelper.exe', '--bluetooth toggle'),
      title: (!on ? 'Bluetooth off' : names.length ? 'Connected: ' + names.join(', ') : 'Bluetooth on, nothing connected') +
        '\nClick: Bluetooth settings   Right-click: Bluetooth ' + (on ? 'off' : 'on'),
    };
  },

  sound() {
    const a = out.audio;
    const d = a && a.defaultPlaybackDevice;
    const volume = d ? Math.round(d.volume) : -1;
    const muted = !!(d && d.isMuted);
    const c = muted || volume < 0 ? 'var(--dim)' : 'var(--text)';
    // a font icon like the other widgets: speaker with 1-3 waves by volume, crossed out when muted
    const glyph = muted ? ICON.muted : ICON.volume[volume < 34 ? 0 : volume < 67 ? 1 : 2];
    const icon = ic(glyph, muted ? 'var(--alert)' : c);
    return {
      html: `${icon}<span class="num num-left" style="color:${c}">${volume < 0 ? '--' : volume + '%'}</span>`,
      cls: 'click',
      click: () => open(SETTINGS, '--panel audio --anchor cursor'),
      right: () => d && a.setMute(!muted, { deviceId: d.deviceId }),
      wheel: up => d && a.setVolume(Math.max(0, Math.min(100, volume + (up ? 2 : -2))), { deviceId: d.deviceId }),
      title: 'Click: sound panel   Scroll: volume   Right-click: mute',
    };
  },
};

// Spacers (Settings > Bar): "spacer1", "spacer2", ... in a position list, their length in layout.spacers.
function widgetFn(id) {
  if (widgets[id]) return widgets[id];
  if (!/^spacer\d+$/.test(id)) return null;
  return () => {
    const px = Math.max(0, Math.min(400, Number((layout.spacers || {})[id]) || 0));
    return { html: `<span class="fill" style="width:${px}px"></span>`, cls: 'spacer' };
  };
}

// The system tray shows on the bar of the Windows main display only (like komorebi-bar's Systray).
function isPrimaryBar() {
  const g = out.glazewm;
  if (!g || !g.currentMonitor) return true;
  return g.currentMonitor.x === 0 && g.currentMonitor.y === 0;
}

// ------------------------------------------------------------------ providers
// Only the providers the layout uses are started, each polling no more often than its widget needs.
// DEPENDS: which widgets a provider update re-renders.
const DEPENDS = {
  glazewm: ['workspaces', 'tray'],   // tray: which monitor this bar is on
  media: ['media'],
  systray: ['tray'],
  memory: ['memory'],
  battery: ['battery'],
  keyboard: ['keyboard'],
  cpu: ['cpu'],
  network: ['network'],
  audio: ['sound'],
};

const usedWidgets = () => [...layout.left, ...layout.center, ...layout.right].filter(w => !layout.hidden.includes(w));

function providerConfigs() {
  const used = new Set(usedWidgets());
  const p = { glazewm: { type: 'glazewm' } };
  if (used.has('media')) p.media = { type: 'media' };
  if (used.has('tray')) p.systray = { type: 'systray' };
  if (used.has('memory')) p.memory = { type: 'memory', refreshInterval: 5000 };
  if (used.has('battery')) p.battery = { type: 'battery', refreshInterval: 30000 };
  if (used.has('keyboard')) p.keyboard = { type: 'keyboard', refreshInterval: 3000 };
  if (used.has('cpu')) p.cpu = { type: 'cpu', refreshInterval: 2000 };
  if (used.has('network')) p.network = { type: 'network', refreshInterval: 10000 };
  if (used.has('sound')) p.audio = { type: 'audio' };
  return p;
}

function startProviders() {
  const configs = providerConfigs();
  for (const name of Object.keys(configs)) {
    let provider;
    try {
      provider = zebar.createProvider(configs[name]);
    } catch (e) {
      console.warn(name, e);
      continue;
    }
    if (provider.output) out[name] = provider.output;
    provider.onOutput(o => { out[name] = o; schedule(DEPENDS[name]); });
    provider.onError(e => { console.warn(name, e); out[name] = null; schedule(DEPENDS[name]); });
  }
}

// Clock and date: formatted here (luxon, like Zebar's date provider) and only when the text can change:
// on the minute, or every second if the time format shows seconds.
function tick() {
  const now = layout.locale ? DateTime.now().setLocale(layout.locale) : DateTime.now();
  const time = layout.time_format ? now.toFormat(layout.time_format) : now.toLocaleString(DateTime.TIME_SIMPLE);
  const date = layout.date_format ? now.toFormat(layout.date_format)
    : now.toLocaleString({ weekday: 'long', day: '2-digit', month: '2-digit', year: 'numeric' });
  if (time !== clock.time || date !== clock.date) {
    clock.time = time;
    clock.date = date;
    schedule(['time', 'date']);
  }
  const seconds = /s/.test(layout.time_format || '');
  const ms = Date.now();
  setTimeout(tick, seconds ? 1000 - (ms % 1000) + 5 : 60000 - (ms % 60000) + 50);
}

// ------------------------------------------------------------------ rendering
// Every widget keeps its own element; it is only touched when its html changes.
const nodes = {};
const handlers = {};
let pending = null;   // widget ids to re-render, or 'all'

function schedule(ids) {
  const first = pending === null;
  if (!ids || pending === 'all') pending = 'all';
  else {
    if (first) pending = new Set();
    for (const id of ids) pending.add(id);
  }
  if (first) requestAnimationFrame(render);
}

function applyLook() {
  const root = document.documentElement.style;
  root.setProperty('--font-size', (layout.font_size || 12.5) + 'px');
  root.setProperty('--spacing', (layout.widget_spacing == null ? 12 : layout.widget_spacing) + 'px');
  document.documentElement.lang = layout.locale || navigator.language;
}

function render() {
  const dirty = pending;
  pending = null;
  for (const side of ['left', 'center', 'right']) {
    const host = document.getElementById(side);
    const ids = (layout[side] || []).filter(id => widgetFn(id) && !layout.hidden.includes(id));
    if (dirty === 'all') {
      // keep DOM order in step with the layout
      ids.forEach((id, i) => {
        let el = nodes[id];
        if (!el) {
          el = nodes[id] = document.createElement('div');
          el.dataset.widget = id;
        }
        if (host.children[i] !== el) host.insertBefore(el, host.children[i] || null);
      });
      while (host.children.length > ids.length) host.removeChild(host.lastChild);
    }
    for (const id of ids) if (dirty === 'all' || dirty.has(id)) renderWidget(id);
  }
}

function renderWidget(id) {
  const el = nodes[id];
  if (!el) return;
  let r;
  try {
    r = widgetFn(id)() || { html: '' };
  } catch (e) {
    console.warn(id, e);
    r = { html: '' };
  }
  const cls = 'w ' + (r.cls || '');
  if (el.className !== cls) el.className = cls;
  if (el._html !== r.html) {
    el._html = r.html;
    el.innerHTML = r.html;
    el.style.display = r.html ? '' : 'none';
  }
  const title = r.title || '';
  if (el.title !== title) el.title = title;
  handlers[id] = r;
}

function widgetOf(target) {
  const el = target.closest('[data-widget]');
  return el ? el.dataset.widget : null;
}

document.addEventListener('click', e => {
  const ws = e.target.closest('[data-ws]');
  if (ws) return focusWorkspace(ws.dataset.ws);
  const cmd = e.target.closest('[data-cmd]');
  if (cmd) return run(cmd.dataset.cmd);
  if (e.target.closest('[data-tray-toggle]')) { trayOpen = !trayOpen; return schedule(['tray']); }
  const tray = e.target.closest('[data-tray]');
  if (tray && e.ctrlKey) return toggleTrayIcon(tray);
  if (tray && out.systray) return out.systray.onLeftClick(tray.dataset.tray);
  const h = handlers[widgetOf(e.target)];
  if (h && h.click) h.click();
});

document.addEventListener('contextmenu', e => {
  e.preventDefault();
  const tray = e.target.closest('[data-tray]');
  if (tray && out.systray) return out.systray.onRightClick(tray.dataset.tray);
  const h = handlers[widgetOf(e.target)];
  if (h && h.right) h.right();
});

document.addEventListener('auxclick', e => {
  const tray = e.target.closest('[data-tray]');
  if (e.button === 1 && tray && out.systray) out.systray.onMiddleClick(tray.dataset.tray);
});

document.addEventListener('wheel', e => {
  const id = widgetOf(e.target);
  if (id === 'workspaces') return cycleWorkspace(e.deltaY > 0);
  const h = handlers[id];
  if (h && h.wheel) h.wheel(e.deltaY < 0);
}, { passive: true });

// Ctrl+click on a tray icon: OmarchyHelper stores it in layout.json (the bar then reloads with it hidden or shown).
// The tooltip goes along as its name for Settings > Tray, reduced to letters, digits and a few safe characters.
function toggleTrayIcon(el) {
  const name = (el.title || '').replace(/[^\p{L}\p{N} .()%-]/gu, ' ').replace(/\s+/g, ' ').trim().slice(0, 60);
  open(HELPER + '\\OmarchyHelper.exe', ('--tray-toggle ' + el.dataset.tray + ' ' + name).trim());
}

// Position of this bar's monitor in GlazeWM's monitor list (= bind_to_monitor index).
function monitorIndex() {
  const g = out.glazewm;
  if (!g || !g.currentMonitor) return 0;
  return Math.max(0, g.allMonitors.findIndex(m => m.id === g.currentMonitor.id));
}

// The block of workspaces this bar's monitor has: that of the workspace it shows (its position if that says nothing).
function monitorBlock() {
  const g = out.glazewm;
  const shown = g && g.currentWorkspaces.find(w => w.isDisplayed);
  const n = shown ? Number(shown.name) : NaN;
  return n >= 1 && n <= 60 ? Math.floor((n - 1) / PER_MONITOR) : monitorIndex();
}

// No workspace is bound to a monitor, so one that is not open yet opens on the focused monitor: focus this one first.
async function focusWorkspace(name) {
  const g = out.glazewm;
  if (!g || !g.runCommand) return;
  try {
    if (!g.allWorkspaces.some(w => w.name === name) && !g.currentMonitor.hasFocus)
      await g.runCommand('focus --monitor ' + monitorIndex());
    await g.runCommand('focus --workspace ' + name);
  } catch (e) { console.warn('focus workspace', name, e); }
}

// Scrolling cycles the open workspaces of this bar's monitor (not of the focused one).
function cycleWorkspace(forward) {
  const g = out.glazewm;
  if (!g || !g.currentWorkspaces.length) return;
  const list = g.currentWorkspaces.map(w => w.name).sort((a, b) => Number(a) - Number(b) || a.localeCompare(b));
  const shown = g.currentWorkspaces.find(w => w.isDisplayed);
  const i = Math.max(0, list.indexOf(shown ? shown.name : list[0]));
  focusWorkspace(list[(i + (forward ? 1 : list.length - 1)) % list.length]);
}

// ------------------------------------------------------------------ layout, theme, state.json
async function readText(file) {
  try {
    const r = await fetch(`./${file}?t=${Date.now()}`, { cache: 'no-store' });
    return r.ok ? await r.text() : null;
  } catch (e) {
    return null;
  }
}

let themeText = null, layoutText = null;

async function loadTheme() {
  const t = await readText('theme.css');
  if (t != null && t !== themeText) {
    themeText = t;
    document.getElementById('theme').textContent = t;
  }
}

// The providers depend on the layout, so a changed layout starts the bar over (Settings changed it).
async function loadLayout(first) {
  const l = await readText('layout.json');
  if (l == null || l === layoutText) return true;
  try {
    const parsed = JSON.parse(l);
    if (!first) return location.reload();
    layoutText = l;
    layout = Object.assign({}, DEFAULT_LAYOUT, parsed);
    if (!Array.isArray(layout.hidden)) layout.hidden = [];
    return true;
  } catch (e) {
    return false;   // half-written: try again next time
  }
}

let missed = 0;
async function poll(first) {
  let s = null;
  try {
    s = JSON.parse(await readText('state.json'));
  } catch (e) {}
  if (!s) {
    // OmarchyHelper not running: fall back to re-reading the files every 10 s
    if (first || ++missed % 5 === 0) {
      await loadTheme();
      await loadLayout(first);
    }
    return;
  }
  if (s.theme !== stamps.theme) {
    stamps.theme = s.theme;
    await loadTheme();
  }
  if (s.layout !== stamps.layout && (await loadLayout(first || stamps.layout === null))) stamps.layout = s.layout;
  const tray = new Set((s.tray || []).map(String));
  const floating = new Set((s.floating || []).map(String));
  const same = (a, b) => a.size === b.size && [...a].every(x => b.has(x));
  if (!same(tray, trayHidden)) {
    trayHidden = tray;
    if (!first) schedule(['tray']);
  }
  if (!same(floating, floatingWs)) {
    floatingWs = floating;
    if (!first) schedule(['workspaces']);
  }
  const bt = s.bluetooth || null;
  if (JSON.stringify(bt) !== JSON.stringify(bluetooth)) {
    bluetooth = bt;
    if (!first) schedule(['bluetooth']);
  }
}

await poll(true);
applyLook();
startProviders();
tick();
schedule();
setInterval(() => poll(false), POLL_MS);
