// Schedule copies, never retained views into the growable WebAssembly heap.
// The context belongs to this bus. Pausing it cannot affect other page audio.
// https://developer.mozilla.org/en-US/docs/Web/API/AudioBufferSourceNode/start
mergeInto(LibraryManager.library, {
  $LabyrinthSound: {
    next: 1,
    buses: {},
    clear: function (bus) {
      bus.reset = true;
      bus.until = 0;
      if (bus.gain) bus.gain.gain.value = 0;
      while (bus.nodes.length) {
        var node = bus.nodes.pop();
        node.onended = null;
        try { node.stop(); } catch (_) {}
        node.disconnect();
      }
    },
    update: function (bus) {
      if (!bus.enabled || !bus.focus || document.hidden) {
        LabyrinthSound.clear(bus);
        if (bus.context && !bus.sleeping) {
          bus.sleeping = true;
          bus.context.suspend().catch(function () {});
        }
        return;
      }
      if (!bus.allowed) return;
      try {
        if (!bus.context) {
          var Context = window.AudioContext || window.webkitAudioContext;
          if (!Context) return;
          bus.context = new Context();
          bus.gain = bus.context.createGain();
          bus.gain.gain.value = 0;
          bus.gain.connect(bus.context.destination);
        }
        // A prior attempt may have been denied until a direct interaction.
        if (bus.sleeping || bus.context.state !== 'running') {
          bus.sleeping = false;
          bus.context.resume().catch(function () {});
        }
      } catch (_) {}
    }
  },

  LabyrinthSoundOpen__deps: ['$LabyrinthSound'],
  LabyrinthSoundOpen: function (rate, limit) {
    var id = LabyrinthSound.next++;
    var bus = { rate: rate, limit: limit, nodes: [], until: 0, reset: false,
                enabled: false, focus: document.hasFocus(),
                allowed: !!(navigator.userActivation && navigator.userActivation.hasBeenActive) };
    LabyrinthSound.buses[id] = bus;
    bus.interact = function (event) {
      if (!event.isTrusted || event.repeat) return;
      bus.focus = document.hasFocus();
      bus.allowed = true;
      LabyrinthSound.update(bus);
    };
    bus.visibility = function (event) {
      bus.focus = event.type !== 'blur' && event.type !== 'pagehide' && document.hasFocus();
      LabyrinthSound.update(bus);
    };
    bus.listen = function (method) {
      ['pointerdown', 'keydown', 'touchend', 'click'].forEach(function (name) {
        window[method](name, bus.interact, true);
      });
      ['focus', 'blur', 'pagehide', 'pageshow'].forEach(function (name) {
        window[method](name, bus.visibility, false);
      });
      document[method]('visibilitychange', bus.visibility, true);
    };
    bus.listen('addEventListener');
    return id;
  },

  // Return scheduled seconds, -1 while unavailable or -2 on a fresh start
  // after suspension. A hidden document might not run a single Unity frame.
  LabyrinthSoundLead__deps: ['$LabyrinthSound'],
  LabyrinthSoundLead: function (id, volume, paused) {
    var bus = LabyrinthSound.buses[id];
    if (!bus) return -1;
    var enabled = !paused && volume > 0;
    if (bus.enabled !== enabled) {
      bus.enabled = enabled;
      LabyrinthSound.update(bus);
    }
    if (!enabled || !bus.context || !bus.gain || !bus.focus || document.hidden) return -1;
    if (bus.context.state !== 'running') {
      if (bus.nodes.length) LabyrinthSound.clear(bus);
      return -1;
    }
    bus.gain.gain.value = Math.min(1, volume);
    if (bus.reset) {
      bus.reset = false;
      return -2;
    }
    return Math.max(0, bus.until - bus.context.currentTime);
  },

  LabyrinthSoundWrite__deps: ['$LabyrinthSound'],
  LabyrinthSoundWrite: function (id, ptr, frames) {
    var bus = LabyrinthSound.buses[id];
    if (!bus || !bus.enabled || !bus.focus || document.hidden || !bus.context || !bus.gain ||
        bus.context.state !== 'running' || bus.reset || frames <= 0 || frames > bus.limit ||
        !ptr || (ptr & 3) || (ptr >>> 2) + frames * 2 > HEAPF32.length) return 0;
    var ctx = bus.context;
    if (bus.nodes.length >= 16 || Math.max(0, bus.until - ctx.currentTime) +
        frames / bus.rate > bus.limit / bus.rate + 0.01) return 0;
    try {
      var buffer = ctx.createBuffer(2, frames, bus.rate);
      var left = buffer.getChannelData(0), right = buffer.getChannelData(1);
      var sample = ptr >>> 2;
      for (var i = 0; i < frames; i++) {
        left[i] = HEAPF32[sample++];
        right[i] = HEAPF32[sample++];
      }
      var node = ctx.createBufferSource();
      node.buffer = buffer;
      node.connect(bus.gain);
      node.onended = function () {
        var index = bus.nodes.indexOf(node);
        if (index !== -1) bus.nodes.splice(index, 1);
        node.disconnect();
      };
      var start = Math.max(bus.until, ctx.currentTime + 0.005);
      node.start(start);
      bus.until = start + frames / bus.rate;
      bus.nodes.push(node);
      return 1;
    } catch (_) {
      if (node) node.disconnect();
      return 0;
    }
  },

  LabyrinthSoundClose__deps: ['$LabyrinthSound'],
  LabyrinthSoundClose: function (id) {
    var bus = LabyrinthSound.buses[id];
    if (!bus) return;
    delete LabyrinthSound.buses[id];
    bus.listen('removeEventListener');
    LabyrinthSound.clear(bus);
    if (bus.gain) bus.gain.disconnect();
    if (bus.context) bus.context.close().catch(function () {});
  }
});
