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
  LabyrinthBackToLobby: function () {
    window.location.assign('/');
  }
});
