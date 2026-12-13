#!/usr/bin/env node
// Corre las pruebas de mutantes sobre Domain (KAN-686) y deja el informe en .local/mutantes/. Stryker reemplaza el
// ensamblado compilado de Domain.UnitTests mientras corre: no lo corras junto con otro build o test del mismo checkout.
import { spawnSync } from 'node:child_process';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const raiz = fileURLToPath(new URL('..', import.meta.url));
const pruebas = join(raiz, 'tests', 'ArquitecturaBaseMultitenant.Domain.UnitTests');
const correr = (cwd, args) => {
  const { status } = spawnSync('dotnet', args, { cwd, stdio: 'inherit' });
  if (status !== 0) process.exit(status ?? 1);
};

correr(raiz, ['tool', 'restore']);
correr(pruebas, ['stryker', '--output', join(raiz, '.local', 'mutantes')]);
