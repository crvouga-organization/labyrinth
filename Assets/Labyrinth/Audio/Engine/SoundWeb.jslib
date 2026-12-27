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
      bus.last = undefined;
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
    // Measure real consumption on the same clock as the queued samples.
    // A display delta may be capped or calculated before a long render.
    var now = bus.context.currentTime;
    bus.elapsed = bus.last === undefined ? 0 : Math.max(0, now - bus.last);
    bus.last = now;
    if (bus.reset) {
      bus.reset = false;
      return -2;
    }
    return Math.max(0, bus.until - now);
  },

  LabyrinthSoundElapsed__deps: ['$LabyrinthSound'],
  LabyrinthSoundElapsed: function (id) {
    var bus = LabyrinthSound.buses[id];
    return bus && bus.elapsed || 0;
  },

  // Read again at submission without advancing the display cadence clock.
  LabyrinthSoundRemaining__deps: ['$LabyrinthSound'],
  LabyrinthSoundRemaining: function (id) {
    var bus = LabyrinthSound.buses[id];
    if (!bus || bus.reset || !bus.enabled || !bus.focus || document.hidden ||
        !bus.context || bus.context.state !== 'running') return -1;
    return Math.max(0, bus.until - bus.context.currentTime);
  },

  // Zero signals failure. Success returns one plus the prefix skipped.
  LabyrinthSoundWrite__deps: ['$LabyrinthSound'],
  LabyrinthSoundWrite: function (id, ptr, frames, overlap, unchanged) {
    var bus = LabyrinthSound.buses[id];
    if (!bus || !bus.enabled || !bus.focus || document.hidden || !bus.context || !bus.gain ||
        bus.context.state !== 'running' || bus.reset || frames <= 0 || frames > bus.limit ||
        overlap < 0 || overlap > frames || (overlap && !bus.until) || unchanged < 0 || unchanged > overlap ||
        !ptr || (ptr & 3) || (ptr >>> 2) + frames * 2 > HEAPF32.length) return 0;
    var ctx = bus.context;
    if (bus.nodes.length >= 16 || Math.max(0, bus.until - ctx.currentTime) +
        (frames - overlap) / bus.rate > bus.limit / bus.rate + 0.01) return 0;
    try {
      var sample = ptr >>> 2;
      // Leave identical stereo playing until the first new arrival.
      // A 160 ms reserve takes eight 20 ms blocks plus the current
      // source. Allow for that and keep four slots for late callbacks.
      if (frames === unchanged) return 1;
      var keep = bus.nodes.length < 12 ? unchanged : 0;
      sample += 2 * keep;
      frames -= keep;
      overlap -= keep;
      var buffer = ctx.createBuffer(2, frames, bus.rate);
      var left = buffer.getChannelData(0), right = buffer.getChannelData(1);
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
      // The front of this buffer replaces the unplayed tail of the
      // preceding mix. Cut every superseded source on the same sample.
      // If rendering ran late, skip only the part that already played.
      var from = bus.until - overlap / bus.rate;
      var first = ctx.currentTime + 0.005;
      var skip = Math.min(overlap, Math.max(0, Math.ceil((first - from) * bus.rate)));
      var start = Math.max(first, from + skip / bus.rate);
      if (skip === frames) { node.disconnect(); return 1 + keep + skip; }
      node.start(start, skip / bus.rate);
      node.labStart = start;
      if (overlap > 0) {
        for (var n = bus.nodes.length - 1; n >= 0; --n) {
          var old = bus.nodes[n];
          if (old.labEnd <= start) continue;
          old.stop(start);
          old.labEnd = start;
          // A source cut before it starts cannot contribute a sample.
          // Release it now, even when its end event is still far away.
          if (old.labStart >= start) {
            old.onended = null;
            old.disconnect();
            bus.nodes.splice(n, 1);
          }
        }
      }
      bus.until = node.labEnd = start + (frames - skip) / bus.rate;
      bus.nodes.push(node);
      // Report late samples in the mixer's original frame coordinates.
      return skip ? 1 + keep + skip : 1;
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
