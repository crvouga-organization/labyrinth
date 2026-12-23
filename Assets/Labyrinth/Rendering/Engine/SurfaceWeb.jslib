mergeInto(LibraryManager.library, {
  // Unpacking the painted surfaces is six seconds of work at every start. The
  // game has one thread and builds the island on it. So the page starts a few
  // workers, gives each a coded picture and takes back the finished levels.
  // Where no worker can run, or one breaks, the game unpacks as it always did.
  $LabSurfaces: {
    crew: [], jobs: {}, spare: [], next: 1, holds: 0, broken: false, link: '',
    done: 0, began: 0, silent: 0, seen: 0,

    // SurfaceStream.cs, SurfaceBlocks.cs and SurfaceMips.cs, line by line. Whole
    // numbers wrap at 32 bits and each step with fractions is rounded to a
    // float, as there, so that both give the same bytes: surface-web.test.mjs
    // compares them on every surface of the game. A worker gets only the text
    // of this function, so nothing from outside may be used in it.
    work: function () {
      var f = Math.fround, imul = Math.imul, strip = 32;
      var contextOf = new Uint8Array(512), sizeOf = new Uint8Array(256), grain = new Int16Array(4096);
      (function () {
        var ends = [0, 1, 2, 3, 4, 6, 8, 11, 15, 21, 30, 44, 70, 255], i, c = 0, seed = 0x9e3779b9 | 0;
        for (i = 0; i < 512; i++) { if (i < 256 && i > ends[c]) c++; contextOf[i] = c; }
        for (i = 0; i < 256; i++) sizeOf[i] = Math.min(40, i >> 1);
        for (i = 0; i < 4096; i++) {
          var sum = 0;
          for (var k = 0; k < 2; k++) { seed ^= seed << 13; seed ^= seed >>> 17; seed ^= seed << 5; sum += (seed >>> 24) - 128; }
          grain[i] = (sum * 5 / 8) | 0;
        }
      })();
      var table = new Int32Array(14 << 11), side = 0, means = [[], []], bands = [[], []], rows = [], over = [];
      var under, cross, top0, top1, side0, side1, texels = new Uint8Array(0), farAt = [], far = [];
      var step = new Int32Array(12), fill = new Int32Array(12), gain = new Int32Array(4), lift = new Int32Array(4);
      var data, at, rawAt, rawEnd, codeEnd, state, pool, pooled;

      function fit(full) {
        if (side >= full) return;
        side = full;
        texels = new Uint8Array(4 * full * Math.min(full, strip));
        for (var turn = 0; turn < 2; turn++) {
          var wide = Math.max(1, full >> 1 + turn);
          for (var p = 0; p < 4; p++) means[turn][p] = new Int16Array(wide * wide);
          for (var i = 0; i < 12; i++) bands[turn][i] = new Uint8Array(wide * wide);
        }
        for (p = 0; p < 4; p++) { rows[p] = new Int16Array(Math.min(full, strip) * full); over[p] = new Int16Array(3 * full); }
        under = new Int16Array(full); cross = new Int16Array(full);
        top0 = new Int16Array(full); top1 = new Int16Array(full); side0 = new Int16Array(full); side1 = new Int16Array(full);
      }
      function need(condition) { if (!condition) throw new Error('Damaged surface.'); }
      function u16() { need(at + 2 <= data.length); var v = data[at] | data[at + 1] << 8; at += 2; return v; }
      function bits(count) {
        while (pooled < count) { need(rawAt < rawEnd); pool |= data[rawAt++] << pooled; pooled += 8; }
        var v = pool & ((1 << count) - 1);
        pool >>>= count; pooled -= count;
        return v;
      }
      function tables() {
        for (var c = 0; c < 14; c++) {
          for (var sum = 0, used = u16(), s = 0; s < 16; s++) {
            var share = (used >> s & 1) !== 0 ? u16() : 0;
            need(share <= 2048 && sum + share <= 2048);
            for (var k = 0; k < share; k++) table[(c << 11) + sum + k] = s | share << 4 | k << 16;
            sum += share;
          }
          need(sum === 2048);
        }
      }
      function gains() { for (var c = 0; c < 4; c++) { gain[c] = u16(); lift[c] = u16() << 16 >> 16; } }

      function coefficients(i, set, above, wide, from, to) {
        var into = set[i];
        if (step[i] === 0) { into.fill(0, from * wide, to * wide); return; }
        var beside = i >= 3 ? set[i % 3] : null, rooted = wide > 1, half = wide >> 1, x32 = state | 0, read = at, d = data;
        for (var y = from; y < to; y++) {
          var row = y * wide, up = row - wide, west = 0, northwest = 0, north = y > 0 ? sizeOf[into[up]] : 0, parent = (y >> 1) * half;
          for (var x = 0; x < wide; x++) {
            var northeast = y > 0 && x + 1 < wide ? sizeOf[into[up + x + 1]] : 0;
            var sum = 2 * (west + north) + northwest + northeast;
            if (rooted) sum += 2 * sizeOf[above[parent + (x >> 1)]];
            if (beside !== null) sum += sizeOf[beside[row + x]];
            var entry = table[(contextOf[sum] << 11) + (x32 & 2047)];
            x32 = imul(entry >> 4 & 4095, x32 >>> 11) + (entry >> 16) | 0;
            if (x32 >>> 16 === 0) {
              need(read + 2 <= codeEnd);
              x32 = x32 << 16 | d[read] | d[read + 1] << 8;
              read += 2;
            }
            var v = entry & 15;
            if (v === 0) { into[row + x] = 0; west = 0; }
            else {
              if (v === 15) { var width = bits(4); v += bits(width) + (1 << width) - 1; }
              west = v > 40 ? 40 : v;
              var below = bits(1);
              if (v > 126) { farAt.push(i << 22 | row + x); far.push(v); v = 127; }
              into[row + x] = v << 1 | below;
            }
            northwest = north;
            north = northeast;
          }
        }
        state = x32; at = read;
      }
      function farther(key) {
        for (var low = 0, high = farAt.length - 1; low <= high;) {
          var mid = low + high >> 1;
          if (farAt[mid] === key) return far[mid];
          if (farAt[mid] < key) low = mid + 1; else high = mid - 1;
        }
        need(false);
      }
      function open(i, band, wide, y, into, to) {
        var row = y * wide, scale = step[i], loud = fill[i], g = y * 709 + i * 977;
        for (var x = 0; x < wide; x++) {
          var v = band[row + x];
          if (v === 0) { into[to + x] = loud === 0 ? 0 : imul(loud, grain[g + x & 4095]) >> 6; continue; }
          var size = v >> 1;
          if (size === 127) size = farther(i << 22 | row + x);
          var value = imul(size, scale) >> 2;
          into[to + x] = (v & 1) !== 0 ? -value : value;
        }
      }
      function line(mean, beside, wide, into, to) {
        for (var x = 0, mask = wide - 1; x < wide; x++) {
          var d = beside[x] + (mean[x - 1 & mask] - mean[x + 1 & mask] + 2 >> 2), a = mean[x] + (d + 1 >> 1);
          into[to + 2 * x] = a;
          into[to + 2 * x + 1] = a - d;
        }
      }
      function join(p, mean, set, wide, from, to, result, start) {
        var o = over[p], mask = wide - 1, full = 2 * wide, i = 3 * p;
        if (from === 0) { open(i, set[i], wide, mask, o, 2 * wide); open(i, set[i], wide, 0, o, 0); }
        for (var y = from; y < to; y++) {
          var row = y * wide, before = (y - 1 & mask) * wide, after = (y + 1 & mask) * wide;
          var here = y % 3 * wide, last = (y + 2) % 3 * wide, coming = (y + 1) % 3 * wide;
          open(i, set[i], wide, y + 1 & mask, o, coming);
          open(i + 1, set[i + 1], wide, y, under, 0);
          open(i + 2, set[i + 2], wide, y, cross, 0);
          for (var x = 0; x < wide; x++) {
            var d = under[x] + (mean[before + x] - mean[after + x] + 2 >> 2), a = mean[row + x] + (d + 1 >> 1);
            top0[x] = a; top1[x] = a - d;
            d = cross[x] + (o[last + x] - o[coming + x] + 2 >> 2); a = o[here + x] + (d + 1 >> 1);
            side0[x] = a; side1[x] = a - d;
          }
          line(top0, side0, wide, result, start + 2 * (y - from) * full);
          line(top1, side1, wide, result, start + (2 * (y - from) + 1) * full);
        }
      }
      function show(planes, first, wide, from, to, luma) {
        var p0 = planes[0], p1 = planes[1], p2 = planes[2], p3 = planes[3], out = texels;
        var g0 = gain[0], g1 = gain[1], g2 = gain[2], g3 = gain[3];
        var l0 = (lift[0] << 8) + 16384, l1 = (lift[1] << 8) + 16384, l2 = (lift[2] << 8) + 16384, l3 = (lift[3] << 8) + 16384;
        for (var i = first, end = first + (to - from) * wide, o = 0; i < end; i++, o += 4) {
          var a = p0[i], b = p1[i], c = p2[i];
          if (luma) { var t = a - (c >> 1), green = c + t, blue = t - (b >> 1); a = blue + b; b = green; c = blue; }
          a = imul(a, g0) + l0 >> 15; b = imul(b, g1) + l1 >> 15; c = imul(c, g2) + l2 >> 15; t = imul(p3[i], g3) + l3 >> 15;
          out[o] = a < 0 ? 0 : a > 255 ? 255 : a;
          out[o + 1] = b < 0 ? 0 : b > 255 ? 255 : b;
          out[o + 2] = c < 0 ? 0 : c > 255 ? 255 : c;
          out[o + 3] = t < 0 ? 0 : t > 255 ? 255 : t;
        }
      }
      // Calls ready(level, side, first row, row behind the last) for each strip.
      function decode(limit, ready) {
        at = 0;
        need(data.length >= 4);
        var levels = data[at++], finest = 0;
        need(levels >= 2 && levels <= 13);
        var whole = 1 << levels - 1;
        while (whole >> finest > limit) finest++;
        fit(whole >> finest);
        var luma = data[at++] === 1;
        tables();
        var low = means[levels - finest & 1];
        for (var p = 0; p < 4; p++) low[p][0] = u16() << 16 >> 16;
        gains();
        show(low, 0, 1, 0, 1, luma);
        ready(levels - 1 - finest, 1, 0, 1);
        for (var level = levels - 2; level >= finest; level--) {
          var half = whole >> level + 1, wide = 2 * half, code = u16() | u16() << 16, raw = u16() | u16() << 16, i, y;
          for (i = 0; i < 12; i++) { step[i] = u16(); fill[i] = u16(); }
          need(code >= 4 && raw >= 0 && code <= data.length - at && raw <= data.length - at - code);
          codeEnd = at + code; rawAt = codeEnd; rawEnd = rawAt + raw;
          state = u16() | u16() << 16;
          pool = 0; pooled = 0; farAt.length = 0; far.length = 0;
          var set = bands[level - finest & 1], above = bands[level - finest + 1 & 1];
          for (i = 0; i < 12; i++) for (y = 0; y < half; y += 32) coefficients(i, set, above[i], half, y, Math.min(half, y + 32));
          need(at === codeEnd && state === 65536);
          at = rawEnd;
          gains();
          var kept = level > finest, into = kept ? means[level - finest + 1 & 1] : rows;
          low = means[level - finest & 1];
          for (y = 0; y < wide; y += strip) {
            var end = Math.min(wide, y + strip), first = kept ? y : 0;
            for (p = 0; p < 4; p++) join(p, low[p], set, half, y / 2, end / 2, into[p], first * wide);
            show(into, first * wide, wide, y, end, luma);
            ready(level - finest, wide, y, end);
          }
        }
      }
      // The packer, and how much it minds each channel of a material, a leaf
      // page and a second map. SurfaceMips.cs has the same.
      var kinds = [[.6, 1, .4, .45], [.6, 1, .4, 1.2], [1, 1, .7, .45]];
      var texel = new Int32Array(64), bright = new Float32Array(64), cov = new Float32Array(16), axis = new Float32Array(4), best = new Float32Array(4);
      var weight = new Float32Array(4), mean = new Float32Array(4), lowEnd = new Int32Array(4), highEnd = new Int32Array(4);
      var steps = new Int32Array(16), lone = new Int32Array(16), lineFrom = 0, lineTo = 0, words = null, wordAt = 0, word = 0, cursor = 0;
      var fine = f(.008), middle = f(.034), coarse = f(.15), shallow = f(30), quiet = f(24), tiny = f(1e-9), half1 = f(.5), sixteenth = f(1 / 16);
      var inset2 = f(.05), inset3 = f(.02), inset4 = f(.008);

      // The lowest `count` bits of v, up to eight of them.
      function put(v, count) {
        word |= v << cursor;
        cursor += count;
        if (cursor < 32) return;
        words[wordAt++] = word;
        cursor -= 32;
        word = cursor > 0 ? v >>> count - cursor : 0;
      }
      function along(skip) {
        var top = -1, most = f(-1), m = cov, c;
        for (c = 0; c < 4; c++) if (c !== skip && m[5 * c] > most) { most = m[5 * c]; top = c; }
        if (most <= 0) { axis[0] = axis[1] = axis[2] = axis[3] = 0; axis[top] = 1; return f(0); }
        var a = m[4 * top], b = m[4 * top + 1], c2 = m[4 * top + 2], d = m[4 * top + 3], value = most;
        if (skip === 0) a = f(0); else if (skip === 1) b = f(0); else if (skip === 2) c2 = f(0); else if (skip === 3) d = f(0);
        for (var k = 0; k < 2; k++) {
          var p = f(f(f(f(a * m[0]) + f(b * m[1])) + f(c2 * m[2])) + f(d * m[3]));
          var q = f(f(f(f(a * m[4]) + f(b * m[5])) + f(c2 * m[6])) + f(d * m[7]));
          var r = f(f(f(f(a * m[8]) + f(b * m[9])) + f(c2 * m[10])) + f(d * m[11]));
          var s = f(f(f(f(a * m[12]) + f(b * m[13])) + f(c2 * m[14])) + f(d * m[15]));
          if (skip === 0) p = f(0); else if (skip === 1) q = f(0); else if (skip === 2) r = f(0); else if (skip === 3) s = f(0);
          var norm = f(f(f(f(a * a) + f(b * b)) + f(c2 * c2)) + f(d * d));
          value = f(f(f(f(f(a * p) + f(b * q)) + f(c2 * r)) + f(d * s)) / norm);
          var scale = f(f(1) / f(value + tiny));
          a = f(p * scale); b = f(q * scale); c2 = f(r * scale); d = f(s * scale);
        }
        axis[0] = a; axis[1] = b; axis[2] = c2; axis[3] = d;
        return value;
      }
      function clamp(value, top) { return value <= 0 ? 0 : value >= top ? top : f(value + half1) | 0; }

      // Sixteen texels in `texel` become four words at `to`.
      function pack(to) {
        var t = texel, light = bright, i, m = cov, n = sixteenth, w = weight;
        var s0 = 0, s1 = 0, s2 = 0, s3 = 0, xx = 0, xy = 0, xz = 0, xw = 0, yy = 0, yz = 0, yw = 0, zz = 0, zw = 0, vv = 0;
        for (i = 0; i < 64; i += 4) {
          var r = t[i], g = t[i + 1], b = t[i + 2], a = t[i + 3];
          light[i] = r; light[i + 1] = g; light[i + 2] = b; light[i + 3] = a;
          s0 = s0 + r | 0; s1 = s1 + g | 0; s2 = s2 + b | 0; s3 = s3 + a | 0;
          xx = xx + imul(r, r) | 0; xy = xy + imul(r, g) | 0; xz = xz + imul(r, b) | 0; xw = xw + imul(r, a) | 0; yy = yy + imul(g, g) | 0;
          yz = yz + imul(g, b) | 0; yw = yw + imul(g, a) | 0; zz = zz + imul(b, b) | 0; zw = zw + imul(b, a) | 0; vv = vv + imul(a, a) | 0;
        }
        var wx = w[0], wy = w[1], wz = w[2], ww = w[3], n0 = f(f(s0) * n), n1 = f(f(s1) * n), n2 = f(f(s2) * n), n3 = f(f(s3) * n);
        m[0] = f(f(f(f(xx) - f(n0 * f(s0))) * wx) * wx); m[5] = f(f(f(f(yy) - f(n1 * f(s1))) * wy) * wy);
        m[10] = f(f(f(f(zz) - f(n2 * f(s2))) * wz) * wz); m[15] = f(f(f(f(vv) - f(n3 * f(s3))) * ww) * ww);
        m[1] = m[4] = f(f(f(f(xy) - f(n0 * f(s1))) * wx) * wy); m[2] = m[8] = f(f(f(f(xz) - f(n0 * f(s2))) * wx) * wz);
        m[3] = m[12] = f(f(f(f(xw) - f(n0 * f(s3))) * wx) * ww); m[6] = m[9] = f(f(f(f(yz) - f(n1 * f(s2))) * wy) * wz);
        m[7] = m[13] = f(f(f(f(yw) - f(n1 * f(s3))) * wy) * ww); m[11] = m[14] = f(f(f(f(zw) - f(n2 * f(s3))) * wz) * ww);
        mean[0] = n0; mean[1] = n1; mean[2] = n2; mean[3] = n3;
        var all = f(f(f(m[0] + m[5]) + m[10]) + m[15]);

        var energy = along(-1), least = f(f(all - energy) + f(energy * fine)), mode = 6, turn = -1;
        best[0] = axis[0]; best[1] = axis[1]; best[2] = axis[2]; best[3] = axis[3];
        if (least > quiet) {
          for (var c = 0; c < 4; c++) {
            var own = m[5 * c];
            if (f(f(f(all - own) * coarse) + f(own * middle)) > least) continue;
            energy = along(c);
            var off = f(f(all - own) - energy);
            var five = f(off + f(f(energy + own) * coarse));
            var four = f(f(f(off + f(energy * coarse)) + f(own * middle)) + shallow);
            var swap = f(f(f(off + f(energy * middle)) + f(own * coarse)) + shallow), next = 0;
            if (five < least) { least = five; next = 5; }
            if (four < least) { least = four; next = 4; }
            if (swap < least) { least = swap; next = 3; }
            if (next > 0) { mode = next; turn = c; best[0] = axis[0]; best[1] = axis[1]; best[2] = axis[2]; best[3] = axis[3]; }
          }
        }
        wordAt = to; word = 0; cursor = 0;
        if (mode === 6) six(); else turned(mode, turn);
      }
      function fitSteps(count) {
        var t = bright, a = f(best[0] * weight[0]), b = f(best[1] * weight[1]), c = f(best[2] * weight[2]), d = f(best[3] * weight[3]);
        var bias = f(f(f(f(a * mean[0]) + f(b * mean[1])) + f(c * mean[2])) + f(d * mean[3])), least = f(0), most = f(0), i, k;
        for (i = 0; i < 64; i += 4) {
          var v = f(f(f(f(f(a * t[i]) + f(b * t[i + 1])) + f(c * t[i + 2])) + f(d * t[i + 3])) - bias);
          if (v < least) least = v;
          if (v > most) most = v;
        }
        var inset = f(f(most - least) * (count === 2 ? inset2 : count === 3 ? inset3 : inset4));
        least = f(least + inset); most = f(most - inset);
        lineFrom = least; lineTo = most;
        var top = (1 << count) - 1, scale = most > least ? f(f(top) / f(most - least)) : f(0), shift = f(half1 - f(f(bias + least) * scale));
        a = f(a * scale); b = f(b * scale); c = f(c * scale); d = f(d * scale);
        for (i = 0, k = 0; k < 16; i += 4, k++) {
          var s = f(f(f(f(f(a * t[i]) + f(b * t[i + 1])) + f(c * t[i + 2])) + f(d * t[i + 3])) + shift) | 0;
          steps[k] = s < 0 ? 0 : s > top ? top : s;
        }
      }
      // The first texel's top bit is implied.
      function putSteps(from, count) {
        put(from[0], count - 1);
        for (var k = 1; k < 16; k++) put(from[k], count);
      }
      function norm2() { return f(f(f(f(best[0] * best[0]) + f(best[1] * best[1])) + f(best[2] * best[2])) + f(best[3] * best[3])); }
      function six() {
        fitSteps(4);
        var norm = f(f(1) / norm2()), p0 = lastBit(f(lineFrom * norm), lowEnd), p1 = lastBit(f(lineTo * norm), highEnd), a = lowEnd, b = highEnd;
        if ((steps[0] & 8) !== 0) {
          for (var k = 0; k < 16; k++) steps[k] = 15 - steps[k];
          a = highEnd; b = lowEnd;
          var p = p0; p0 = p1; p1 = p;
        }
        put(64, 7);
        for (var c = 0; c < 4; c++) { put(a[c] >> 1, 7); put(b[c] >> 1, 7); }
        put(p0, 1); put(p1, 1);
        putSteps(steps, 4);
      }
      function lastBit(place, end) {
        var odd = f(0), all = f(0), c;
        for (c = 0; c < 4; c++) {
          var w = weight[c], v = w > 0 ? clamp(f(mean[c] + f(f(place * best[c]) / w)), 255) : 0;
          end[c] = v;
          all = f(all + w);
          if ((v & 1) !== 0) odd = f(odd + w);
        }
        var p = f(f(2) * odd) > all ? 1 : 0;
        for (c = 0; c < 4; c++) if ((end[c] & 1) !== p) end[c] += end[c] >= mean[c] && end[c] > 0 || end[c] === 255 ? -1 : 1;
        return p;
      }
      function turned(mode, turn) {
        var t = texel, wide = mode === 5, colourBits = mode === 3 ? 3 : 2, loneBits = mode === 4 ? 3 : 2, i, k, s;
        fitSteps(colourBits);
        var norm = norm2(), from = f(lineFrom / norm), to = f(lineTo / norm), high = (1 << colourBits) - 1;
        if ((steps[0] & (colourBits === 3 ? 4 : 2)) !== 0) {
          for (k = 0; k < 16; k++) steps[k] = high - steps[k];
          s = from; from = to; to = s;
        }
        var least = 255, most = 0;
        for (i = turn; i < 64; i += 4) {
          if (t[i] < least) least = t[i];
          if (t[i] > most) most = t[i];
        }
        var inset = f(f(most - least) * (loneBits === 2 ? inset2 : inset3)), width = wide ? 8 : 6, limit = (1 << width) - 1, top = (1 << loneBits) - 1;
        var l0 = clamp(f(f(f(f(least) + inset) * f(limit)) / f(255)), limit), l1 = clamp(f(f(f(f(most) - inset) * f(limit)) / f(255)), limit);
        var e0 = f(f(f(l0) * f(255)) / f(limit)), e1 = f(f(f(l1) * f(255)) / f(limit));
        var scale = l1 > l0 ? f(f(top) / f(e1 - e0)) : f(0), shift = f(half1 - f(e0 * scale));
        for (i = turn, k = 0; k < 16; i += 4, k++) {
          s = f(f(f(t[i]) * scale) + shift) | 0;
          lone[k] = s < 0 ? 0 : s > top ? top : s;
        }
        if ((lone[0] >> loneBits - 1 & 1) !== 0) {
          for (k = 0; k < 16; k++) lone[k] = top - lone[k];
          s = l0; l0 = l1; l1 = s;
        }
        put(wide ? 32 : 16, wide ? 6 : 5);
        put(turn === 3 ? 0 : turn + 1, 2);
        if (!wide) put(mode === 3 ? 1 : 0, 1);
        var count = wide ? 7 : 5, full = (1 << count) - 1;
        for (var c = 0; c < 3; c++) {
          k = c === turn ? 3 : c;
          var slope = weight[k] > 0 ? f(best[k] / weight[k]) : f(0);
          put(clamp(f(f(f(mean[k] + f(from * slope)) * f(full)) / f(255)), full), count);
          put(clamp(f(f(f(mean[k] + f(to * slope)) * f(full)) / f(255)), full), count);
        }
        put(l0, width); put(l1, width);
        putSteps(mode === 3 ? lone : steps, 2);
        putSteps(mode === 3 ? steps : lone, wide ? 2 : 3);
      }

      // One picture with all its levels, the largest first.
      function run(coded, limit, blocks, kind, room) {
        data = coded; at = 0;
        need(data.length > 0);
        var side = 1 << data[0] - 1, length = 0, starts = [], s, l;
        need(data[0] >= 2 && data[0] <= 13);
        while (side > limit) side >>= 1;
        for (s = side; s > 0; s >>= 1) { starts.push(length); length += blocks ? 16 * Math.max(1, s >> 2) * Math.max(1, s >> 2) : 4 * s * s; }
        var out = room && room.byteLength === length ? new Uint8Array(room) : new Uint8Array(length), whole = new Int32Array(out.buffer);
        words = whole;
        weight.set(kinds[kind]);
        decode(limit, function (level, size, from, to) {
          var t = texel, all = texels, start = starts[level], x, i;
          if (!blocks) { out.set(all.subarray(0, 4 * size * (to - from)), start + 4 * size * from); return; }
          if (size < 4) {
            // A block still spans four texels at the last two levels.
            for (i = 0; i < 16; i++) for (x = 0; x < 4; x++) t[4 * i + x] = all[4 * ((i >> 2) % size * size + (i & 3) % size) + x];
            pack(start >> 2);
            return;
          }
          for (var across = size >> 2, y = from; y < to; y += 4) for (x = 0; x < across; x++) {
            for (var k = 0; k < 4; k++) {
              var p = 4 * ((y - from + k) * size + 4 * x), q = 16 * k;
              for (i = 0; i < 16; i++) t[q + i] = all[p + i];
            }
            pack(start + 16 * ((y >> 2) * across + x) >> 2);
          }
        });
        return out.buffer;
      }
      return run;
    },
    // The other half of what a worker runs.
    serve: function (run) {
      self.onmessage = function (event) {
        var m = event.data;
        try {
          var out = run(new Uint8Array(m[1]), m[2], m[3], m[4], m[5]);
          self.postMessage([m[0], out], [out]);
        } catch (error) { self.postMessage([m[0], null, String(error)]); }
      };
    },

    start: function () {
      var own = LabSurfaces;
      if (own.broken || own.crew.length > 0) return own.crew.length;
      try {
        own.link = URL.createObjectURL(new Blob(['(' + own.serve + ')((' + own.work + ')());'], { type: 'text/javascript' }));
        for (var i = Math.max(2, Math.min(4, (navigator.hardwareConcurrency || 2) - 1)); i > 0; i--) {
          var worker = new Worker(own.link);
          worker.load = 0;
          worker.onmessage = own.hear;
          worker.onerror = own.lost;
          own.crew.push(worker);
        }
        own.done = own.silent = 0;
        own.began = performance.now();
      } catch (error) { own.fail(String(error)); }
      return own.crew.length;
    },
    hear: function (event) {
      var own = LabSurfaces, m = event.data, job = own.jobs[m[0]];
      own.silent = 0;
      this.load--;
      if (m[1]) own.done++;
      if (!job) { if (m[1]) own.keep(m[1]); return; }
      job.bytes = m[1];
      // A damaged picture is the game's to report. Anything else is ours.
      job.failed = !m[1];
      if (job.failed && m[2].indexOf('Damaged surface') < 0) own.fail(m[2]);
    },
    lost: function (event) {
      if (event && event.preventDefault) event.preventDefault();
      LabSurfaces.fail(event && event.message || 'a worker did not start');
    },
    // From here on nobody asks again before the page is opened anew.
    fail: function (why) {
      var own = LabSurfaces;
      if (own.broken) return;
      own.broken = true;
      console.log('Surfaces: the workers are gone and the game unpacks by itself (' + why + ').');
      own.end();
      for (var id in own.jobs) if (!own.jobs[id].bytes) own.jobs[id].failed = true;
    },
    // The room of a picture that has been taken serves for one of the next.
    keep: function (bytes) { if (LabSurfaces.spare.length < 4) LabSurfaces.spare.push(bytes); },
    end: function () {
      var own = LabSurfaces;
      own.crew.forEach(function (worker) { worker.onmessage = worker.onerror = null; worker.terminate(); });
      own.crew = []; own.spare = [];
      if (own.link) URL.revokeObjectURL(own.link);
      own.link = '';
    }
  },

  // How many workers there are, none if they can't be had. Whoever joins
  // leaves again, and with the last one the workers go.
  LabyrinthSurfacesJoin__deps: ['$LabSurfaces'],
  LabyrinthSurfacesJoin: function () { LabSurfaces.holds++; return LabSurfaces.start(); },
  LabyrinthSurfacesLeave__deps: ['$LabSurfaces'],
  LabyrinthSurfacesLeave: function () {
    var own = LabSurfaces;
    if (own.holds === 0 || --own.holds > 0) return;
    if (own.crew.length > 0) console.log('Surfaces: ' + own.done + ' pictures unpacked by ' + own.crew.length + ' workers in ' + Math.round(performance.now() - own.began) + ' ms.');
    own.end();
    own.jobs = {};
  },
  // Sends one coded picture away and returns its number, 0 if nobody is there.
  LabyrinthSurfacesAsk__deps: ['$LabSurfaces'],
  LabyrinthSurfacesAsk: function (ptr, length, widest, blocks, kind) {
    var own = LabSurfaces, worker = null;
    own.crew.forEach(function (one) { if (!worker || one.load < worker.load) worker = one; });
    if (!worker) return 0;
    var coded = HEAPU8.slice(ptr, ptr + length).buffer, room = own.spare.pop(), id = own.next++;
    try { worker.postMessage([id, coded, widest, blocks !== 0, kind, room], room ? [coded, room] : [coded]); }
    catch (error) { own.fail(String(error)); return 0; }
    worker.load++;
    own.jobs[id] = { bytes: null, failed: false };
    return id;
  },
  // Its length once it is there, 0 before that, -1 if it will never come.
  LabyrinthSurfacesReady__deps: ['$LabSurfaces'],
  LabyrinthSurfacesReady: function (id) {
    var own = LabSurfaces, job = own.jobs[id], now = performance.now();
    if (!job || job.failed) return -1;
    if (job.bytes) return job.bytes.byteLength;
    // Nothing can be heard while the game holds the thread, so a long pause
    // counts for little. A tenth of a second at a time makes ten.
    own.silent += Math.min(100, Math.max(0, now - own.seen));
    own.seen = now;
    if (own.silent > 10000) own.fail('no answer for ten seconds');
    return job.failed ? -1 : 0;
  },
  // Copies it out. An empty address only forgets it.
  LabyrinthSurfacesTake__deps: ['$LabSurfaces'],
  LabyrinthSurfacesTake: function (id, ptr, length) {
    var own = LabSurfaces, job = own.jobs[id], fits = !!(job && job.bytes && ptr && job.bytes.byteLength === length);
    delete own.jobs[id];
    if (fits) HEAPU8.set(new Uint8Array(job.bytes), ptr);
    if (job && job.bytes) own.keep(job.bytes);
    return fits ? 1 : 0;
  }
});
