mergeInto(LibraryManager.library, {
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
    page.assign(play ? '/play/rooms/' : '/');
  }
});
