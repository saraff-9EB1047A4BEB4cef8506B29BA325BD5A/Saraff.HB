import { spawnSync } from 'node:child_process';
import { existsSync } from 'node:fs';
import path from 'node:path';

const [tool, ...args] = process.argv.slice(2);
const projectDir = process.cwd();
const entries = {
  vite: 'node_modules/vite/bin/vite.js',
  vitest: 'node_modules/vitest/vitest.mjs',
};

if (!tool || !(tool in entries)) {
  console.error('Usage: node scripts/run-vite.mjs <vite|vitest> [...args]');
  process.exit(1);
}

const entry = path.join(projectDir, entries[tool]);

function run(cwd, toolEntry) {
  const result = spawnSync(process.execPath, [toolEntry, ...args], {
    cwd,
    stdio: 'inherit',
    env: process.env,
  });
  if (result.error) {
    console.error(result.error);
    process.exit(1);
  }
  process.exit(result.status ?? 1);
}

const hasHash = projectDir.includes('#');

if (!hasHash || process.platform !== 'win32') {
  run(projectDir, entry);
}

// Vite resolves project paths through URL parsing, which breaks when the path
// contains '#'. Map the deepest clean ancestor to a spare drive letter via
// `subst` so the same sources are served from a clean path.
let ancestor = null;
let current = projectDir;
while (true) {
  const parent = path.dirname(current);
  if (parent === current) break;
  const relative = path.relative(parent, projectDir);
  if (!relative.split(path.sep).some((part) => part.includes('#'))) {
    ancestor = parent;
    current = parent;
    // keep the mapped path below the drive root
    if (path.dirname(parent) === parent) break;
    continue;
  }
  break;
}

if (!ancestor) {
  console.error(`Cannot find a clean directory without '#' above ${projectDir}`);
  process.exit(1);
}

let drive = null;
for (const letter of 'ZYXWVUTSRQPONMLKJIHGFED') {
  if (!existsSync(`${letter}:\\`)) {
    drive = `${letter}:`;
    break;
  }
}
if (!drive) {
  console.error('No free drive letter for subst');
  process.exit(1);
}

const mapped = spawnSync('subst', [drive, ancestor], { stdio: 'inherit' });
if (mapped.status !== 0) {
  console.error(`subst ${drive} "${ancestor}" failed`);
  process.exit(1);
}

const mappedCwd = path.join(`${drive}${path.sep}`, path.relative(ancestor, projectDir));
// Resolve the tool through the mapped drive so Node/Vite do not fall back to
// the original path containing '#'.
const mappedEntry = path.join(mappedCwd, entries[tool]);

try {
  const result = spawnSync(process.execPath, [mappedEntry, ...args], {
    cwd: mappedCwd,
    stdio: 'inherit',
    env: process.env,
  });
  spawnSync('subst', [drive, '/D'], { stdio: 'ignore' });
  if (result.error) {
    console.error(result.error);
    process.exit(1);
  }
  process.exit(result.status ?? 1);
} catch (error) {
  spawnSync('subst', [drive, '/D'], { stdio: 'ignore' });
  throw error;
}
