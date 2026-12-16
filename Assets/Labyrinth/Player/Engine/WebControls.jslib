mergeInto(LibraryManager.library, {
  LabyrinthPointerCaptured: function () {
    return document.pointerLockElement && document.pointerLockElement === Module['canvas'] ? 1 : 0;
  },
  LabyrinthBackToLobby: function () {
    window.location.assign('/');
  }
});
