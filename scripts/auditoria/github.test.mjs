import { test } from 'node:test';
import assert from 'node:assert/strict';
import { corridaDelCI } from './github.mjs';

const sha = 'a'.repeat(40);
const corrida = (id, event, conclusion, x = {}) =>
  ({id,event,conclusion,head_sha:sha,head_branch:'main',path:'.github/workflows/ci.yml',created_at:'2026-12-2'+id+'T07:17:00Z',...x});

test('la evidencia sale de la pasada completa más vieja en verde y no de una noche sin cambios', () => {
  const corridas = [corrida(5,'schedule','success'),corrida(4,'workflow_dispatch','success'),corrida(3,'schedule','failure'),corrida(2,'push','success')];
  assert.equal(corridaDelCI(corridas,sha).id,4);
  assert.equal(corridaDelCI(corridas.slice(2),sha).id,3);
  assert.equal(corridaDelCI(corridas.slice(3),sha).id,2);
});

test('no toma corridas de un PR, de otra rama, de otro flujo ni de otro commit', () => {
  assert.equal(corridaDelCI([corrida(1,'pull_request','success'),corrida(2,'workflow_dispatch','success',{head_branch:'otra'}),
    corrida(3,'push','success',{path:'.github/workflows/secretos.yml'}),corrida(4,'push','success',{head_sha:'b'.repeat(40)})],sha),undefined);
});
