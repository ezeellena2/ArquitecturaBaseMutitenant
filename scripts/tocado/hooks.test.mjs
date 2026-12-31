// Copias de prueba sin configuración personal ni operaciones de red.
import test from 'node:test';
import assert from 'node:assert/strict';
import { cpSync, existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { spawnSync } from 'node:child_process';

const raiz = resolve(import.meta.dirname, '../..');
function copia(t) {
  const base = join(raiz, '.local');
  mkdirSync(base, { recursive: true });
  const cwd = mkdtempSync(join(base, 'hooks con espacios-'));
  t.after(() => rmSync(cwd, { recursive: true, force: true }));
  const env = { ...process.env, CI: '', GIT_CONFIG_GLOBAL: join(cwd, 'global'), GIT_CONFIG_NOSYSTEM: '1' };
  for (const key of ['GIT_DIR', 'GIT_WORK_TREE', 'GIT_INDEX_FILE', 'GIT_CONFIG_COUNT']) delete env[key];
  const run = (cmd, args, extra = {}) => spawnSync(cmd, args, { cwd, env: { ...env, ...extra }, encoding: 'utf8' });
  const git = (...args) => run('git', args);
  assert.equal(git('init', '-q').status, 0);
  cpSync(join(raiz, 'scripts/hooks'), join(cwd, 'scripts/hooks'), { recursive: true });
  const activar = (extra) => run(process.execPath, ['scripts/hooks/activar.mjs'], extra);
  const valor = () => git('config', '--local', '--get', 'core.hooksPath').stdout.trim();
  return { cwd, git, activar, valor };
}

test('un clon nuevo queda activo y el segundo arranque no reescribe la configuración', t => {
  const { cwd, git, activar, valor } = copia(t);
  const inicio = activar();
  assert.equal(inicio.status, 0, inicio.stderr);
  assert.equal(valor(), 'scripts/hooks');
  const config = () => readFileSync(join(cwd, '.git/config'), 'utf8');
  const antes = config();
  assert.equal(activar().status, 0);
  assert.equal(config(), antes);
  writeFileSync(join(cwd, 'scripts/hooks/pre-commit'), '#!/bin/sh\necho control-local >&2\nexit 1\n');
  const intento = git('-c', 'user.name=Local', '-c', 'user.email=test@example.invalid', 'commit', '--allow-empty', '-m', 'prueba');
  assert.notEqual(intento.status, 0);
  assert.match(intento.stderr, /control-local/);
});

test('respeta un directorio personalizado local o global y los hooks tradicionales', t => {
  const { cwd, git, activar, valor } = copia(t);
  for (const scope of ['--global', '--local']) {
    git('config', scope, 'core.hooksPath', 'mis-hooks');
    assert.match(activar().stderr, /mis-hooks/);
    assert.equal(valor(), scope === '--global' ? '' : 'mis-hooks');
    git('config', scope, '--unset', 'core.hooksPath');
  }
  writeFileSync(join(cwd, '.git/hooks/pre-push'), '#!/bin/sh\n', { mode: 0o755 });
  assert.match(activar().stderr, /pre-push/);
  assert.equal(valor(), '');
});

test('omite CI y no habilita un juego incompleto ni un post-commit heredado', t => {
  const { cwd, activar, valor } = copia(t);
  assert.equal(activar({ CI: 'true' }).status, 0);
  assert.equal(valor(), '');
  const post = join(cwd, 'scripts/hooks/post-commit');
  assert.equal(existsSync(post), false);
  writeFileSync(post, 'exit 1');
  assert.match(activar().stderr, /post-commit/);
  rmSync(post);
  rmSync(join(cwd, 'scripts/hooks/commit-msg'));
  assert.match(activar().stderr, /commit-msg/);
  assert.equal(valor(), '');
});

test('Codex y Claude verifican al iniciar y la compilación local incluye el control', () => {
  const leer = ruta => readFileSync(join(raiz, ruta), 'utf8');
  for (const ruta of ['.codex/hooks.json', '.claude/settings.json']) {
    assert.match(JSON.parse(leer(ruta)).hooks.SessionStart[0].hooks[0].command, /scripts\/hooks\/activar\.mjs/);
  }
  assert.match(leer('Directory.Build.targets'), /scripts\/hooks\/activar\.mjs/);
  assert.doesNotMatch(leer('scripts/hooks/instalar.ps1'), /Register-ScheduledTask|sincronizar-main/);
});
