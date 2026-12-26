// Que cada plan tenga una sola clave, declare su especificación y se encuentre desde el índice de su área.
import { carpeta as carpetaDe } from '../comun/planes.mjs';
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { programa, porPlan, porSpec, declaraciones, comprobarPlan } from './programa.mjs';
import { leerSpec, claveDelPlan } from '../conformidad/etapa.mjs';
import { cruce } from './reservas.mjs';
import { resolve } from 'node:path';

const carpeta = 'docs/plans/notificaciones/etapas/n01-bandeja';
const plan = carpeta + '/plan.md';

test('los trece pares del Centro conservan sus claves, desde N0 hasta N12', () => {
  const nombres = ['cimientos','bandeja','escalamientos','correo','politicas','plataforma','clientes',
    'whatsapp','secuencias','asistente-mcp','fuentes-externas','canales','operacion'];
  for (const [i, nombre] of nombres.entries()) {
    const base = 'docs/plans/notificaciones/etapas/n' + String(i).padStart(2, '0') + '-' + nombre;
    const fase = porPlan(base + '/plan.md');
    assert.equal(fase?.id, 'N' + i);
    assert.equal(porSpec(base + '/spec.md')?.id, fase.id);
    assert.equal(claveDelPlan(base + '/plan.md'), fase.plan);
    assert.ok(declaraciones(readFileSync(base + '/plan.md','utf8'), fase.spec, base + '/plan.md').propias);
  }
});

test('un plan ajeno o una spec de otra carpeta no habilitan N1', () => {
  assert.throws(() => comprobarPlan(plan), /N1 espera N0$/);
  assert.equal(porPlan(plan.replace('notificaciones','soporte')), undefined);
  assert.equal(porSpec(carpeta+'/spec-parte-datos.md')?.id, 'N1');
  assert.equal(declaraciones('**Spec:** [Otra](../n00-cimientos/spec.md)', 'n1-bandeja', plan).propias, false);
});

test('conformidad lee la pareja real y conserva la clave de los commits', async () => {
  const spec = await leerSpec(process.cwd(), resolve(plan), 'n1-bandeja');
  assert.deepEqual(spec.archivos, [plan, carpeta+'/spec.md']);
});

test('reservas de documentos de distintas etapas no se cruzan solo por el nombre', () => {
  const tarea = ruta => ({ key:'KAN-1', rutas:[ruta], archivos:[], bloqueos:[] });
  for (const nombre of ['plan.md','spec.md','README.md','spec-parte-datos.md']) {
    const n1 = tarea('back/'+carpeta+'/'+nombre);
    const n0 = {...tarea('back/docs/plans/notificaciones/etapas/n00-cimientos/'+nombre),key:'KAN-2'};
    assert.equal(cruce(n1,n0), undefined);
    assert.ok(cruce(n1, tarea(n1.rutas[0].toUpperCase().replaceAll('/','\\'))));
    assert.ok(cruce(n1, {...n0,bloqueos:['KAN-1']}));
  }
  assert.ok(cruce(tarea('back/src/A/User.cs'), tarea('back/src/B/User.cs')));
});

test('cada área y sus documentos se encuentran desde el índice general', () => {
  const indice = readFileSync('docs/plans/README.md','utf8');
  const raiz = readdirSync('docs/plans',{withFileTypes:true});
  assert.deepEqual(raiz.filter(f=>f.isFile()).map(f=>f.name).sort(), ['README.md','plan-de-desarrollo.md','plantilla.md']);
  for (const {name} of raiz.filter(f=>f.isDirectory())) {
    const ruta = 'docs/plans/'+name;
    assert.ok(indice.includes(']('+name+'/README.md)'),ruta);
    const area = readFileSync(ruta+'/README.md','utf8');
    for (const archivo of readdirSync(ruta,{recursive:true}).map(a=>a.replaceAll('\\','/'))) {
      if (archivo.endsWith('.md') && archivo!=='README.md') assert.ok(area.includes(']('+archivo+')'),ruta+'/'+archivo);
    }
  }
});

test('la clave no depende del separador ni del nombre genérico del archivo', () => {
  for (const fase of programa.filter(f=>f.plan)) {
    const ruta = carpetaDe(fase.plan)+'/plan.md';
    assert.equal(porPlan(ruta)?.id, fase.id, ruta);
    assert.equal(claveDelPlan(ruta.replaceAll('/','\\')),fase.plan);
  }
  const t22 = 'docs/plans/traspasos/22/spec.md';
  assert.equal(porSpec(t22)?.id, 'T22');
  const jp = 'docs/plans/trabajos-de-fondo/10-tareas-de-plataforma/plan.md';
  assert.ok(declaraciones(readFileSync(jp,'utf8'),'10-tareas-de-plataforma',jp).propias);
});

test('una revisión junto a la spec no sustituye ni invalida la declaración', () => {
  const ruta = 'docs/plans/soporte/plan.md';
  const texto = readFileSync(ruta,'utf8');
  assert.ok(declaraciones(texto,'soporte',ruta).propias);
  assert.ok(!declaraciones(texto.replace('(spec.md)','(revision.md)'),'soporte',ruta).propias);
  assert.ok(!declaraciones(texto, 'n1-bandeja',ruta).propias);
});
