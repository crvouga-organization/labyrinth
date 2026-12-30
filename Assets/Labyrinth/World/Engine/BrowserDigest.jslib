// Web Crypto takes a copy of the requested range at the call to digest.
// No pending callback keeps a view of the growable WebAssembly heap.
mergeInto(LibraryManager.library, {
  $LabyrinthChartChecks: { next: 1, pending: {} },

  LabyrinthChartBegin__deps: ['$LabyrinthChartChecks'],
  LabyrinthChartBegin: function (data, start, count) {
    if (typeof crypto === 'undefined' || !crypto.subtle) return 0;
    data = data >>> 0;
    if (data === 0 || start < 0 || count < 1 || data + start + count > HEAPU8.length) return -1;
    try {
      var bytes = HEAPU8.subarray(data + start, data + start + count);
      // Web Crypto requires an ordinary buffer even on a threaded player.
      if (!(bytes.buffer instanceof ArrayBuffer)) bytes = bytes.slice();
      var state = {};
      crypto.subtle.digest('SHA-256', bytes).then(function (hash) {
        if (hash.byteLength !== 32) { state.failed = true; return; }
        state.bytes = new Uint8Array(hash);
      }).catch(function () { state.failed = true; });
      var id = LabyrinthChartChecks.next++;
      LabyrinthChartChecks.pending[id] = state;
      return id;
    } catch (_) { return -1; }
  },

  LabyrinthChartPoll__deps: ['$LabyrinthChartChecks'],
  LabyrinthChartPoll: function (id, out) {
    var state = LabyrinthChartChecks.pending[id];
    out = out >>> 0;
    if (!state || state.failed || out === 0 || out + 32 > HEAPU8.length) return -1;
    if (!state.bytes) return 0;
    HEAPU8.set(state.bytes, out);
    return 1;
  },

  LabyrinthChartEnd__deps: ['$LabyrinthChartChecks'],
  LabyrinthChartEnd: function (id) {
    delete LabyrinthChartChecks.pending[id];
  }
});
