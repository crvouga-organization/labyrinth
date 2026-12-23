mergeInto(LibraryManager.library, {
  // Near trees are lit where their depth is equal to the last bit. The browser
  // may round the same lines differently in two programs unless both say that
  // the place of a corner is invariant, and Unity can't write that. _TreeDraw
  // marks the programs of the near trees, all of them and no others.
  LabyrinthTreesAgree__deps: ['$GL'],
  LabyrinthTreesAgree: function () {
    var plain = GLctx && GLctx.shaderSource;
    if (!plain || plain.agrees) return;
    GLctx.shaderSource = function (shader, text) {
      if (text.indexOf('_TreeDraw') >= 0 && text.indexOf('gl_Position') >= 0)
        text = text.replace('void main()', 'invariant gl_Position;\nvoid main()');
      plain.call(GLctx, shader, text);
    };
    GLctx.shaderSource.agrees = true;
  }
});
