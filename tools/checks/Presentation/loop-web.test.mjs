// What LoopWeb.jslib does to the text of a program, tried on loops as Unity writes them. No browser is involved.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { runInNewContext } from 'node:vm';

const read = name => readFileSync(new URL(`../../../Assets/Labyrinth/Rendering/Engine/${name}.jslib`, import.meta.url), 'utf8');

function page() {
  const said = [], given = [], library = {}, plain = function (shader, text) { given.push(text); };
  const world = { LibraryManager: { library }, mergeInto: Object.assign, console: { log: line => said.push(line) }, GLctx: { shaderSource: plain } };
  runInNewContext(read('LoopWeb') + read('TreeWeb'), world);
  world.LabLoops = library.$LabLoops;
  runInNewContext('var LabLoops = this.LabLoops', world);
  return { said, given, library, world, rewrite: text => library.$LabLoops.rewrite(text), send: text => { world.GLctx.shaderSource('shader', text); return given.at(-1); } };
}

// Three ways of one lamp loop, as they stood in a finished build, and one that ends by itself.
const counted = 'x = 0.0;\nfor(uint u_xlatu_loop_1 = uint(uint(0u)) ; u_xlatu_loop_1<u_xlatu58 ; u_xlatu_loop_1++)\n{\n  int k = int(u_xlatu_loop_1);\n  if(k == 3) {continue;}\n  visit(k);\n}\n';
const endless = 'u_xlat22.w = 0;\nwhile(true){\n  u_xlatb98 = u_xlat22.w>=u_xlatu55;\n  if(u_xlatb98){break;}\n  visit(u_xlat22.w);\n  u_xlat22.w = u_xlat22.w + 1;\n}\n';
const fixed = 'for(int u_xlati_loop_2 = int(0) ; u_xlati_loop_2<8 ; u_xlati_loop_2++)\n{\n  visit(u_xlati_loop_2);\n}\n';
// The browser's own test, from EnsureLoopForwardProgress.cpp.
const believed = text => [...text.matchAll(/\b(?:for\s*\(([^;]*);([^;]*);([^)]*)\)|while\s*\(|do\s*\{)/g)].every(m => m[2] && /^\s*(\w+)\s*<\s*\d+\s*$/.test(m[2]) && /^\s*\w+\+\+\s*$/.test(m[3]));

function walk(text, end) {
  const seen = [], script = text.replace(/\b(?:uint|int) (\w+) =/g, 'let $1 =').replace(/\bu?int\(/g, 'Number(').replace(/\b(\d+)u\b/g, '$1');
  runInNewContext(`var x, k, u_xlatb98, u_xlatu58 = ${end}, u_xlatu55 = ${end}, u_xlat22 = {};\n${script}`, { visit: k => seen.push(k) });
  return seen;
}

test('every loop of a finished build ends in a way the browser believes, after the same steps', () => {
  const { rewrite, said } = page();
  for (const [text, known] of [[counted, false], [endless, false], [fixed, true], [counted + endless + fixed, false]]) {
    const next = rewrite(text);
    assert.equal(believed(text), known);
    assert.ok(believed(next), next);
    for (const end of [0, 1, 4, 32, 44]) assert.deepEqual(walk(next, end), walk(text, end));
    assert.equal(rewrite(next), next, 'a second time there is nothing left to do');
  }
  assert.equal(rewrite(fixed), fixed);
  assert.deepEqual(said, []);
});

test('a loop inside a loop gets a counter of its own', () => {
  const { rewrite } = page(), twice = counted.replace('visit(k);', endless.replaceAll('visit(', 'visit(100 * k + '));
  const next = rewrite(twice);
  assert.ok(believed(next) && next.includes('labLoop0') && next.includes('labLoop1'), next);
  for (const end of [0, 2, 5]) assert.deepEqual(walk(next, end), walk(twice, end));
});

test('what it does not know passes as it is, and the log says so once', () => {
  for (const odd of [
    'do { x = 1.0; } while(x < 2.0);\n',
    'while(x < y){ x = x + 1.0; }\n',
    'for(float f = 0.0 ; f<y ; f+=0.1)\n{ visit(1); }\n',
    'for(uint a = 0u ; a<b ; a++)\n{ a = a + 1u; }\n',
    'for(uint a = 0u ; a<b ; a++) visit(1);\n',
    'for(uint a = 0u ; a<b ; a++)\n{ visit(1);\n',
  ]) {
    const { rewrite, said } = page();
    assert.equal(rewrite(odd), odd);
    assert.equal(rewrite(odd + 'x = 1.0;'), odd + 'x = 1.0;');
    assert.equal(said.length, 1, odd);
    assert.match(said[0], /LoopWeb\.jslib/);
  }
  const { rewrite, said } = page(), uniform = 'uniform int _Many;\nfor(int a = 0 ; a<_Many ; a++)\n{ visit(a); }\n';
  assert.equal(rewrite(uniform), uniform);
  assert.deepEqual(said, []);
});

test('it stands in the way of a program once, together with what the trees need', () => {
  const tree = 'uniform vec4 _TreeDraw;\nvoid main()\n{\n' + counted + 'gl_Position = p;\n}\n';
  for (const first of ['LabyrinthLoopsEnd', 'LabyrinthTreesAgree']) {
    const { library, send, given, world } = page(), second = first === 'LabyrinthLoopsEnd' ? 'LabyrinthTreesAgree' : 'LabyrinthLoopsEnd';
    for (const name of [first, first, second, second, first]) { world.call = library[name]; runInNewContext('call()', world); }
    const got = send(tree);
    assert.equal(given.length, 1);
    assert.equal(got.split('invariant gl_Position;').length, 2, 'said once');
    assert.ok(believed(got), got);
  }
});
