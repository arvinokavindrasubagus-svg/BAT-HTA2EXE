(() => {
  'use strict';

  const $ = (id) => document.getElementById(id);
  const webview = window.chrome && window.chrome.webview ? window.chrome.webview : null;
  const pending = new Map();
  let seq = 0;

  const state = {
    kind: 'bat',
    file: null,
    icon: null,
    info: {},
    building: false,
    lastResult: null,
    history: [],
    view: 'convert',
    modalAction: null,
    logCollapsed: false
  };

  /* ---------------------------------------------------------------
     Host bridge
  --------------------------------------------------------------- */

  function invoke(cmd, args) {
    if (!webview) {
      return mockInvoke(cmd, args || {});
    }
    return new Promise((resolve, reject) => {
      const id = ++seq;
      pending.set(id, { resolve, reject });
      webview.postMessage({ id, cmd, args: args || {} });
    });
  }

  function handleHostMessage(message) {
    if (!message) return;
    if (message.id) {
      const waiter = pending.get(message.id);
      if (!waiter) return;
      pending.delete(message.id);
      if (message.ok) waiter.resolve(message.data);
      else waiter.reject(new Error(message.error || 'The host returned an error.'));
      return;
    }
    if (message.event) {
      handleHostEvent(message.event, message.data || {});
    }
  }

  function handleHostEvent(name, data) {
    switch (name) {
      case 'app.ready':
        applyInfo(data || {});
        break;
      case 'file.dropped':
        if (data.path) loadFile(data.path);
        break;
      case 'build.progress':
        appendLog(data.line || '');
        setProgress(typeof data.percent === 'number' ? data.percent : 0);
        break;
      case 'window.state':
        setMaximized(!!data.maximized);
        break;
    }
  }

  if (webview) {
    webview.addEventListener('message', (event) => handleHostMessage(event.data));
  }

  /* ---------------------------------------------------------------
     Browser mock (for design preview only)
  --------------------------------------------------------------- */

  const mockInfo = {
    name: 'BAT&HTA2EXE',
    productName: 'BAT&HTA2EXE',
    version: '1.0.0',
    author: 'Arvino Kavindra Subagus',
    email: '',
    authorUrl: 'https://github.com/arvinokavindrasubagus-svg',
    description: 'Convert batch scripts and HTA apps into clean, standalone Windows executables.',
    copyright: 'Copyright (c) 2026 Arvino Kavindra Subagus',
    homepage: 'https://github.com/arvinokavindrasubagus-svg/BAT-HTA2EXE',
    appId: 'com.arvinokavindrasubagus.bathta2exe',
    csc: 'C:\\Windows\\Microsoft.NET\\Framework64\\v4.0.30319\\csc.exe',
    cscVersion: '4.8.4084.0',
    webview: '158.0.4370.61',
    os: 'Microsoft Windows 10 Pro',
    arch: 'x64',
    defaultPublisher: 'Arvino Kavindra Subagus'
  };

  const mockBatch = [
    '@echo off',
    'title Hello from BAT&HTA2EXE',
    'echo.',
    'echo  Packaging batch scripts as apps.',
    'echo  Build complete. Have a nice day.',
    'echo.',
    'pause',
    ''
  ].join('\r\n');

  function mockInvoke(cmd, args) {
    switch (cmd) {
      case 'app.info':
        return Promise.resolve(mockInfo);
      case 'dialog.openSource':
        return Promise.resolve(args.kind === 'hta' ? 'C:\\Users\\You\\Documents\\dashboard.hta' : 'C:\\Users\\You\\Documents\\hello.bat');
      case 'dialog.saveExe':
        return Promise.resolve('C:\\Users\\You\\Documents\\hello.exe');
      case 'dialog.pickFolder':
        return Promise.resolve('C:\\Users\\You\\Documents');
      case 'dialog.pickIcon':
        return Promise.resolve(null);
      case 'file.inspect':
        return Promise.resolve(mockInspect(args.path || 'C:\\Users\\You\\Documents\\hello.bat'));
      case 'icon.preview':
        return Promise.resolve(null);
      case 'clipboard.write':
        if (navigator.clipboard) navigator.clipboard.writeText(args.text || '');
        return Promise.resolve(null);
      case 'shell.openFolder':
      case 'shell.run':
      case 'shell.openUrl':
      case 'window.drag':
      case 'window.resize':
        return Promise.resolve(null);
      case 'window.minimize':
      case 'window.close':
        return Promise.resolve(null);
      case 'window.toggleMax':
        return Promise.resolve(false);
      case 'window.state':
        return Promise.resolve(false);
      case 'build.start':
        return mockBuild(args);
      default:
        return Promise.reject(new Error('Mock host does not support ' + cmd));
    }
  }

  function mockInspect(path) {
    const hta = /\.(hta|html?)$/i.test(path);
    const name = path.split('\\').pop();
    const directory = path.slice(0, path.length - name.length - 1);
    const body = hta
      ? '<!DOCTYPE html>\r\n<html>\r\n<head>\r\n<title>Dashboard</title>\r\n<hta:application id="app" border="thin" caption="yes" />\r\n<style>body{font-family:Segoe UI;background:#0b1020;color:#e8edff}</style>\r\n</head>\r\n<body>\r\n  <h1>Status dashboard</h1>\r\n  <p>Everything is operational.</p>\r\n</body>\r\n</html>'
      : mockBatch;
    return {
      path: path,
      name: name,
      directory: directory,
      size: body.length + 1840,
      modified: 'Today, 14:32',
      kind: hta ? 'hta' : 'bat',
      extension: hta ? '.hta' : '.bat',
      preview: body
    };
  }

  function mockBuild(args) {
    const steps = [
      ['Reading source file', 12],
      ['Removing HTA window chrome', 26],
      ['Generating launcher', 44],
      ['Preparing application manifest', 56],
      ['Compiling with csc', 72],
      ['Executable created', 100]
    ];
    return new Promise((resolve, reject) => {
      let index = 0;
      const tick = () => {
        if (index < steps.length) {
          handleHostEvent('build.progress', { line: steps[index][0], percent: steps[index][1] });
          index += 1;
          setTimeout(tick, 420);
          return;
        }
        const output = (args.output || 'C:\\Users\\You\\Documents\\hello.exe').replace(/\\[^\\]+$/, '\\' + (args.title || 'hello') + '.exe');
        resolve({
          exePath: output,
          size: 14848,
          durationMs: 1240,
          log: 'Compiled with mock host.'
        });
      };
      setTimeout(tick, 260);
    });
  }

  /* ---------------------------------------------------------------
     Helpers
  --------------------------------------------------------------- */

  function formatSize(bytes) {
    if (typeof bytes !== 'number' || !isFinite(bytes)) return '';
    if (bytes < 1024) return bytes + ' B';
    if (bytes < 1024 * 1024) return (bytes / 1024).toFixed(bytes < 10240 ? 1 : 0) + ' KB';
    return (bytes / (1024 * 1024)).toFixed(1) + ' MB';
  }

  function baseName(path) {
    if (!path) return '';
    const parts = path.split(/[\\/]/);
    return parts[parts.length - 1] || path;
  }

  function dirName(path) {
    if (!path) return '';
    const index = Math.max(path.lastIndexOf('\\'), path.lastIndexOf('/'));
    return index > 0 ? path.slice(0, index) : path;
  }

  function stripSourceExt(name) {
    return (name || '').replace(/\.(exe|bat|cmd|hta|html?)$/i, '');
  }

  function joinPath(dir, name) {
    const folder = (dir || '').replace(/[\\/]+$/, '');
    return folder ? folder + '\\' + name : name;
  }

  function sanitizeName(value) {
    return (value || '').replace(/[<>:"/\\|?*\u0000-\u001f]/g, '').replace(/\.exe$/i, '');
  }

  function timeAgo(iso) {
    const then = new Date(iso).getTime();
    if (!isFinite(then)) return '';
    const diff = Math.max(0, Date.now() - then);
    const minutes = Math.floor(diff / 60000);
    if (minutes < 1) return 'just now';
    if (minutes < 60) return minutes + 'm ago';
    const hours = Math.floor(minutes / 60);
    if (hours < 24) return hours + 'h ago';
    const days = Math.floor(hours / 24);
    if (days < 7) return days + 'd ago';
    return new Date(iso).toLocaleDateString();
  }

  function svgIcon(name, className) {
    const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    svg.setAttribute('class', className || 'icon');
    const use = document.createElementNS('http://www.w3.org/2000/svg', 'use');
    use.setAttribute('href', '#i-' + name);
    svg.appendChild(use);
    return svg;
  }

  function toast(message, type) {
    const stack = $('toastStack');
    const item = document.createElement('div');
    item.className = 'toast is-' + (type || 'info');
    item.appendChild(svgIcon(type === 'success' ? 'check' : type === 'error' ? 'alert' : 'info'));
    const text = document.createElement('span');
    text.textContent = message;
    item.appendChild(text);
    stack.appendChild(item);
    setTimeout(() => {
      item.style.opacity = '0';
      item.style.transform = 'translateX(10px)';
      item.style.transition = 'opacity .18s ease, transform .18s ease';
      setTimeout(() => item.remove(), 200);
    }, 3600);
  }

  function openModal(title, text, confirmLabel, action) {
    $('modalTitle').textContent = title;
    $('modalText').textContent = text;
    $('modalConfirm').textContent = confirmLabel;
    state.modalAction = action;
    $('modal').classList.remove('hidden');
    $('modalConfirm').focus();
  }

  function closeModal() {
    $('modal').classList.add('hidden');
    state.modalAction = null;
  }

  /* ---------------------------------------------------------------
     Theme + window chrome
  --------------------------------------------------------------- */

  function applyTheme(theme) {
    document.documentElement.setAttribute('data-theme', theme);
    try { localStorage.setItem('b2e.theme', theme); } catch (e) { /* ignore */ }
  }

  function toggleTheme() {
    const next = document.documentElement.getAttribute('data-theme') === 'light' ? 'dark' : 'light';
    applyTheme(next);
  }

  function setMaximized(maximized) {
    document.querySelector('.app').classList.toggle('is-maximized', !!maximized);
  }

  function initWindowControls() {
    $('themeBtn').addEventListener('click', toggleTheme);
    $('minBtn').addEventListener('click', () => invoke('window.minimize').catch(() => {}));
    $('maxBtn').addEventListener('click', async () => {
      try {
        const maximized = await invoke('window.toggleMax');
        setMaximized(maximized);
      } catch (e) { /* ignore */ }
    });
    $('closeBtn').addEventListener('click', () => invoke('window.close').catch(() => {}));

    const drag = $('titlebarDrag');
    drag.addEventListener('mousedown', (event) => {
      if (event.button !== 0) return;
      invoke('window.drag').catch(() => {});
    });
    $('titlebar').addEventListener('dblclick', (event) => {
      if (event.target.closest('button')) return;
      invoke('window.toggleMax').then(setMaximized).catch(() => {});
    });

    let resizeDirection = '';
    const cursorFor = (direction) => {
      if (direction === 'n' || direction === 's') return 'ns-resize';
      if (direction === 'e' || direction === 'w') return 'ew-resize';
      if (direction === 'ne' || direction === 'sw') return 'nesw-resize';
      if (direction === 'nw' || direction === 'se') return 'nwse-resize';
      return '';
    };

    document.addEventListener('mousemove', (event) => {
      if (window.outerWidth === 0) return;
      const edge = 6;
      const x = event.clientX;
      const y = event.clientY;
      const w = window.innerWidth;
      const h = window.innerHeight;
      let direction = '';
      if (y <= edge && x <= edge) direction = 'nw';
      else if (y <= edge && x >= w - edge) direction = 'ne';
      else if (y >= h - edge && x <= edge) direction = 'sw';
      else if (y >= h - edge && x >= w - edge) direction = 'se';
      else if (y <= edge) direction = 'n';
      else if (y >= h - edge) direction = 's';
      else if (x <= edge) direction = 'w';
      else if (x >= w - edge) direction = 'e';
      resizeDirection = direction;
      document.documentElement.style.cursor = cursorFor(direction);
    });

    document.addEventListener('mousedown', (event) => {
      if (event.button !== 0 || !resizeDirection) return;
      if (document.querySelector('.app').classList.contains('is-maximized')) return;
      event.preventDefault();
      invoke('window.resize', { direction: resizeDirection }).catch(() => {});
    }, true);
  }

  /* ---------------------------------------------------------------
     Navigation
  --------------------------------------------------------------- */

  function switchView(view) {
    if (!['convert', 'history', 'about'].includes(view)) return;
    state.view = view;
    document.querySelectorAll('.nav-item').forEach((button) => {
      button.classList.toggle('active', button.dataset.view === view);
    });
    document.querySelectorAll('.view').forEach((section) => {
      section.classList.toggle('active', section.id === 'view-' + view);
    });
    if (view === 'history') renderHistory();
    $('mainScroll').scrollTop = 0;
  }

  function initNavigation() {
    document.querySelectorAll('.nav-item').forEach((button) => {
      button.addEventListener('click', () => switchView(button.dataset.view));
    });
    $('historyNewBtn').addEventListener('click', () => switchView('convert'));
  }

  /* ---------------------------------------------------------------
     App info
  --------------------------------------------------------------- */

  function applyInfo(info) {
    state.info = Object.assign({}, mockInfo, info);
    const version = 'v' + (state.info.version || '1.0.0');
    $('versionPill').textContent = version;
    $('aboutVersion').textContent = version;
    $('aboutVersionMeta').textContent = state.info.version || '';
    $('aboutDescription').textContent = state.info.description || '';
    $('aboutAuthor').textContent = state.info.author || 'Unknown';
    $('aboutCopyright').textContent = state.info.copyright || '';
    $('authorName').textContent = state.info.author || 'you';
    $('authorAvatar').textContent = (state.info.author || 'U').trim().charAt(0).toUpperCase();
    $('engineMeta').textContent = 'csc ' + shortVersion(state.info.cscVersion) + ' \u00b7 WebView2';
    $('aboutEngine').textContent = 'csc ' + shortVersion(state.info.cscVersion);
    $('aboutWebview').textContent = state.info.webview ? 'WebView2 ' + state.info.webview.split('.')[0] : 'WebView2';
    $('statusEngine').textContent = 'csc ' + shortVersion(state.info.cscVersion);
    $('statusRenderer').textContent = state.info.webview ? 'WebView2 ' + state.info.webview.split('.')[0] : 'WebView2';
    $('aboutHomepage').textContent = state.info.homepage || 'Built with .NET Framework and WebView2.';
    $('titleInput').value = $('titleInput').value || '';
    $('publisherInput').value = $('publisherInput').value || (state.info.defaultPublisher || state.info.author || '');
    updateOutputPreview();

    if (state.info.authorUrl) {
      $('authorLinkBtn').classList.remove('hidden');
      $('authorLinkBtn').dataset.url = state.info.authorUrl;
    } else {
      $('authorLinkBtn').classList.add('hidden');
    }

    if (state.info.homepage) {
      $('homepageBtn').classList.remove('hidden');
      $('homepageBtn').dataset.url = state.info.homepage;
    } else {
      $('homepageBtn').classList.add('hidden');
    }
  }

  function shortVersion(version) {
    if (!version) return '4.8';
    const parts = String(version).split('.');
    return parts.slice(0, 2).join('.');
  }

  async function initInfo() {
    try {
      const info = await invoke('app.info');
      applyInfo(info);
    } catch (e) {
      applyInfo(mockInfo);
    }
  }

  /* ---------------------------------------------------------------
     Source selection
  --------------------------------------------------------------- */

  function applyKind(kind, clearMismatch) {
    state.kind = kind;
    const tabs = $('kindTabs');
    tabs.dataset.kind = kind;
    tabs.querySelectorAll('.seg-btn').forEach((button) => {
      button.classList.toggle('active', button.dataset.kind === kind);
    });
    $('dropTypes').textContent = kind === 'hta' ? '.hta \u00b7 .html \u00b7 .htm' : '.bat \u00b7 .cmd';
    $('consoleRow').classList.toggle('is-hidden', kind !== 'bat');
    $('framelessRow').classList.toggle('is-hidden', kind !== 'hta');
    $('consoleToggle').disabled = kind !== 'bat';
    $('framelessToggle').disabled = kind !== 'hta';
    if (clearMismatch && state.file && state.file.kind !== kind) {
      clearFile(true);
    }
    if (!state.file) {
      $('sourceHint').textContent = kind === 'hta' ? 'Choose an HTA' : 'Choose a script';
    }
    updateOutputPreview();
    try { localStorage.setItem('b2e.kind', kind); } catch (e) { /* ignore */ }
  }

  function clearFile(silent) {
    state.file = null;
    state.icon = null;
    state.lastResult = null;
    $('fileCard').classList.add('hidden');
    $('preview').classList.add('hidden');
    $('dropzone').classList.remove('hidden');
    $('previewCode').textContent = '';
    $('outputName').value = '';
    $('outputDir').value = '';
    $('titleInput').value = '';
    $('sourceHint').textContent = state.kind === 'hta' ? 'Choose an HTA' : 'Choose a script';
    resetIconPreview();
    syncBuildButton();
    updateOutputPreview();
    hideLogCard();
    if (!silent) toast('Source cleared.', 'info');
  }

  async function loadFile(path) {
    if (!path) return;
    try {
      const info = await invoke('file.inspect', { path: path });
      if (!info) return;
      state.file = info;
      state.lastResult = null;
      applyKind(info.kind, false);

      $('dropzone').classList.add('hidden');
      $('fileCard').classList.remove('hidden');
      $('preview').classList.remove('hidden');
      $('fileName').textContent = info.name;
      $('filePath').textContent = info.path;
      $('filePath').title = info.path;
      $('fileKind').textContent = info.kind === 'hta' ? 'HTA' : 'BAT';
      $('fileSize').textContent = formatSize(info.size);
      $('fileModified').textContent = info.modified || '';
      $('previewCode').textContent = info.preview || '';
      $('sourceHint').textContent = 'Ready';
      $('outputName').value = stripSourceExt(info.name);
      $('outputDir').value = info.directory || '';
      $('titleInput').value = stripSourceExt(info.name);
      if (!$('versionInput').value) $('versionInput').value = '1.0.0.0';
      if (!$('publisherInput').value) $('publisherInput').value = state.info.defaultPublisher || state.info.author || '';
      syncBuildButton();
      updateOutputPreview();
      hideLogCard();
    } catch (error) {
      toast(error.message || 'That file could not be read.', 'error');
    }
  }

  function pickSource() {
    invoke('dialog.openSource', { kind: state.kind })
      .then((path) => { if (path) loadFile(path); })
      .catch((error) => toast(error.message, 'error'));
  }

  function initSource() {
    $('kindTabs').querySelectorAll('.seg-btn').forEach((button) => {
      button.addEventListener('click', () => applyKind(button.dataset.kind, true));
    });

    $('dropzone').addEventListener('click', pickSource);
    $('dropzone').addEventListener('keydown', (event) => {
      if (event.key === 'Enter' || event.key === ' ') {
        event.preventDefault();
        pickSource();
      }
    });

    $('clearFileBtn').addEventListener('click', () => clearFile(false));

    let dragDepth = 0;
    let dragTimer = null;
    const setDrag = (active) => {
      $('dropzone').classList.toggle('is-dragover', active);
      if (dragTimer) clearTimeout(dragTimer);
      if (active) dragTimer = setTimeout(() => $('dropzone').classList.remove('is-dragover'), 1400);
    };
    const hasFiles = (event) => {
      const types = event.dataTransfer && event.dataTransfer.types;
      return !!types && Array.prototype.indexOf.call(types, 'Files') >= 0;
    };

    // WebView2 does not expose File.path to JavaScript, but it can pass the
    // dropped File to the host through postMessageWithAdditionalObjects.
    window.addEventListener('dragenter', (event) => {
      if (!hasFiles(event)) return;
      event.preventDefault();
      dragDepth += 1;
      setDrag(true);
    });
    window.addEventListener('dragover', (event) => {
      if (!hasFiles(event)) return;
      event.preventDefault();
      event.dataTransfer.dropEffect = 'copy';
      setDrag(true);
    });
    window.addEventListener('dragleave', (event) => {
      if (!hasFiles(event)) return;
      dragDepth = Math.max(0, dragDepth - 1);
      if (dragDepth === 0) setDrag(false);
    });
    window.addEventListener('drop', (event) => {
      event.preventDefault();
      dragDepth = 0;
      setDrag(false);
      const files = event.dataTransfer && event.dataTransfer.files;
      if (!files || !files.length) return;
      const file = Array.prototype.find.call(files, (item) => /\.(bat|cmd|hta|html?)$/i.test(item.name));
      if (!file) {
        toast('Choose a .bat, .cmd, .hta, .html, or .htm file.', 'error');
        return;
      }
      if (webview && typeof webview.postMessageWithAdditionalObjects === 'function') {
        webview.postMessageWithAdditionalObjects({ cmd: 'file.drop' }, [file]);
      } else {
        toast('Drag and drop is unavailable here. Use the file picker instead.', 'error');
      }
    });
  }

  /* ---------------------------------------------------------------
     Options + build
  --------------------------------------------------------------- */

  let buildLines = [];

  function getOutputPath() {
    if (!state.file) return '';
    const name = sanitizeName($('outputName').value).trim();
    if (!name) return '';
    const directory = $('outputDir').value.trim() || state.file.directory;
    return joinPath(directory, name + '.exe');
  }

  function updateOutputPreview() {
    const hasFile = !!state.file;
    const name = hasFile
      ? (sanitizeName($('outputName').value).trim() || stripSourceExt(state.file.name) || 'app') + '.exe'
      : '\u2014';
    const directory = hasFile ? ($('outputDir').value.trim() || state.file.directory) : '';
    const path = hasFile ? joinPath(directory, name) : 'Choose a source to preview the executable';
    $('outputPreviewName').textContent = name;
    $('outputPreviewPath').textContent = path;
    $('outputPreviewPath').title = path;
    $('outputHint').textContent = hasFile ? 'Ready to build' : 'Waiting for a source';
    $('outputType').textContent = hasFile ? (state.file.kind === 'hta' ? 'HTA app' : 'Batch script') : '\u2014';
    $('outputPublisher').textContent = $('publisherInput').value.trim() || state.info.author || '\u2014';
    $('outputVersion').textContent = $('versionInput').value.trim() || '1.0.0.0';
  }

  function syncBuildButton() {
    const ready = !!state.file && !state.building && sanitizeName($('outputName').value).trim().length > 0;
    $('buildBtn').disabled = !ready;
  }

  function setBusy(busy) {
    state.building = busy;
    const button = $('buildBtn');
    button.classList.toggle('is-busy', busy);
    $('buildBtnLabel').textContent = busy ? 'Building executable' : 'Build executable';
    $('statusDot').classList.toggle('is-busy', busy);
    $('statusDot').classList.toggle('is-error', false);
    $('statusText').textContent = busy ? 'Compiling with csc\u2026' : 'Ready';
    syncBuildButton();
  }

  function showLogCard() {
    $('logCard').classList.remove('hidden', 'is-success', 'is-error', 'is-collapsed');
    $('logToggleBtn').textContent = 'Hide details';
    state.logCollapsed = false;
    $('resultActions').classList.add('hidden');
    $('logStatusIcon').innerHTML = '<span class="spinner"></span>';
    $('logTitle').textContent = 'Building executable';
    $('logSub').textContent = 'Starting the Windows C# compiler';
    setProgress(2);
    $('buildLog').textContent = '';
    buildLines = [];
  }

  function hideLogCard() {
    $('logCard').classList.add('hidden');
  }

  function setProgress(percent) {
    const value = Math.max(0, Math.min(100, percent));
    $('progressFill').style.width = value + '%';
  }

  function appendLog(line) {
    if (!line) return;
    buildLines.push(line);
    const log = $('buildLog');
    log.textContent = buildLines.join('\n');
    log.scrollTop = log.scrollHeight;
    $('logSub').textContent = line;
  }

  function finishBuild(success, payload) {
    const card = $('logCard');
    card.classList.remove('is-success', 'is-error');
    card.classList.add(success ? 'is-success' : 'is-error');

    if (success) {
      state.lastResult = payload;
      const name = baseName(payload.exePath || '');
      const seconds = payload.durationMs ? (payload.durationMs / 1000).toFixed(1) + 's' : '';
      $('logStatusIcon').innerHTML = '<svg class="icon"><use href="#i-check"></use></svg>';
      $('logTitle').textContent = 'Executable ready';
      $('logSub').textContent = [name, formatSize(payload.size), seconds].filter(Boolean).join(' \u00b7 ');
      setProgress(100);
      appendLog('Build complete: ' + (payload.exePath || ''));
      $('resultActions').classList.remove('hidden');
      $('statusDot').classList.remove('is-busy', 'is-error');
      $('statusText').textContent = 'Built successfully';
      toast(name + ' is ready.', 'success');
      addHistory({
        name: name,
        path: payload.exePath || '',
        kind: state.file ? state.file.kind : state.kind,
        size: payload.size || 0,
        time: new Date().toISOString()
      });
    } else {
      $('logStatusIcon').innerHTML = '<svg class="icon"><use href="#i-alert"></use></svg>';
      $('logTitle').textContent = 'Build failed';
      $('logSub').textContent = payload.message || 'The compiler returned an error.';
      setProgress(100);
      appendLog('Error: ' + (payload.message || 'Unknown error'));
      $('resultActions').classList.add('hidden');
      $('statusDot').classList.remove('is-busy');
      $('statusDot').classList.add('is-error');
      $('statusText').textContent = 'Build failed';
      toast('Build failed. Check the details.', 'error');
    }

    $('logCard').scrollIntoView({ behavior: 'smooth', block: 'nearest' });
  }

  async function startBuild() {
    if (state.building || !state.file) return;
    const output = getOutputPath();
    if (!output) {
      toast('Give the executable a name first.', 'error');
      $('outputName').focus();
      return;
    }

    const options = {
      input: state.file.path,
      output: output,
      kind: state.file.kind,
      icon: state.icon || '',
      admin: $('adminToggle').checked,
      console: $('consoleToggle').checked,
      frameless: $('framelessToggle').checked,
      title: $('titleInput').value.trim() || stripSourceExt(state.file.name),
      publisher: $('publisherInput').value.trim() || state.info.author || '',
      version: $('versionInput').value.trim() || '1.0.0.0',
      description: 'Packaged with ' + (state.info.name || 'BAT&HTA2EXE')
    };

    showLogCard();
    setBusy(true);

    try {
      const result = await invoke('build.start', options);
      finishBuild(true, result || {});
    } catch (error) {
      finishBuild(false, { message: error.message || 'The build did not finish.' });
    } finally {
      state.building = false;
      $('buildBtn').classList.remove('is-busy');
      $('buildBtnLabel').textContent = 'Build executable';
      $('statusDot').classList.remove('is-busy');
      syncBuildButton();
    }
  }

  function resetIconPreview() {
    state.icon = null;
    $('iconName').textContent = 'Default script icon';
    $('iconPreview').innerHTML = '<svg class="icon"><use href="#i-terminal"></use></svg>';
    $('clearIconBtn').classList.add('hidden');
  }

  function initOptions() {
    const nameInput = $('outputName');
    nameInput.addEventListener('input', () => {
      const cleaned = sanitizeName(nameInput.value);
      if (cleaned !== nameInput.value) nameInput.value = cleaned;
      syncBuildButton();
      updateOutputPreview();
    });
    nameInput.addEventListener('blur', () => {
      nameInput.value = sanitizeName(nameInput.value).trim();
      syncBuildButton();
      updateOutputPreview();
    });
    $('outputDir').addEventListener('input', () => {
      syncBuildButton();
      updateOutputPreview();
    });
    $('publisherInput').addEventListener('input', updateOutputPreview);
    $('versionInput').addEventListener('input', updateOutputPreview);

    $('browseDirBtn').addEventListener('click', () => {
      invoke('dialog.pickFolder', { initial: $('outputDir').value.trim() })
        .then((folder) => {
          if (folder) {
            $('outputDir').value = folder;
            syncBuildButton();
          }
        })
        .catch((error) => toast(error.message, 'error'));
    });

    $('pickIconBtn').addEventListener('click', async () => {
      try {
        const path = await invoke('dialog.pickIcon');
        if (!path) return;
        state.icon = path;
        $('iconName').textContent = baseName(path);
        $('iconName').title = path;
        $('clearIconBtn').classList.remove('hidden');
        const preview = await invoke('icon.preview', { path: path });
        if (preview) {
          $('iconPreview').innerHTML = '';
          const img = document.createElement('img');
          img.src = preview;
          img.alt = 'Icon preview';
          $('iconPreview').appendChild(img);
        }
      } catch (error) {
        toast(error.message || 'That icon could not be loaded.', 'error');
      }
    });

    $('clearIconBtn').addEventListener('click', () => {
      resetIconPreview();
      toast('Using the default icon.', 'info');
    });

    $('buildBtn').addEventListener('click', startBuild);

    $('logToggleBtn').addEventListener('click', () => {
      state.logCollapsed = !state.logCollapsed;
      $('logCard').classList.toggle('is-collapsed', state.logCollapsed);
      $('logToggleBtn').textContent = state.logCollapsed ? 'Show details' : 'Hide details';
    });

    $('openFolderBtn').addEventListener('click', () => {
      if (!state.lastResult) return;
      invoke('shell.openFolder', { path: state.lastResult.exePath }).catch((error) => toast(error.message, 'error'));
    });

    $('runBtn').addEventListener('click', () => {
      if (!state.lastResult) return;
      invoke('shell.run', { path: state.lastResult.exePath }).catch((error) => toast(error.message, 'error'));
    });

    $('copyPathBtn').addEventListener('click', () => {
      if (!state.lastResult) return;
      invoke('clipboard.write', { text: state.lastResult.exePath })
        .then(() => toast('Path copied.', 'success'))
        .catch((error) => toast(error.message, 'error'));
    });

    syncBuildButton();
  }

  /* ---------------------------------------------------------------
     History
  --------------------------------------------------------------- */

  function loadHistory() {
    try {
      const raw = localStorage.getItem('b2e.history');
      const parsed = raw ? JSON.parse(raw) : [];
      state.history = Array.isArray(parsed) ? parsed : [];
    } catch (e) {
      state.history = [];
    }
  }

  function saveHistory() {
    try { localStorage.setItem('b2e.history', JSON.stringify(state.history)); } catch (e) { /* ignore */ }
  }

  function addHistory(entry) {
    state.history = state.history.filter((item) => item.path !== entry.path);
    state.history.unshift(entry);
    state.history = state.history.slice(0, 24);
    saveHistory();
    renderHistory();
  }

  function renderHistory() {
    const list = $('historyList');
    const empty = $('historyEmpty');
    const count = state.history.length;
    $('historyCount').textContent = count + (count === 1 ? ' build' : ' builds');
    $('clearHistoryBtn').disabled = count === 0;
    list.textContent = '';

    if (!count) {
      empty.classList.remove('hidden');
      return;
    }
    empty.classList.add('hidden');

    state.history.forEach((entry) => {
      const row = document.createElement('div');
      row.className = 'history-item';

      const icon = document.createElement('div');
      icon.className = 'file-icon';
      icon.appendChild(svgIcon('file'));
      row.appendChild(icon);

      const copy = document.createElement('div');
      copy.className = 'history-copy';
      const title = document.createElement('strong');
      title.textContent = entry.name || baseName(entry.path);
      const tag = document.createElement('span');
      tag.className = 'tag';
      tag.textContent = entry.kind === 'hta' ? 'HTA' : 'BAT';
      title.appendChild(tag);
      const path = document.createElement('span');
      path.textContent = entry.path || '';
      path.title = entry.path || '';
      copy.appendChild(title);
      copy.appendChild(path);
      row.appendChild(copy);

      const meta = document.createElement('div');
      meta.className = 'history-meta';
      const when = document.createElement('span');
      when.textContent = timeAgo(entry.time);
      const size = document.createElement('span');
      size.textContent = formatSize(entry.size);
      meta.appendChild(when);
      meta.appendChild(size);
      row.appendChild(meta);

      const actions = document.createElement('div');
      actions.className = 'history-actions';

      const open = document.createElement('button');
      open.className = 'icon-btn';
      open.title = 'Open folder';
      open.appendChild(svgIcon('folder'));
      open.addEventListener('click', () => {
        invoke('shell.openFolder', { path: entry.path }).catch((error) => toast(error.message, 'error'));
      });
      actions.appendChild(open);

      const run = document.createElement('button');
      run.className = 'icon-btn';
      run.title = 'Run executable';
      run.appendChild(svgIcon('play'));
      run.addEventListener('click', () => {
        invoke('shell.run', { path: entry.path }).catch((error) => toast(error.message, 'error'));
      });
      actions.appendChild(run);

      const remove = document.createElement('button');
      remove.className = 'icon-btn';
      remove.title = 'Remove from list';
      remove.appendChild(svgIcon('trash'));
      remove.addEventListener('click', () => {
        state.history = state.history.filter((item) => item.path !== entry.path);
        saveHistory();
        renderHistory();
      });
      actions.appendChild(remove);

      row.appendChild(actions);
      list.appendChild(row);
    });
  }

  function initHistory() {
    loadHistory();
    $('clearHistoryBtn').addEventListener('click', () => {
      if (!state.history.length) return;
      openModal(
        'Clear recent builds?',
        'This removes the list from this device. The executables themselves stay on disk.',
        'Clear list',
        () => {
          state.history = [];
          saveHistory();
          renderHistory();
          toast('History cleared.', 'info');
        }
      );
    });
  }

  /* ---------------------------------------------------------------
     About + global wiring
  --------------------------------------------------------------- */

  function initAbout() {
    $('authorLinkBtn').addEventListener('click', () => {
      const url = $('authorLinkBtn').dataset.url;
      if (url) invoke('shell.openUrl', { url: url }).catch((error) => toast(error.message, 'error'));
    });
    $('homepageBtn').addEventListener('click', () => {
      const url = $('homepageBtn').dataset.url;
      if (url) invoke('shell.openUrl', { url: url }).catch((error) => toast(error.message, 'error'));
    });
  }

  function initModal() {
    $('modalCancel').addEventListener('click', closeModal);
    $('modalConfirm').addEventListener('click', () => {
      const action = state.modalAction;
      closeModal();
      if (action) action();
    });
    $('modal').addEventListener('click', (event) => {
      if (event.target === $('modal')) closeModal();
    });
  }

  function initKeyboard() {
    document.addEventListener('keydown', (event) => {
      const target = event.target;
      const typing = target && (target.tagName === 'INPUT' || target.tagName === 'TEXTAREA' || target.isContentEditable);

      if (event.key === 'Escape' && !$('modal').classList.contains('hidden')) {
        closeModal();
        return;
      }

      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'o') {
        event.preventDefault();
        pickSource();
        return;
      }

      if ((event.ctrlKey || event.metaKey) && event.key === 'Enter') {
        event.preventDefault();
        if (!state.building) startBuild();
        return;
      }

      if (!typing && !event.ctrlKey && !event.metaKey && !event.altKey) {
        if (event.key === '1') switchView('convert');
        if (event.key === '2') switchView('history');
        if (event.key === '3') switchView('about');
      }
    });
  }

  function initTheme() {
    let saved = 'dark';
    try { saved = localStorage.getItem('b2e.theme') || 'dark'; } catch (e) { /* ignore */ }
    applyTheme(saved === 'light' ? 'light' : 'dark');
  }

  function seedDemo() {
    if (!(!webview && /[?&]demo=1/.test(location.search))) return;
    const now = Date.now();
    state.history = [
      { name: 'hello.exe', path: 'C:\\Users\\You\\Documents\\hello.exe', kind: 'bat', size: 15360, time: new Date(now - 1000 * 60 * 18).toISOString() },
      { name: 'dashboard.exe', path: 'C:\\Users\\You\\Desktop\\dashboard.exe', kind: 'hta', size: 20480, time: new Date(now - 1000 * 60 * 60 * 26).toISOString() }
    ];
    renderHistory();
    loadFile('C:\\Users\\You\\Documents\\hello.bat');
  }

  async function init() {
    initTheme();
    initWindowControls();
    initNavigation();
    initSource();
    initOptions();
    initHistory();
    initAbout();
    initModal();
    initKeyboard();
    renderHistory();

    let savedKind = 'bat';
    try { savedKind = localStorage.getItem('b2e.kind') || 'bat'; } catch (e) { /* ignore */ }
    applyKind(savedKind === 'hta' ? 'hta' : 'bat', false);

    await initInfo();
    seedDemo();
  }

  init();
})();
