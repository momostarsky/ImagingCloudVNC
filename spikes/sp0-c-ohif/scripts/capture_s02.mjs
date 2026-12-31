#!/usr/bin/env node
// SP0-C S02（CVNA-M0-T09-S02）真实浏览器抓取：驱动本机 Chrome Headless（CDP）加载 OHIF，
// 验证首屏 CT/MR 渲染与窗宽窗位拖拽，并记录浏览器侧请求、控制台与截图。
// 仅写入调用方指定的证据目录（仓库内 docs/verification/artifacts/m0/s02 或 test-results），不进入 src/。

import { spawn } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import process from 'node:process';

function parseArgs(argv) {
  const args = {
    baseUrl: null,
    outDir: null,
    chrome: process.env.CHROME_PATH || 'google-chrome',
    width: 1440,
    height: 900,
    frameTimeoutMs: 60000,
    settleMs: 9000,
  };
  for (let i = 0; i < argv.length; i += 1) {
    const key = argv[i];
    const val = argv[i + 1];
    if (key === '--base-url') { args.baseUrl = val; i += 1; }
    else if (key === '--out-dir') { args.outDir = val; i += 1; }
    else if (key === '--chrome') { args.chrome = val; i += 1; }
    else if (key === '--width') { args.width = Number(val); i += 1; }
    else if (key === '--height') { args.height = Number(val); i += 1; }
    else if (key === '--frame-timeout-ms') { args.frameTimeoutMs = Number(val); i += 1; }
    else if (key === '--settle-ms') { args.settleMs = Number(val); i += 1; }
    else if (key === '--ct-study') { args.ctStudy = val; i += 1; }
    else if (key === '--mr-study') { args.mrStudy = val; i += 1; }
    else { throw new Error(`unknown arg: ${key}`); }
  }
  for (const required of ['baseUrl', 'outDir', 'ctStudy', 'mrStudy']) {
    if (!args[required]) throw new Error(`missing --${required.replace(/[A-Z]/g, c => '-' + c.toLowerCase())}`);
  }
  return args;
}

const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));

class CDP {
  constructor(ws) {
    this.ws = ws;
    this.nextId = 1;
    this.pending = new Map();
    this.handlers = new Map();
    ws.addEventListener('message', event => {
      const msg = JSON.parse(typeof event.data === 'string' ? event.data : event.data.toString());
      if (msg.id) {
        const pending = this.pending.get(msg.id);
        if (!pending) return;
        this.pending.delete(msg.id);
        if (msg.error) pending.reject(new Error(`CDP ${msg.error.message}`));
        else pending.resolve(msg.result);
      } else if (msg.method) {
        for (const handler of this.handlers.get(msg.method) || []) handler(msg.params);
      }
    });
  }

  static async connect(url) {
    const ws = new WebSocket(url);
    await new Promise((resolve, reject) => {
      ws.addEventListener('open', resolve, { once: true });
      ws.addEventListener('error', () => reject(new Error(`websocket error: ${url}`)), { once: true });
    });
    return new CDP(ws);
  }

  on(method, handler) {
    if (!this.handlers.has(method)) this.handlers.set(method, []);
    this.handlers.get(method).push(handler);
  }

  send(method, params = {}) {
    const id = this.nextId;
    this.nextId += 1;
    return new Promise((resolve, reject) => {
      const timer = setTimeout(() => {
        this.pending.delete(id);
        reject(new Error(`CDP timeout: ${method}`));
      }, 30000);
      this.pending.set(id, {
        resolve: value => { clearTimeout(timer); resolve(value); },
        reject: error => { clearTimeout(timer); reject(error); },
      });
      this.ws.send(JSON.stringify({ id, method, params }));
    });
  }

  close() {
    try { this.ws.close(); } catch { /* ignore */ }
  }
}

async function waitForDevTools(userDataDir) {
  const portFile = path.join(userDataDir, 'DevToolsActivePort');
  const deadline = Date.now() + 20000;
  while (Date.now() < deadline) {
    if (fs.existsSync(portFile)) {
      const lines = fs.readFileSync(portFile, 'utf-8').trim().split('\n');
      const port = Number(lines[0]);
      if (port > 0) return port;
    }
    await sleep(150);
  }
  throw new Error('DevToolsActivePort not found');
}

async function waitForPageTarget(port) {
  const deadline = Date.now() + 20000;
  while (Date.now() < deadline) {
    try {
      const response = await fetch(`http://127.0.0.1:${port}/json/list`);
      const targets = await response.json();
      const page = targets.find(target => target.type === 'page' && target.webSocketDebuggerUrl);
      if (page) return page;
    } catch { /* retry */ }
    await sleep(200);
  }
  throw new Error('page target not found');
}

function queryObject(searchParams) {
  const result = {};
  for (const [key, value] of searchParams.entries()) {
    if (!(key in result)) result[key] = value;
    else if (Array.isArray(result[key])) result[key].push(value);
    else result[key] = [result[key], value];
  }
  return result;
}

async function main() {
  const args = parseArgs(process.argv.slice(2));
  fs.mkdirSync(args.outDir, { recursive: true });
  const userDataDir = fs.mkdtempSync(path.join(os.tmpdir(), 'sp0c-chrome-'));
  const chromeLogPath = path.join(args.outDir, 't09-s02-chrome.log');
  const chromeLog = fs.createWriteStream(chromeLogPath, { flags: 'w' });

  const chrome = spawn(args.chrome, [
    '--headless=new',
    '--no-sandbox',
    '--disable-dev-shm-usage',
    '--use-gl=angle',
    '--use-angle=swiftshader',
    '--enable-unsafe-swiftshader',
    '--ignore-gpu-blocklist',
    '--hide-scrollbars',
    '--force-device-scale-factor=1',
    `--window-size=${args.width},${args.height}`,
    '--remote-debugging-port=0',
    `--user-data-dir=${userDataDir}`,
    '--no-first-run',
    '--no-default-browser-check',
    '--disable-background-timer-throttling',
    '--disable-renderer-backgrounding',
    '--disable-backgrounding-occluded-windows',
    'about:blank',
  ], { stdio: ['ignore', 'pipe', 'pipe'] });
  chrome.stdout.on('data', chunk => chromeLog.write(chunk));
  chrome.stderr.on('data', chunk => chromeLog.write(chunk));

  let cdp = null;
  const requests = [];
  const phaseRequests = new Map();
  const consoleEntries = [];
  const failedRequests = [];
  const externalUrls = new Set();
  let currentPhase = 'startup';

  const summary = {
    startedAt: new Date().toISOString(),
    baseUrl: args.baseUrl,
    viewport: { width: args.width, height: args.height },
    chrome: args.chrome,
    studies: {},
    consoleCounts: {},
    externalUrls: [],
    requestsTotal: 0,
    dicomwebRequests: 0,
  };

  try {
    const devtoolsPort = await waitForDevTools(userDataDir);
    const target = await waitForPageTarget(devtoolsPort);
    cdp = await CDP.connect(target.webSocketDebuggerUrl);
    const version = await cdp.send('Browser.getVersion');
    summary.browser = {
      product: version.product,
      protocolVersion: version.protocolVersion,
      jsVersion: version.jsVersion,
      userAgent: version.userAgent,
    };

    await cdp.send('Page.enable');
    await cdp.send('Runtime.enable');
    await cdp.send('Network.enable');
    await cdp.send('Log.enable');
    await cdp.send('Emulation.setDeviceMetricsOverride', {
      width: args.width,
      height: args.height,
      deviceScaleFactor: 1,
      mobile: false,
    });

    let loadResolve = null;
    cdp.on('Page.loadEventFired', () => { if (loadResolve) { loadResolve(); loadResolve = null; } });

    cdp.on('Runtime.consoleAPICalled', params => {
      const text = (params.args || []).map(arg => {
        if (typeof arg.value === 'string') return arg.value;
        if (arg.value !== undefined) return JSON.stringify(arg.value);
        return arg.description || arg.type || '';
      }).join(' ').slice(0, 600);
      consoleEntries.push({ ts: new Date().toISOString(), phase: currentPhase, source: 'console', type: params.type, text });
      summary.consoleCounts[params.type] = (summary.consoleCounts[params.type] || 0) + 1;
    });
    cdp.on('Runtime.exceptionThrown', params => {
      const details = params.exceptionDetails || {};
      const text = (details.exception && (details.exception.description || details.exception.value)) || details.text || 'exception';
      consoleEntries.push({ ts: new Date().toISOString(), phase: currentPhase, source: 'exception', type: 'error', text: String(text).slice(0, 600) });
      summary.consoleCounts.exception = (summary.consoleCounts.exception || 0) + 1;
    });
    cdp.on('Log.entryAdded', params => {
      const entry = params.entry || {};
      consoleEntries.push({ ts: new Date().toISOString(), phase: currentPhase, source: `log:${entry.source}`, type: entry.level, text: String(entry.text || '').slice(0, 600) });
      summary.consoleCounts[`log:${entry.level}`] = (summary.consoleCounts[`log:${entry.level}`] || 0) + 1;
    });
    const requestIndex = new Map();
    cdp.on('Network.requestWillBeSent', params => {
      const url = params.request && params.request.url ? params.request.url : '';
      let parsed = null;
      try { parsed = new URL(url); } catch { /* ignore */ }
      if (parsed && parsed.origin !== new URL(args.baseUrl).origin && !url.startsWith('data:') && !url.startsWith('blob:') && !url.startsWith('about:')) {
        externalUrls.add(url);
      }
      const headers = params.request && params.request.headers ? params.request.headers : {};
      requestIndex.set(params.requestId, {
        phase: currentPhase,
        method: params.request.method,
        url,
        headers,
      });
    });

    cdp.on('Network.responseReceived', params => {
      const known = requestIndex.get(params.requestId) || { phase: currentPhase, method: 'GET', url: params.response.url, headers: {} };
      const url = known.url;
      if (!url.includes('/dicomweb')) return;
      let pathName = url;
      let query = {};
      try {
        const parsed = new URL(url);
        pathName = parsed.pathname;
        query = queryObject(parsed.searchParams);
      } catch { /* ignore */ }
      const headers = known.headers || {};
      const record = {
        ts: new Date().toISOString(),
        phase: known.phase,
        method: known.method,
        url,
        path: pathName,
        query,
        status: params.response.status,
        mimeType: params.response.mimeType,
        accept: headers.Accept || headers.accept || null,
        authorizationPresentBrowser: Boolean(headers.Authorization || headers.authorization),
        originBrowser: headers.Origin || headers.origin || null,
      };
      requests.push(record);
      if (!phaseRequests.has(known.phase)) phaseRequests.set(known.phase, []);
      phaseRequests.get(known.phase).push(record);
    });

    cdp.on('Network.loadingFailed', params => {
      const known = requestIndex.get(params.requestId);
      if (known && known.url.includes('/dicomweb')) {
        failedRequests.push({ ts: new Date().toISOString(), phase: known.phase, method: known.method, url: known.url, errorText: params.errorText });
      }
    });

    async function evaluate(expression) {
      const result = await cdp.send('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true });
      if (result.exceptionDetails) throw new Error(`evaluate failed: ${JSON.stringify(result.exceptionDetails).slice(0, 300)}`);
      return result.result.value;
    }

    async function screenshot(filePath) {
      const result = await cdp.send('Page.captureScreenshot', { format: 'png', fromSurface: true, captureBeyondViewport: false });
      fs.writeFileSync(filePath, Buffer.from(result.data, 'base64'));
    }

    async function dismissOverlays() {
      const clickedAll = [];
      for (let round = 0; round < 4; round += 1) {
        const clicked = JSON.parse(await evaluate(`(() => {
          const targets = ['Skip all', 'Confirm and hide'];
          const clicked = [];
          for (const el of Array.from(document.querySelectorAll('button, a, [role="button"]'))) {
            const text = (el.textContent || '').trim();
            if (targets.some(t => text === t || text.includes(t))) {
              el.click();
              clicked.push(text);
            }
          }
          return JSON.stringify(clicked);
        })()`));
        clickedAll.push(...clicked);
        if (clicked.length === 0) break;
        await sleep(600);
      }
      return clickedAll;
    }

    async function runStudy(name, studyUid) {
      const phaseBase = name;
      currentPhase = phaseBase;
      const started = Date.now();
      const url = `${args.baseUrl}/viewer?StudyInstanceUIDs=${encodeURIComponent(studyUid)}`;
      const loadPromise = new Promise(resolve => { loadResolve = resolve; });
      await cdp.send('Page.navigate', { url });
      await Promise.race([loadPromise, sleep(30000)]);

      let frameSeen = false;
      const frameDeadline = Date.now() + args.frameTimeoutMs;
      while (Date.now() < frameDeadline) {
        const list = phaseRequests.get(phaseBase) || [];
        if (list.some(item => item.path.includes('/frames/') && item.status === 200)) {
          frameSeen = true;
          break;
        }
        await sleep(400);
      }
      await sleep(args.settleMs);
      // 关闭 OHIF 首次使用引导与 investigational-use 横幅，避免覆盖视口与截图（不改变任何 DICOMweb 请求）。
      const dismissedOverlays = await dismissOverlays();
      await sleep(400);

      const canvasInfo = JSON.parse(await evaluate(`(() => {
        const canvases = Array.from(document.querySelectorAll('canvas')).map(canvas => {
          const rect = canvas.getBoundingClientRect();
          return { x: rect.x, y: rect.y, width: rect.width, height: rect.height, clientWidth: canvas.clientWidth, clientHeight: canvas.clientHeight };
        });
        const root = document.getElementById('root');
        return JSON.stringify({
          title: document.title,
          url: location.href,
          canvases,
          rootChildCount: root ? root.children.length : 0,
          bodyText: document.body ? document.body.innerText.slice(0, 600) : '',
        });
      })()`));
      const viewportCanvas = canvasInfo.canvases
        .filter(canvas => canvas.width >= 180 && canvas.height >= 180)
        .sort((a, b) => b.width * b.height - a.width * a.height)[0] || null;

      const firstScreenPath = path.join(args.outDir, `t09-s02-${name}-first-screen.png`);
      await screenshot(firstScreenPath);

      const beforeCount = (phaseRequests.get(phaseBase) || []).length;
      let drag = null;
      if (viewportCanvas) {
        const startX = Math.max(4, Math.min(args.width - 4, viewportCanvas.x + viewportCanvas.width / 2));
        const startY = Math.max(4, Math.min(args.height - 4, viewportCanvas.y + viewportCanvas.height / 2));
        const endX = Math.max(4, Math.min(args.width - 4, startX + 90));
        const endY = Math.max(4, Math.min(args.height - 4, startY + 55));
        drag = { startX, startY, endX, endY };
        currentPhase = `${name}-wl`;
        await cdp.send('Input.dispatchMouseEvent', { type: 'mouseMoved', x: startX, y: startY, button: 'none' });
        await cdp.send('Input.dispatchMouseEvent', { type: 'mousePressed', x: startX, y: startY, button: 'left', buttons: 1, clickCount: 1 });
        for (let step = 1; step <= 10; step += 1) {
          const x = startX + ((endX - startX) * step) / 10;
          const y = startY + ((endY - startY) * step) / 10;
          await cdp.send('Input.dispatchMouseEvent', { type: 'mouseMoved', x, y, button: 'left', buttons: 1 });
          await sleep(40);
        }
        await cdp.send('Input.dispatchMouseEvent', { type: 'mouseReleased', x: endX, y: endY, button: 'left', buttons: 0, clickCount: 1 });
        await sleep(1800);
      }
      const afterPath = path.join(args.outDir, `t09-s02-${name}-after-wl.png`);
      await screenshot(afterPath);
      const wlRequests = (phaseRequests.get(`${name}-wl`) || []).length;
      summary.studies[name] = {
        url,
        elapsedMs: Date.now() - started,
        frameSeen,
        dismissedOverlays,
        canvasInfo,
        viewportCanvas,
        drag,
        screenshots: {
          firstScreen: path.basename(firstScreenPath),
          afterWindowLevel: path.basename(afterPath),
        },
        requestsDuringFirstScreen: beforeCount,
        requestsDuringWindowLevel: wlRequests,
      };
    }

    await runStudy('ct', args.ctStudy);
    await runStudy('mr', args.mrStudy);

    summary.endedAt = new Date().toISOString();
    summary.requestsTotal = requests.length;
    summary.dicomwebRequests = requests.length;
    summary.consoleCounts = summary.consoleCounts;
    summary.externalUrls = [...externalUrls].slice(0, 50);

    fs.writeFileSync(path.join(args.outDir, 't09-s02-browser-requests.jsonl'), requests.map(item => JSON.stringify(item)).join('\n') + (requests.length ? '\n' : ''));
    fs.writeFileSync(path.join(args.outDir, 't09-s02-browser-console.jsonl'), consoleEntries.map(item => JSON.stringify(item)).join('\n') + (consoleEntries.length ? '\n' : ''));
    fs.writeFileSync(path.join(args.outDir, 't09-s02-browser-failed-requests.jsonl'), failedRequests.map(item => JSON.stringify(item)).join('\n') + (failedRequests.length ? '\n' : ''));
    fs.writeFileSync(path.join(args.outDir, 't09-s02-browser-summary.json'), JSON.stringify(summary, null, 2) + '\n');
    console.log(JSON.stringify({ ok: true, studies: Object.fromEntries(Object.entries(summary.studies).map(([k, v]) => [k, { frameSeen: v.frameSeen, viewportCanvas: v.viewportCanvas, requests: v.requestsDuringFirstScreen }])), requests: requests.length, failures: failedRequests.length }));
  } catch (error) {
    summary.error = String(error && error.stack ? error.stack : error);
    fs.writeFileSync(path.join(args.outDir, 't09-s02-browser-summary.json'), JSON.stringify(summary, null, 2) + '\n');
    console.error(`SP0C_CAPTURE_FAILED ${summary.error}`);
    process.exitCode = 1;
  } finally {
    if (cdp) cdp.close();
    try { chrome.kill('SIGKILL'); } catch { /* ignore */ }
    chromeLog.end();
    await sleep(300);
    try { fs.rmSync(userDataDir, { recursive: true, force: true }); } catch { /* ignore */ }
  }
}

main().catch(error => {
  console.error(error);
  process.exit(1);
});
