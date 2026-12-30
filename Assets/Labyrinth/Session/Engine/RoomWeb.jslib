// The socket and decode buffers stay in this Web player instance. No
// asynchronous callback retains pointers into the growable WebAssembly heap.
mergeInto(LibraryManager.library, {
  $LabyrinthRooms: {
    next: 1,
    slots: {},
    // This host also keeps the original room directory at the root. Keep
    // both the socket and the browser's seat under the play namespace.
    play: function () {
      return location.origin === 'https://labyrinth.chrisvouga.dev' &&
        location.pathname.indexOf('/play/') === 0;
    },
    seat: function (key) {
      return LabyrinthRooms.play() ? 'play:' + key : key;
    },
    stop: function (state) {
      state.closed = true;
      if (state.reader) state.reader.cancel().catch(function () {});
      try { state.socket.close(); } catch (_) {}
    }
  },

  LabyrinthRoomOpen__deps: ['$LabyrinthRooms'],
  LabyrinthRoomOpen: function (pathPtr, hostPtr, allowLocal, limit, capacity) {
    try {
      var path = UTF8ToString(pathPtr);
      var local = allowLocal && (location.protocol === 'http:' || location.protocol === 'https:') &&
        ['127.0.0.1', '[::1]', 'localhost'].indexOf(location.hostname) !== -1;
      if ((!local && location.origin !== 'https://' + UTF8ToString(hostPtr)) ||
          !/^\/rooms\/[a-z0-9_-]{1,32}\/join$/.test(path)) return 0;
      var prefix = LabyrinthRooms.play() ? '/play' : '';
      var socket = new WebSocket((location.protocol === 'https:' ? 'wss://' : 'ws://') + location.host + prefix + path);
      socket.binaryType = 'arraybuffer';
      var id = LabyrinthRooms.next++;
      var state = { socket: socket, queue: [], closed: false };
      LabyrinthRooms.slots[id] = state;
      socket.onmessage = function (event) {
        if (state.closed) return;
        if (!(event.data instanceof ArrayBuffer) || !event.data.byteLength || event.data.byteLength > limit ||
            state.queue.length >= capacity) {
          state.queue.length = 0;
          LabyrinthRooms.stop(state);
          return;
        }
        state.queue.push(new Uint8Array(event.data));
      };
      socket.onerror = socket.onclose = function () { state.closed = true; };
      return id;
    } catch (_) { return 0; }
  },

  LabyrinthRoomStatus__deps: ['$LabyrinthRooms'],
  LabyrinthRoomStatus: function (id) {
    var state = LabyrinthRooms.slots[id];
    if (!state || state.closed || state.socket.readyState > 1) return -1;
    return state.socket.readyState;
  },

  LabyrinthRoomSend__deps: ['$LabyrinthRooms'],
  LabyrinthRoomSend: function (id, ptr, length, budget) {
    var state = LabyrinthRooms.slots[id];
    if (!state || state.closed || state.socket.readyState !== 1) return -1;
    if (state.socket.bufferedAmount + length > budget) return 0;
    try {
      state.socket.send(HEAPU8.subarray(ptr, ptr + length));
      return 1;
    } catch (_) { return -1; }
  },

  LabyrinthRoomPoll__deps: ['$LabyrinthRooms'],
  LabyrinthRoomPoll: function (id, ptr, limit) {
    var state = LabyrinthRooms.slots[id];
    if (!state) return -1;
    if (!state.queue.length) return state.closed ? -1 : 0;
    var data = state.queue.shift();
    if (data.length > limit) return -1;
    HEAPU8.set(data, ptr);
    return data.length;
  },

  LabyrinthRoomInflate__deps: ['$LabyrinthRooms'],
  LabyrinthRoomInflate: function (id, ptr, size, expected) {
    var state = LabyrinthRooms.slots[id];
    if (!state || state.closed || state.reader) return 0;
    try {
      var input = new Blob([HEAPU8.subarray(ptr, ptr + size)]);
      var reader = input.stream().pipeThrough(new DecompressionStream('deflate-raw')).getReader();
      state.reader = reader;
      var output = new Uint8Array(expected);
      var at = 0;
      function fail() {
        state.failed = true;
        reader.cancel().catch(function () {});
      }
      function read(part) {
        if (state.closed) return;
        if (part.done) {
          if (at !== expected) { fail(); return; }
          // Hash the exact decompressed bytes. Retain only JS-owned
          // storage while the promise is pending. Copy both results into
          // the current heap together, even if it grew during the wait.
          if (typeof crypto === 'undefined' || !crypto.subtle) {
            state.expanded = output;
            return;
          }
          Promise.resolve().then(function () {
            return crypto.subtle.digest('SHA-256', output);
          }).then(function (hash) {
            if (state.closed) return;
            if (hash.byteLength !== 32) { fail(); return; }
            state.digest = new Uint8Array(hash);
            state.expanded = output;
          }).catch(fail);
          return;
        }
        if (part.value.byteLength > expected - at) { fail(); return; }
        output.set(part.value, at);
        at += part.value.byteLength;
        reader.read().then(read, fail);
      }
      reader.read().then(read, fail);
      return 1;
    } catch (_) { return 0; }
  },

  LabyrinthRoomExpanded__deps: ['$LabyrinthRooms'],
  LabyrinthRoomExpanded: function (id, ptr, length, digest) {
    var state = LabyrinthRooms.slots[id];
    if (!state || state.failed || state.closed) return -1;
    if (!state.expanded) return 0;
    if (state.expanded.length !== length) return -1;
    HEAPU8.set(state.expanded, ptr);
    var hash = state.digest;
    if (hash) HEAPU8.set(hash, digest);
    state.expanded = state.reader = state.digest = null;
    // A browser without Web Crypto uses the managed SHA-256 path.
    return hash ? 1 : 2;
  },

  LabyrinthRoomClose__deps: ['$LabyrinthRooms'],
  LabyrinthRoomClose: function (id) {
    var state = LabyrinthRooms.slots[id];
    if (!state) return;
    delete LabyrinthRooms.slots[id];
    state.queue.length = 0;
    LabyrinthRooms.stop(state);
  },

  LabyrinthRoomLoad__deps: ['$LabyrinthRooms'],
  LabyrinthRoomLoad: function (key, ptr, capacity) {
    try {
      var value = localStorage.getItem(LabyrinthRooms.seat(UTF8ToString(key)));
      if (value === null) return 0;
      if (!value.length || value.length > capacity) return -1;
      for (var i = 0; i < value.length; ++i) {
        var code = value.charCodeAt(i);
        if (code > 127) return -1;
        HEAPU8[ptr + i] = code;
      }
      return value.length;
    } catch (_) { return -1; }
  },

  LabyrinthRoomStore__deps: ['$LabyrinthRooms'],
  LabyrinthRoomStore: function (keyPtr, previousPtr, nextPtr) {
    try {
      var key = LabyrinthRooms.seat(UTF8ToString(keyPtr));
      var next = UTF8ToString(nextPtr);
      var previous = previousPtr ? UTF8ToString(previousPtr) : null;
      if (localStorage.getItem(key) !== previous) return 0;
      localStorage.setItem(key, next);
      return localStorage.getItem(key) === next ? 1 : 0;
    } catch (_) { return 0; }
  }
});
