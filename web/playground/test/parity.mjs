// Checks the compiled WebAssembly against golden.json, which a C# test pins to the real
// receiver maths. Run: node test/parity.mjs   (after `cargo build --release --target wasm32-unknown-unknown`)
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { dirname, join } from 'node:path';

const here = dirname(fileURLToPath(import.meta.url));
const root = join(here, '..');
const wasmPath = process.argv[2] ?? join(root, 'target/wasm32-unknown-unknown/release/steerium_core.wasm');
const { instance } = await WebAssembly.instantiate(readFileSync(wasmPath), {});
const w = instance.exports;
const golden = JSON.parse(readFileSync(join(root, 'golden.json'), 'utf8'));

let worst = 0, n = 0;
const fail = [];
const check = (label, got, want) => {
  n++;
  const err = Math.abs(got - want);
  worst = Math.max(worst, err);
  if (!(err <= 1e-12)) fail.push(`${label}: wasm ${got} vs C# ${want}`);
};
for (const t of golden.axis) check(`axis ${JSON.stringify([t.a, t.r, t.d, t.c, t.g])}`, w.map_to_axis(t.a, t.r / 2, t.d, t.c, t.g), t.o);
for (const t of golden.pedal) check(`pedal ${JSON.stringify([t.v, t.d, t.c])}`, w.map_pedal(t.v, t.d, t.c), t.o);

// Properties the maths promises, independent of the golden file.
const near = (a, b) => Math.abs(a - b) < 1e-12;
n++; if (!near(w.smooth(0, 1, 1), 1)) fail.push('smooth alpha=1 must pass through');
n++; if (!near(w.smooth(0.5, 1, 0.01), 0.5 + 0.01 * 0.5)) fail.push('smooth alpha=0.01 step');
n++; if (w.samples_to_reach(1, 0.9) !== 1) fail.push('alpha=1 reaches in 1 sample');
n++; if (w.samples_to_reach(0.5, 0.9) !== 4) fail.push(`alpha=0.5 to 90% should be 4, got ${w.samples_to_reach(0.5, 0.9)}`);
n++; if (w.samples_to_reach(0.5, 1.5) !== -1) fail.push('bad fraction returns -1');

if (fail.length) { console.error(fail.slice(0, 20).join('\n')); console.error(`${fail.length} of ${n} checks failed`); process.exit(1); }
console.log(`parity ok: ${n} checks, worst difference ${worst.toExponential(2)}`);
