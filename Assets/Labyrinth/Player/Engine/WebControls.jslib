mergeInto(LibraryManager.library, {
  // Only the private Web validation player links this output. No input,
  // application callback, invitation, or other room data crosses here.
  LabyrinthReviewMark: function (chapter, mark, seconds, x, y, z, yaw, pitch) {
    window.dispatchEvent(new CustomEvent('labyrinth-review', {
      detail: [chapter, mark, seconds, x, y, z, yaw, pitch]
    }));
  },
  LabyrinthPageMegabytes: function () { return Math.round(HEAPU8.length / 1e6); },
  // Programs the graphics card holds for this page.
  LabyrinthPrograms__deps: ['$GL'],
  LabyrinthPrograms: function () {
    try { return GL.programs.filter(Boolean).length; } catch (_) { return 0; }
  },
  $LabyrinthLook: {
    request: function (event) {
      var canvas = Module['canvas'];
      if (!event.isTrusted || event.button !== 0 || document.pointerLockElement || !canvas.requestPointerLock) return;
      // Some embedded browsers only allow dragging. Keep that path usable
      // if the browser declines a lock, including just after Escape.
      try {
        var request = canvas.requestPointerLock();
        if (request) request.catch(function () {});
      } catch (_) {}
    }
  },
  LabyrinthEnableLook__deps: ['$LabyrinthLook'],
  LabyrinthEnableLook: function (enabled) {
    var canvas = Module['canvas'];
    if (enabled) {
      canvas.addEventListener('pointerdown', LabyrinthLook.request);
    } else {
      canvas.removeEventListener('pointerdown', LabyrinthLook.request);
      if (document.pointerLockElement === canvas) document.exitPointerLock();
    }
  },
  LabyrinthPointerCaptured: function () {
    return document.pointerLockElement && document.pointerLockElement === Module['canvas'] ? 1 : 0;
  },
  LabyrinthInvitation: function (text, output, capacity) {
    try {
      var code = Module['canvas']['labyrinthInvitation'](UTF8ToString(text));
      if (typeof code !== 'string' || !/^[a-z0-9_-]{1,32}$/.test(code) ||
          code.length > capacity || output <= 0 || output > HEAPU8.length - code.length) return 0;
      for (var i = 0; i < code.length; i++) HEAPU8[output + i] = code.charCodeAt(i);
      return code.length;
    } catch (_) { return 0; }
  },
  LabyrinthBackToLobby: function () {
    var page = window.location;
    var play = page.origin === 'https://labyrinth.chrisvouga.dev' && page.pathname.indexOf('/play/') === 0;
    page.assign(play ? '/play/' : '/');
  },
  // Same-origin room directory. The owner cookie stays in the browser.
  LabyrinthDirectory: function (method, path, body) {
    var verb = UTF8ToString(method);
    var url = UTF8ToString(path);
    var payload = UTF8ToString(body);
    function finish(status, text) {
      if (typeof text !== 'string' || text.length > 65536) text = '';
      SendMessage('Labyrinth', 'OnRooms', status + '\n' + text);
    }
    if ((verb !== 'GET' && verb !== 'POST' && verb !== 'DELETE') ||
        !/^\/(?:play\/)?api\/rooms(?:\/[a-f0-9]{32})?$/.test(url)) {
      finish('0', '');
      return;
    }
    var options = {
      method: verb, mode: 'same-origin', credentials: 'same-origin',
      redirect: 'error', referrerPolicy: 'strict-origin', cache: 'no-store'
    };
    if (verb === 'POST') {
      options.headers = { 'Content-Type': 'application/json' };
      options.body = payload;
    }
    fetch(url, options).then(function (response) {
      return response.text().then(function (text) { finish(String(response.status), text); });
    }).catch(function () { finish('0', ''); });
  },
  LabyrinthCopy: function (text) {
    var value = UTF8ToString(text);
    try {
      if (navigator.clipboard && navigator.clipboard.writeText && value) {
        navigator.clipboard.writeText(value);
        return 1;
      }
    } catch (_) {}
    return 0;
  },
  // The journal of past runs. Words only, kept in this browser.
  LabyrinthJournalRead: function (output, capacity) {
    try {
      var text = localStorage.getItem('labyrinth:journal') || '';
      if (text.length > capacity || !/^[\x0a\x20-\x7e]*$/.test(text)) return 0;
      for (var i = 0; i < text.length; i++) HEAPU8[output + i] = text.charCodeAt(i);
      return text.length;
    } catch (_) { return 0; }
  },
  LabyrinthJournalWrite: function (text) {
    try { localStorage.setItem('labyrinth:journal', UTF8ToString(text)); return 1; } catch (_) { return 0; }
  },
  // The invitation is this page. A search string is rejected by the Worker.
  LabyrinthAddress: function (text) {
    var id = UTF8ToString(text);
    if (!/^[a-f0-9]{32}$/.test(id)) return;
    var page = window.location;
    if (page.hash !== '#' + id) history.replaceState(history.state, '', page.pathname + '#' + id);
  }
});
