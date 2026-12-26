import assert from 'node:assert/strict';
import { test } from 'node:test';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { mkdtempSync, rmSync, mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { tmpdir } from 'node:os';
import * as fila from './fila.mjs';

function entorno(t) {
  const dir = mkdtempSync(join(tmpdir(), 'turnos-'));
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  return dir;
}

const pausa = ms => new Promise(resolve => setTimeout(resolve, ms));

test('reconoce los comandos reales y conserva exclusión para comandos compuestos o desconocidos', () => {
  for (const [cmd, tipo] of [
    ['node visor.mjs despues', 'visual'],
    ['node scripts/capturar-etapa.mjs --casos etapa.json', 'visual'],
    ['npm test -- CatalogEditorUsedBy.test.tsx -t FieldInUse', 'rapida'],
    ['node --test scripts/arneses/carril.test.mjs', 'rapida'],
    ['node --test "scripts/arneses/**/*.test.mjs"', 'pesada'],
    ['npm test', 'pesada'],
    ['dotnet build ArquitecturaBaseMultitenant.slnx', 'pesada'],
    ['dotnet test --project Api.IntegrationTests.csproj --no-build', 'pesada'],
    ['node scripts/recorrido-usuario.mjs --no-build --width=390', 'recorrido'],
    ['node scripts/recorrido-usuario.mjs --width=390', 'exclusiva'],
    ['npm run test:e2e:real', 'exclusiva'],
    ['node scripts/tocado.mjs', 'pesada'],
    ['node scripts/tocado.mjs --base HEAD~1', 'pesada'],
    ['node scripts/tocado.mjs --plan', 'rapida'],
    ['node visor.mjs && dotnet build', 'exclusiva'],
    ['node visor.mjs | npm test', 'exclusiva'],
    ['npm test -- --coverage', 'pesada'],
    ['npx --yes vitest run src/a.test.tsx --reporter=dot', 'rapida'],
    ['npx --yes vitest run src/modules/integrations', 'rapida'],
    ['npx vitest run src/modules/forms/pages/CatalogEditor src/modules/forms/composition', 'rapida'],
    ['npx vitest run src/modules', 'pesada'],
    ['npx vitest run src src/modules/forms', 'pesada'],
    ['npx vitest run --maxWorkers=3', 'pesada'],
    ['npx vitest run src/modules/forms --coverage', 'pesada'],
    ['node --test scripts/arneses/coordinador', 'pesada'],
    ['npx tsc -b', 'rapida'],
    ['npx --yes oxlint src/modules/forms', 'rapida'],
    ['npm run lint', 'rapida'],
    ['npx tsc -b && npx oxlint src && npx vitest run src/a.test.tsx', 'rapida'],
    ['npx tsc -b && npm test', 'pesada'],
    ['npx tsc -b > salida.txt', 'exclusiva'],
    ['npx tsc -b ; npm test', 'exclusiva'],
    ['cd otra && npx tsc -b', 'exclusiva'],
    ['npm run lint && node scripts/recorrido-usuario.mjs --no-build', 'exclusiva'],
    ['node scripts/capturas-manual-funciones.mjs', 'manual'],
    ['desconocido', 'exclusiva'],
  ]) assert.equal(fila.tipoDeComando(cmd), tipo, cmd);
});

test('distingue la suite entera del back de una corrida dirigida', () => {
  const integracion = 'tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/ArquitecturaBaseMultitenant.Api.IntegrationTests.csproj';
  for (const comando of ['dotnet test', 'dotnet test --no-build', 'dotnet test --no-build --solution ArquitecturaBaseMultitenant.slnx',
    'dotnet build ArquitecturaBaseMultitenant.slnx -v:q && dotnet test --no-build --solution ArquitecturaBaseMultitenant.slnx',
    `dotnet test --project ${integracion} --no-build`, `dotnet test --project ${integracion.replaceAll('/', '\\\\')}`])
    assert.equal(fila.esSuiteEntera(comando), true, comando);
  for (const comando of [`dotnet test --project ${integracion} --no-build -- --filter-class "*.RolesTests"`,
    `dotnet test --project ${integracion} -- --filter-method "*.Un_caso"`, 'dotnet test --project tests/X.Application.UnitTests/X.Application.UnitTests.csproj',
    'dotnet test --project tests/X.ArchitectureTests/X.ArchitectureTests.csproj --no-build', 'dotnet build ArquitecturaBaseMultitenant.slnx',
    'node scripts/tocado.mjs', 'npm test -- a.test.tsx'])
    assert.equal(fila.esSuiteEntera(comando), false, comando);
});

test('coexisten una pesada, un recorrido, dos visuales y cuatro dirigidas en copias distintas', async t => {
  const main = entorno(t);
  let abrir;
  const puerta = new Promise(resolve => { abrir = resolve; });
  const entradas = [];
  const trabajos = ['pesada','recorrido','visual','visual','rapida','rapida','rapida','rapida','rapida','visual','pesada','recorrido']
    .map((tipo,i) => fila.conTurno(main, tipo, async () => {
      entradas.push(i);
      await puerta;
    }, { copia: String(i), cadaCuanto: 5 }));
  try {
    await pausa(30);
    assert.deepEqual(entradas, [0,1,2,3,4,5,6,7]);
    assert.equal(fila.estadoFila(main).filter(f => !f.inicio).length, 4);
  } finally { abrir(); await Promise.all(trabajos); }
  assert.equal(entradas.length, 12);
  assert.deepEqual(fila.estadoFila(main), []);
});

test('mismo turno de llegada aunque el último consulte más seguido', async t => {
  const main = entorno(t);
  const orden = [];
  const ejecutar = (tipo, copia, cadaCuanto, n) => fila.conTurno(main, tipo,
    async () => { orden.push(n); await pausa(25); }, { copia, cadaCuanto });
  await Promise.all([ejecutar('recorrido','A',2,1), ejecutar('recorrido','B',50,2),
    ejecutar('recorrido','C',2,3), ejecutar('rapida','D',2,4)]);
  assert.deepEqual(orden,[1,4,2,3]);
});

test('en una misma copia coinciden los pasos rápidos y una captura, y la del manual no coincide con otra', () => {
  const turno = (id, tipo, copia, inicio = null) => ({ id, tipo, copia, alta: 0, desde: id, inicio });
  const rapida = turno(1, 'rapida', 'A', 5);
  assert.equal(fila.puedeEntrar([rapida, turno(2, 'rapida', 'A')], 2, 10), true);
  assert.equal(fila.puedeEntrar([rapida, turno(2, 'visual', 'A')], 2, 10), true);
  assert.equal(fila.puedeEntrar([turno(1, 'visual', 'A', 5), turno(2, 'visual', 'A')], 2, 10), false);
  for (const tipo of ['pesada', 'recorrido', 'exclusiva'])
    assert.equal(fila.puedeEntrar([rapida, turno(2, tipo, 'A')], 2, 10), false, tipo);
  assert.equal(fila.puedeEntrar([turno(1, 'pesada', 'A', 5), turno(2, 'rapida', 'A')], 2, 10), false);
  const manual = turno(1, 'manual', 'A', 5);
  assert.equal(fila.puedeEntrar([manual, turno(2, 'manual', 'B')], 2, 10), false);
  assert.equal(fila.puedeEntrar([manual, turno(2, 'visual', 'B')], 2, 10), true);
  assert.equal(fila.puedeEntrar([manual, turno(2, 'visual', 'B', 6), turno(3, 'visual', 'C')], 3, 10), false);
});

test('prioridad acotada y FIFO al envejecer, sin adelantar una barrera de E2E', () => {
  const turno = (id,tipo,alta=0) => ({ id, tipo, alta, desde: 10*id, copia:String(id), inicio:null });
  const a=turno(1,'pesada'), b=turno(2,'pesada',1);
  assert.equal(fila.puedeEntrar([a,b],b.id,100),true);
  assert.equal(fila.puedeEntrar([a,b],b.id,180000),false);
  assert.equal(fila.puedeEntrar([a,turno(3,'exclusiva'),turno(4,'recorrido')],4,100),false);
});

test('el vencimiento retira al solicitante y jamás al proceso en ejecución', async t => {
  const main=entorno(t);
  await fila.conTurno(main,'pesada',async () => {
    await assert.rejects(fila.conTurno(main,'pesada',assert.fail,{ esperaMaxima:30,cadaCuanto:5 }),/espera/i);
    assert.equal(fila.estadoFila(main).length,1);
  });
  await assert.rejects(fila.conTurno(main,'visual',async () => { throw Error('fallo propio'); }),/fallo propio/);
  assert.deepEqual(fila.estadoFila(main),[]);
});

test('un candado anterior vivo bloquea otra pesada aunque sea antiguo, pero permite capturas', async t => {
  const main=entorno(t);
  const dir=join(main,'.local','copias','.candado-pesada');
  mkdirSync(dir,{recursive:true});
  writeFileSync(join(dir,'dueno.json'),JSON.stringify({pid:process.pid,desde:new Date(0).toISOString()}));
  const { conCandado } = await import('./carril.mjs');
  assert.equal(fila.estadoFila(main)[0].pid,process.pid);
  await assert.rejects(fila.conTurno(main,'recorrido',assert.fail,{esperaMaxima:30,cadaCuanto:5}),/espera/i);
  await assert.rejects(conCandado(main,'pesada',async () => 1,{esperaMaxima:30,cadaCuanto:5}),/espera/i);
  assert.equal(await fila.conTurno(main,'visual',async () => 42),42);
});

test('quien espera a su propia copia no les quita el lugar a las demás', () => {
  const turno = (id, tipo, copia, inicio = null) => ({ id, tipo, copia, alta: 0, desde: id, inicio });
  const corre = turno(1, 'exclusiva', 'A', 1);
  const deA = [2, 3, 4, 5].map(id => turno(id, 'rapida', 'A'));
  const deB = turno(6, 'rapida', 'B');
  const fila1 = [corre, ...deA, deB];
  for (const t of deA) assert.equal(fila.puedeEntrar(fila1, t.id, 10), false);
  assert.equal(fila.puedeEntrar(fila1, deB.id, 10), true);
  // Cuando termina la exclusiva entran las cuatro que esperaban, por orden de llegada.
  const fila2 = [...deA, deB];
  assert.deepEqual(fila2.map(t => fila.puedeEntrar(fila2, t.id, 10)), [true, true, true, true, false]);
  // La segunda exclusiva de A no corta la fila: pasa la de otra copia.
  const fila3 = [corre, turno(2, 'rapida', 'A'), turno(3, 'pesada', 'A'), turno(4, 'pesada', 'B'), turno(5, 'pesada', 'C')];
  assert.equal(fila.puedeEntrar(fila3.slice(1), 4, 10), true);
  assert.equal(fila.puedeEntrar(fila3.slice(1), 5, 10), false);
});

test('el back y el front de una copia solo se excluyen cuando una corrida puede usar los dos', t => {
  const main=entorno(t);
  const [back, front, otra] = ['ArquitecturaBaseMutitenant','ArquitecturaBaseMutitenantFront','otra'].map(ruta => {
    const dir=join(main,ruta);
    mkdirSync(dir);
    return fila.copiaDe(dir);
  });
  const raiz = fila.copiaDe(main);
  const puede = (enCurso, dondeCorre, tipo, donde) => fila.puedeEntrar([
    { id:1, tipo:enCurso, copia:dondeCorre, alta:0, desde:1, inicio:1 },
    { id:2, tipo, copia:donde, alta:0, desde:2, inicio:null }], 2, 10);
  assert.equal(puede('pesada', back, 'rapida', front), true);
  assert.equal(puede('pesada', back, 'rapida', back), false);
  assert.equal(puede('exclusiva', back, 'rapida', front), false);
  assert.equal(puede('exclusiva', raiz, 'rapida', front), false);
  assert.equal(puede('recorrido', front, 'pesada', back), false);
  assert.equal(puede('exclusiva', back, 'rapida', otra), true);
});

test('procesos independientes: dos cupos, orden de llegada, salida abrupta y limpieza', async t => {
  const main = entorno(t);
  const modulo = new URL('./fila.mjs', import.meta.url).href;
  const script = [
    'import {conTurno} from '+JSON.stringify(modulo)+';',
    'await conTurno(process.argv[1], "visual", async () => {',
    '  process.send("dentro");',
    '  await new Promise(r => process.once("message", r));',
    '  if (process.argv[2] === "abortar") process.exit(17);',
    '}, { cadaCuanto: 10, esperaMaxima: 8000 });',
  ].join('\n');
  function lanzar(modo) {
    const p=spawn(process.execPath,['--input-type=module','-e',script,main,modo],
      {stdio:['ignore','ignore','inherit','ipc'],windowsHide:true,timeout:12000});
    const fin=once(p,'exit');
    t.after(async () => { if (p.exitCode===null && !p.signalCode) p.kill(); await fin; });
    return {p, fin, listo:once(p,'message',{ signal:AbortSignal.timeout(9000) })};
  }
  const uno=lanzar('abortar');
  await uno.listo;
  const dos=lanzar('normal');
  await dos.listo;
  const tres=lanzar('normal');
  for(let i=0;i<200 && fila.estadoFila(main).length<3;i++) await pausa(15);
  const filas=fila.estadoFila(main);
  assert.deepEqual(filas.map(f=>!!f.inicio),[true,true,false]);
  uno.p.send('salir');
  assert.equal((await uno.fin)[0],17);
  await tres.listo;
  assert.deepEqual(fila.estadoFila(main).map(f=>f.pid),[dos.p.pid,tres.p.pid]);
  for(const hijo of [dos,tres]) {
    hijo.p.send('salir');
    assert.equal((await hijo.fin)[0],0);
  }
  assert.deepEqual(fila.estadoFila(main),[]);
});
