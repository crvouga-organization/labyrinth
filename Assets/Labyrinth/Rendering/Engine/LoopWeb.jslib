mergeInto(LibraryManager.library, {
  // For Apple's chips the browser writes a `volatile` into every loop that it
  // can't prove to end (ANGLE, EnsureLoopForwardProgress.cpp). Such a value
  // lives in memory, and a dot then pays for that memory whether it comes by
  // the loop or not. The browser believes a loop that counts one integer up to
  // a constant. Unity writes them otherwise: up to a number worked out before,
  // or `while(true)`. So each of those gets a counter that runs far beyond any
  // real count, and its own end stays inside: the same steps, the same picture.
  // What is written in no way known here passes as it is, and the log says so.
  $LabLoops: {
    // The longest real one takes 44 steps, through a cloud.
    most: 65536,
    told: false,
    // From the bracket at `at` to the one that closes it, or -1.
    past: function (text, at, open, close) {
      for (var deep = 0, i = at; i < text.length; i++)
        if (text[i] === open) deep++; else if (text[i] === close && --deep === 0) return i + 1;
      return -1;
    },
    changes: function (name, body) { return new RegExp('\\b' + name + '\\s*(?:[-+*/%&|^]|<<|>>)?=(?!=)|\\b' + name + '\\s*(?:\\+\\+|--)|(?:\\+\\+|--)\\s*' + name + '\\b').test(body); },
    // Whether the browser can tell by itself that this one ends.
    ends: function (text, head, body) {
      var m = /^\s*(\w+)\s*(?:<|<=|>|!=|==)\s*(?:u?int\()?(\w+)\)?\s*$/.exec(head[1]);
      if (!m || LabLoops.changes(m[1], body) || !new RegExp('^\\s*' + m[1] + '\\s*(?:\\+\\+|--)\\s*$').test(head[2])) return false;
      return /^\d+u?$/.test(m[2]) || new RegExp('\\buniform\\b[^;{}]*\\b' + m[2] + '\\s*;').test(text);
    },
    rewrite: function (text) {
      var out = '', from = 0, count = 0, word = /\b(for|while|do)\b\s*([({])/g, m;
      while ((m = word.exec(text))) {
        var at = m.index + m[0].length - 1, past = m[1] === 'do' ? at : LabLoops.past(text, at, '(', ')');
        if (past < 0) return text;
        var inside = text.slice(at + 1, past - 1), brace = /^\s*\{/.exec(text.slice(past, past + 200));
        var start = brace ? past + brace[0].length : -1, end = brace ? LabLoops.past(text, start - 1, '{', '}') : -1, body = end < 0 ? '' : text.slice(start, end);
        var head = m[1] === 'for' ? inside.split(';') : [], name = 'labLoop' + count, own = null;
        if (head.length === 3 && end > 0 && LabLoops.ends(text, head, body)) continue;
        var first = head.length === 3 && /^\s*(u?int)\s+(\w+)\s*=\s*(?:u?int\()*(\d+)u?\)*\s*$/.exec(head[0]), last = first && new RegExp('^\\s*' + first[2] + '\\s*<([\\s\\S]+)$').exec(head[1]);
        if (end > 0 && m[1] === 'while' && /^\s*true\s*$/.test(inside)) own = '';
        else if (end > 0 && last && new RegExp('^\\s*' + first[2] + '\\s*\\+\\+\\s*$').test(head[2]) && !LabLoops.changes(first[2], body))
          own = first[1] + ' ' + first[2] + ' = ' + first[1] + '(' + name + ' + ' + first[3] + '); if (!(' + first[2] + ' < ' + last[1].trim() + ')) break;';
        if (own === null || text.indexOf(name) >= 0) {
          if (!LabLoops.told) console.log('Programs: a loop is written in a way that LoopWeb.jslib does not know and stays as it is: ' + text.slice(m.index, m.index + 90).replace(/\s+/g, ' '));
          LabLoops.told = true;
          continue;
        }
        out += text.slice(from, m.index) + 'for (int ' + name + ' = 0; ' + name + ' < ' + LabLoops.most + '; ' + name + '++) {' + own;
        // On from behind the bracket: there may be loops inside.
        from = word.lastIndex = start;
        count++;
      }
      return count ? out + text.slice(from) : text;
    }
  },
  LabyrinthLoopsEnd__deps: ['$GL', '$LabLoops'],
  LabyrinthLoopsEnd: function () {
    var plain = GLctx && GLctx.shaderSource;
    if (!plain || plain.ends) return;
    var next = function (shader, text) {
      var better = text;
      try { better = LabLoops.rewrite(text); }
      catch (error) { console.log('Programs: LoopWeb.jslib failed and changed nothing: ' + error); }
      plain.call(GLctx, shader, better);
    };
    // Others change the text on its way too, and must not do it twice: TreeWeb.jslib.
    for (var mark in plain) next[mark] = plain[mark];
    next.ends = true;
    GLctx.shaderSource = next;
  }
});
