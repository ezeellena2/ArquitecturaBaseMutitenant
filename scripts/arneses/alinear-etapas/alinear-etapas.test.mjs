import assert from 'node:assert/strict';
import { readFile, readdir } from 'node:fs/promises';
import { dirname, join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import * as markdown from '../comun/markdown.mjs';
import * as decisiones from './detectores/decisiones.mjs';
import * as ia from './detectores/ia.mjs';
import * as enlaces from './detectores/enlaces.mjs';
import * as estados from './detectores/estados.mjs';
import * as orden from './detectores/orden.mjs';
import * as permisos from './detectores/permisos.mjs';
import * as secciones from './detectores/secciones.mjs';
import * as tableros from './detectores/tableros.mjs';
import * as backlog from './detectores/backlog.mjs';
import { esTablero, leerEtapas } from './etapas.mjs';
import { contrastar, detectar as detectarPrograma } from './detectores/programa.mjs';

const aqui = dirname(fileURLToPath(import.meta.url));
const HOJA = 'docs/plans/formularios/hoja-de-ruta.md';
const INDICE = 'docs/plans/README.md';
const PLAN = 'docs/plans/plan-de-desarrollo.md';

const hoja = [
  '## 2. Cómo encaja',
  '| Código | Etapa |',
  '| --- | --- |',
  '| `formrecords.create` | E14 |',
  '| `formrules.manage` | E21 |',
  '## 5. Decisiones de producto',
  '20. Algo. Deja de aplicar con la 35.',
  '26. Otra cosa. Reemplazada por la 61.',
  '35. Sin idioma.',
  '61. Avisos.',
  '## 6. Qué tomar',
  '## 7. Decisiones pendientes',
  'Ninguna.',
].join('\n');

/** Un repo en memoria: `archivos` es { ruta: texto }, y `lienzo`, los tableros que existen en el front. */
function contexto({ archivos = {}, lienzo = [], sinFront = false, cerradas = [] } = {}) {
  const todos = { [HOJA]: hoja, ...archivos };
  const rutas = Object.keys(todos);
  return {
    repo: 'back',
    etapasCerradas: cerradas,
    markdown,
    archivos: { archivos: rutas, existe: (rel) => rutas.includes(rel) },
    hermano: sinFront ? null : { existe: (rel) => lienzo.some((t) => rel === `docs/design/lienzo/${t}.dc.html`) },
    leer: async (rel) => todos[rel],
    crear: (campos) => ({ ...campos }),
  };
}

const spec = (numero, texto) => ({ [`docs/plans/formularios/${numero}-algo.md`]: texto });
const tipos = (hallazgos) => hallazgos.map((h) => h.tipo);

test('Pantallas MCP entra en leerEtapas con su spec y su anexo, sin incluir el plan ni las propuestas',async()=>{
  const dir='docs/plans/inteligencia-artificial/etapas/';
  const ruta=dir+'ia-pantallas-mcp/';
  const archivos={
    [ruta+'plan.md']:'**Spec:** [Principal](spec.md) · [Casos](spec-parte-casos.md)',
    [ruta+'spec.md']:'Contrato',
    [ruta+'spec-parte-casos.md']:'Casos',
    [dir+'ia-p5-mcp/spec.md']:'Propuesta',
  };
  const etapas=await leerEtapas(contexto({archivos}));
  assert.deepEqual(etapas.map(e=>[e.id,e.archivo]),[
    ['IA-PANTALLAS-MCP',ruta+'spec.md'],['IA-PANTALLAS-MCP',ruta+'spec-parte-casos.md'],
  ]);
});

test('Pantallas MCP queda registrada y la excepción de propuestas se limita a P0 a P7',async()=>{
  const dir='docs/plans/inteligencia-artificial/etapas/';
  const archivos=Object.fromEntries(['ia-pantallas-mcp','ia-p5-mcp','ia-nueva','ia-p8-otra'].map(c=>[dir+c+'/plan.md','Plan']));
  const faltan=(await detectarPrograma(contexto({archivos,sinFront:true}))).filter(h=>h.tipo==='plan-sin-etapa');
  assert.deepEqual(faltan.map(h=>h.archivo),[dir+'ia-nueva/plan.md',dir+'ia-p8-otra/plan.md']);
});

test('cada plan requiere su propia spec y la presencia de cada parte declarada',async()=>{
  const plan='docs/plans/2026-12-15-etapa-n1-bandeja.md';
  const principal='docs/plans/formularios/n1-bandeja.md';
  const etapas=[{id:'N1',plan:'n1-bandeja',spec:'n1-bandeja'}];
  const archivos={[principal]:'# N1',[plan]:'**Spec:** [otra](formularios/n10-fuentes-externas.md)'};
  assert.deepEqual(tipos(await contrastar(contexto({archivos}),etapas)),['spec-ajena']);
  archivos[plan]='**Spec:** [N1](formularios/n1-bandeja.md)';
  assert.deepEqual(await contrastar(contexto({archivos}),etapas),[]);
  const parte='docs/plans/formularios/n1-bandeja-parte-datos.md';
  archivos[plan]+=' [Datos](formularios/n1-bandeja-parte-datos.md)';
  assert.deepEqual(tipos(await contrastar(contexto({archivos}),etapas)),['falta-parte']);
  archivos[parte]='# Datos';
  assert.deepEqual(await contrastar(contexto({archivos}),etapas),[]);
  archivos[plan]='**Spec:** [N1](formularios/n1-bandeja.md)';
  assert.deepEqual(tipos(await contrastar(contexto({archivos}),etapas)),['parte-sin-declarar']);
  delete archivos[principal];
  assert.deepEqual(tipos(await contrastar(contexto({archivos}),etapas)),['falta-spec']);
  delete archivos[plan];
  assert.ok(tipos(await contrastar(contexto({archivos}),etapas)).includes('falta-plan'));
});

test('N7 exige la sección Pantallas en su propia spec aunque V7A y E7 estén completos', async () => {
  const ctx = contexto({ cerradas: [7], archivos: {
    'docs/plans/formularios/v7a-modernizacion-visual.md': '## Pantallas',
    'docs/plans/formularios/n7-whatsapp.md': '## Qué leer\n## Contrato\n## Datos\n## Pasos\n## Acciones del asistente\n## Qué verificar al arrancar\n## Cómo se cierra',
  } });
  assert.deepEqual((await leerEtapas(ctx)).map(e => e.id), ['N7']);
  const faltas = await secciones.detectar(ctx);
  assert.deepEqual(faltas.map(f => f.clave), ['N7']);
  assert.match(faltas[0].real, /Pantallas/);
});

test('H9 · Soporte se descubre como S1 con su spec, sus cuatro partes y las claves de los tableros', async () => {
  const dir = 'docs/plans/soporte';
  const raiz = join(aqui, '../../..', dir);
  const rutas = (await readdir(raiz)).filter(n => /^spec(?:-parte-.+)?\.md$/.test(n)).map(n => dir + '/' + n);
  const etapas = await leerEtapas({
    archivos: { archivos: rutas }, etapasCerradas: [],
    leer: ruta => readFile(join(aqui, '../../..', ruta), 'utf8'),
  });
  assert.deepEqual(etapas.filter(e => e.id === 'S1').map(e => e.archivo).sort(), [
    'spec-parte-casos.md', 'spec-parte-cierre.md', 'spec-parte-contratos-y-pruebas.md',
    'spec-parte-matriz-y-auditoria.md', 'spec.md',
  ].map(n => dir + '/' + n));
  for (const clave of ['SO-Ayuda', 'Plat-SO-Pedidos', 'V3F-Pedidos', 'M-LC3-Consulta'])
    assert.ok(esTablero(clave), clave);
});

test('el cierre de E12 no oculta N12 y los anexos de soporte solo completan su propia spec',async()=>{
  const ctx=contexto({cerradas:[12],archivos:{
    ...spec(12,''),
    'docs/plans/formularios/n12-operacion.md':'# N12',
    'docs/plans/formularios/soporte.md':'# Soporte',
    'docs/plans/formularios/soporte-parte-matriz-y-auditoria.md':'## Datos',
    'docs/plans/formularios/modulos-y-suscripciones.md':'# MS',
  }});
  assert.deepEqual((await leerEtapas(ctx)).map(e=>e.id).sort(),['MS-PEDIDO','N12','S1','S1']);
  const faltas=await secciones.detectar(ctx);
  assert.equal(faltas.length,3);
  assert.match(faltas.find(f=>f.clave==='N12').real,/Datos/);
  assert.doesNotMatch(faltas.find(f=>f.clave==='S1').real,/Datos/);
});
const completa = ['Qué leer', 'Pantallas', 'Contrato', 'Datos', 'Pasos', 'Acciones del asistente', 'Qué verificar al arrancar', 'Cómo se cierra'].map((s) => `## ${s}`).join('\n');

test('secciones: una sola fila por etapa, con lo que le falta en el orden del formato', async () => {
  const hallazgos = await secciones.detectar(contexto({ archivos: spec(15, '# E15\n## Pantallas\n## Cómo se cierra') }));
  assert.equal(hallazgos.length, 1);
  assert.equal(hallazgos[0].tipo, 'faltan-secciones');
  assert.match(hallazgos[0].real, /E15: faltan Qué leer, Contrato, Datos, Pasos, Acciones del asistente y Qué verificar al arrancar/);
});

test('secciones: una etapa con el formato completo no da nada', async () => {
  assert.deepEqual(await secciones.detectar(contexto({ archivos: spec(15, completa) })), []);
});

test('secciones: acepta los títulos numerados de las specs detalladas', async () => {
  const vieja = ['## 3. Modelo de datos', '## 5. Contrato borrador', '## 9. Archivos', '## 10. Pantallas (tableros)', '## 12. Puntos de contacto', '## 15. Cómo se cierra'].join('\n');
  const [hallazgo] = await secciones.detectar(contexto({ archivos: spec(14, vieja) }));
  assert.match(hallazgo.real, /E14: faltan Qué leer y Acciones del asistente$/);
});

test('secciones: una spec partida cuenta las secciones de todas sus partes, en una sola fila', async () => {
  const principal = '# E14\n## Qué leer\n## 9. Pantallas\n## 12. Puntos de contacto\n## 15. Cómo se cierra';
  const parte = '# E14, parte\n## 3. Modelo de datos\n## 5. Contrato borrador';
  const archivos = { ...spec(14, principal), 'docs/plans/formularios/14-parte-datos-y-contrato.md': parte };
  const [hallazgo, ...resto] = await secciones.detectar(contexto({ archivos }));
  assert.match(hallazgo.real, /^E14: faltan Pasos y Acciones del asistente$/);
  assert.equal(hallazgo.archivo, 'docs/plans/formularios/14-algo.md');
  assert.deepEqual(resto, []);
  const completa14 = { ...archivos, 'docs/plans/formularios/14-parte-archivos.md': '# E14, parte\n## 8. Archivos\n## 17. Acciones del asistente' };
  assert.deepEqual(await secciones.detectar(contexto({ archivos: completa14 })), []);
});

test('orden: una parte de la spec se controla como la spec', async () => {
  const archivos = { 'docs/plans/formularios/14-parte-flujos.md': '# E14, parte\n## 6. Flujos\nEsto lo usa la E15.' };
  const [hallazgo] = await orden.detectar(contexto({ archivos }));
  assert.equal(hallazgo.tipo, 'nombra-etapa-posterior');
  assert.equal(hallazgo.archivo, 'docs/plans/formularios/14-parte-flujos.md');
});

test('secciones: cada etapa dice qué acciones del asistente declara, o por qué ninguna (268)', async () => {
  const sinAcciones = completa.replace('## Acciones del asistente\n', '');
  const [hallazgo] = await secciones.detectar(contexto({ archivos: spec(16, sinAcciones) }));
  assert.match(hallazgo.real, /^E16: falta Acciones del asistente$/);
});

test('secciones: no mira las etapas cerradas, los textos para Diseño ni el índice', async () => {
  const archivos = { ...spec(12, '# nada'), 'docs/plans/formularios/13-texto-diseno.md': '# nada', [INDICE]: '# nada' };
  assert.deepEqual(await secciones.detectar(contexto({ archivos, cerradas: [12] })), []);
});

const indice = (...filas) => ({ [INDICE]: ['| Etapa | Spec | Tableros |', '| --- | --- | --- |', ...filas].join('\n') });

test('tableros: detecta la fuente ausente en su colección aunque otra tenga el mismo nombre', async () => {
  for (const id of ['V3F-Pedidos', 'MS-Modulos', 'NA-Revision', 'M-LC3-Consulta', 'IA-Datos', 'T22R-Conexion']) {
    const dir = 'docs/design/estudio/Area/';
    const archivo = id + '.dc.html';
    const ctx = contexto({ archivos: indice('| S1 · Alta | spec | Aprobados: `' + id + '`. |') });
    const leer = async () => JSON.stringify({ boards: { [archivo]: {} } });
    ctx.hermano.archivos = [dir + 'canvas.json', 'docs/design/estudio/Otra/' + archivo];
    ctx.hermano.existe = ruta => ctx.hermano.archivos.includes(ruta);
    const hallazgos = await tableros.detectar(ctx, leer);
    assert.ok(hallazgos.some(h => h.real.includes(dir + archivo)));
    ctx.hermano.archivos.push(dir + archivo);
    assert.deepEqual(await tableros.detectar(ctx, leer), []);
  }
});

test('tableros: exige manifiesto válido y controla una referencia moderna del índice sin fuente', async () => {
  const ctx = contexto({ archivos: indice('| MS-PEDIDO · Base | spec | Aprobados: `LC2-MS-Modulos`. |') });
  ctx.hermano.archivos = ['docs/design/estudio/MS-Modulos/canvas.json'];
  for (const json of ['{', '{}', '{"boards":[]}']) {
    const salida = await tableros.detectar(ctx, async () => json);
    assert.deepEqual(tipos(salida).sort(), ['manifiesto-invalido', 'tablero-no-existe']);
  }
});

test('tableros: lo aprobado, a revisar o a redibujar tiene que estar en el lienzo', async () => {
  const fila = '| E12 · Algo | [x](x.md) | Aprobados: `FRM-Uno`. A revisar: `FRM-Dos`. Se redibujan: `FRM-Tres`. |';
  const hallazgos = await tableros.detectar(contexto({ archivos: indice(fila), lienzo: ['FRM-Uno', 'FRM-Tres'] }));
  assert.deepEqual(tipos(hallazgos), ['tablero-no-existe']);
  assert.match(hallazgos[0].real, /FRM-Dos/);
});

test('tableros: lo que figura por dibujar y ya existe es un estado viejo', async () => {
  const archivos = { ...indice('| E17 · Algo | [x](x.md) | Por dibujar: `FRM-Copiar`. |'), 'docs/plans/formularios/17-texto-diseno.md': 'x' };
  const hallazgos = await tableros.detectar(contexto({ archivos, lienzo: ['FRM-Copiar'] }));
  assert.deepEqual(tipos(hallazgos), ['tablero-ya-existe']);
});

test('tableros: un código de ArquitecturaBase por dibujar todavía no tiene nombre de tablero', async () => {
  const archivos = { ...indice('| E16 · Algo | [x](x.md) | Por dibujar: `CE4-A` y `DOC7-A`. |'), 'docs/plans/formularios/16-texto-diseno.md': 'x' };
  const hallazgos = await tableros.detectar(contexto({ archivos }));
  assert.deepEqual(tipos(hallazgos), ['tablero-sin-nombre']);
  assert.match(hallazgos[0].real, /CE4-A y DOC7-A/);
});

test('tableros: una etapa con algo por dibujar necesita su texto para Diseño', async () => {
  const hallazgos = await tableros.detectar(contexto({ archivos: indice('| E19 · Algo | [x](x.md) | Por dibujar: `FRM-Nuevo`. |') }));
  assert.deepEqual(tipos(hallazgos), ['falta-texto-diseno']);
});

test('tableros: una fila sin etiquetas no se puede controlar', async () => {
  const hallazgos = await tableros.detectar(contexto({ archivos: indice('| E12 · Algo | [x](x.md) | Están casi todos |') }));
  assert.deepEqual(tipos(hallazgos), ['fila-sin-etiqueta']);
});

test('tableros: sin el repo del front no opina sobre lo que existe', async () => {
  const fila = '| E12 · Algo | [x](x.md) | Aprobados: `FRM-Uno`. |';
  assert.deepEqual(await tableros.detectar(contexto({ archivos: indice(fila), sinFront: true })), []);
});

test('tableros: una etapa cerrada no se mira', async () => {
  const fila = '| E12 · Algo | [x](x.md) | Aprobados: `FRM-Uno`. |';
  assert.deepEqual(await tableros.detectar(contexto({ archivos: indice(fila), cerradas: [12] })), []);
});

test('permisos: uno que no está en la tabla de la hoja de ruta', async () => {
  const hallazgos = await permisos.detectar(contexto({ archivos: spec(15, 'Pide `formrecords.delete`.') }));
  assert.deepEqual(tipos(hallazgos), ['permiso-desconocido']);
});

test('permisos: uno que nace en una etapa posterior', async () => {
  const hallazgos = await permisos.detectar(contexto({ archivos: spec(15, 'Pide `formrules.manage`.') }));
  assert.deepEqual(tipos(hallazgos), ['permiso-antes-de-su-etapa']);
  assert.match(hallazgos[0].real, /nace en la E21/);
});

test('permisos: nombrarlo en «Fuera de esta etapa» no cuenta', async () => {
  const texto = 'Pide `formrecords.create`.\n## Fuera de esta etapa\n- `formrules.manage`, de la E21.';
  assert.deepEqual(await permisos.detectar(contexto({ archivos: spec(15, texto) })), []);
});

test('decisiones: cita una que no existe', async () => {
  const hallazgos = await decisiones.detectar(contexto({ archivos: spec(15, 'Va así (99).') }));
  assert.deepEqual(tipos(hallazgos), ['decision-inexistente']);
});

test('decisiones: cita una reemplazada, salvo que la línea diga que la reemplaza', async () => {
  const hallazgos = await decisiones.detectar(contexto({ archivos: spec(15, 'Va así (26).\nEs nueva, que reemplaza la anterior (61 y 26).') }));
  assert.deepEqual(tipos(hallazgos), ['decision-reemplazada']);
  assert.equal(hallazgos[0].linea, 1);
});

test('decisiones: los números que no son decisiones no cuentan', async () => {
  const texto = 'Tope de opciones (200).\nHasta (30 y 300) caracteres.\nPasos: (1) uno, (2) dos y (3) tres, con (9) al final.';
  assert.deepEqual(await decisiones.detectar(contexto({ archivos: spec(15, texto) })), []);
});

test('decisiones: la §7 de la hoja de ruta tiene que estar vacía', async () => {
  const pendiente = hoja.replace('Ninguna.', '- **P1 · Algo.**');
  const hallazgos = await decisiones.detectar(contexto({ archivos: { [HOJA]: pendiente } }));
  assert.deepEqual(tipos(hallazgos), ['decisiones-pendientes']);
});

test('enlaces: uno roto y un ancla rota, en una spec', async () => {
  const archivos = {
    ...spec(15, '[roto](no-existe.md) y [ancla](destino.md#nada) y [bien](destino.md#si)'),
    'docs/plans/formularios/destino.md': '## Si',
  };
  assert.deepEqual(tipos(await enlaces.detectar(contexto({ archivos }))), ['enlace-roto', 'ancla-rota']);
});

test('enlaces: lo que sale del repo no se mira, y un ancla del mismo archivo sí', async () => {
  const hallazgos = await enlaces.detectar(contexto({ archivos: spec(15, '[afuera](../../../../Otro/x.md) y [acá](#nada)\n## Algo') }));
  assert.deepEqual(tipos(hallazgos), ['ancla-rota']);
});

test('orden: una etapa nombra una posterior en su cuerpo', async () => {
  const hallazgos = await orden.detectar(contexto({ archivos: spec(14, '## Pantallas\nUsa lo de la E21.') }));
  assert.deepEqual(tipos(hallazgos), ['nombra-etapa-posterior']);
  assert.match(hallazgos[0].real, /E14 nombra la E21/);
});

test('orden: las etapas anteriores y las secciones que miran adelante no cuentan', async () => {
  const texto = [
    '**Estado:** va después de la E20.',
    '## Alcance', 'Usa lo de la E12.',
    '**No entra:**', '- reglas (E21);',
    '**Entra:**', '- preguntas;',
    '## Fuera de esta etapa', '- Corregir (E21).',
    '## Requisitos previos', 'La E22.',
    '## Qué verificar al arrancar', 'Lo que deje la E23.',
  ].join('\n');
  assert.deepEqual(await orden.detectar(contexto({ archivos: spec(14, texto) })), []);
});

test('estados: el plan de desarrollo y el índice dicen cosas distintas', async () => {
  const archivos = {
    ...indice('| E15 · Algo | [x](x.md) | A revisar: `FRM-Uno`. |', '| E16 · Algo | [x](x.md) | Por dibujar: `FRM-Dos`. |', '| E17 · Algo | [x](x.md) | Aprobados: `FRM-Tres`. |'),
    [PLAN]: ['| Etapa | Estado |', '|---|---|', '| 15 · Algo | Pendiente; tableros por dibujar |', '| 16 · Algo | Pendiente; tableros aprobados |'].join('\n'),
  };
  const hallazgos = await estados.detectar(contexto({ archivos }));
  assert.deepEqual(tipos(hallazgos), ['estado-distinto', 'estado-distinto', 'falta-en-el-plan']);
});

test('estados: si dicen lo mismo no da nada', async () => {
  const archivos = {
    ...indice('| E16 · Algo | [x](x.md) | Por dibujar: `FRM-Dos`. |'),
    [PLAN]: '| 16 · Algo | Pendiente; tableros por dibujar |',
  };
  assert.deepEqual(await estados.detectar(contexto({ archivos })), []);
});

test('el manifiesto nombra exactamente los detectores de la carpeta y no toca nada', async () => {
  const manifiesto = JSON.parse(await readFile(join(aqui, 'arnes.json'), 'utf8'));
  const archivos = (await readdir(join(aqui, 'detectores'))).map((a) => a.replace('.mjs', '')).sort();
  assert.deepEqual([...manifiesto.detectores].sort(), archivos);
  assert.deepEqual(manifiesto.permisos.nuncaToca, ['**/*']);
});

const BACKLOG = 'docs/backlog.md';
const pendiente = [
  '# Backlog',
  '## Lo de allá: para la segunda parte de la base',
  '',
  '- Algo.',
  '## Lo de acá: para programar',
  '',
  'Va con la segunda parte de la base, a más tardar antes de la E14.',
  '',
  '- Otra cosa.',
  '## Para después',
  '',
  '- Nada, antes de la E14 tampoco.',
].join('\n');

test('backlog: lo que va antes de una etapa pendiente y ningún plan toma es un hallazgo', async () => {
  const hallazgos = await backlog.detectar(contexto({ archivos: { [BACKLOG]: pendiente } }));
  assert.deepEqual(tipos(hallazgos), ['backlog-sin-plan', 'backlog-sin-plan']);
  assert.match(hallazgos[0].real, /«Lo de allá: para la segunda parte de la base» va en la segunda parte de la base/);
  assert.equal(hallazgos[1].linea, 5);
});

test('backlog: la toma un plan de etapa que la enlaza o una spec que la nombra', async () => {
  const archivos = {
    [BACKLOG]: pendiente,
    'docs/plans/2026-11-19-etapa-base.md': 'Fuente: [backlog](../backlog.md#lo-de-allá-para-la-segunda-parte-de-la-base).',
    'docs/plans/formularios/base-algo.md': 'Toma «Lo de acá: para programar» de docs/backlog.md.',
  };
  assert.deepEqual(await backlog.detectar(contexto({ archivos })), []);
});

test('backlog: la hoja de ruta y el plan de desarrollo no la toman', async () => {
  const archivos = { [BACKLOG]: pendiente, [PLAN]: '«Lo de allá: para la segunda parte de la base»', [HOJA]: `${hoja}\n«Lo de acá: para programar»` };
  assert.equal((await backlog.detectar(contexto({ archivos }))).length, 2);
});

test('backlog: lo que va antes de una etapa cerrada ya no se controla', async () => {
  const archivos = { [BACKLOG]: '## Lo de acá\n\nVa antes de la E14.\n\n- Algo.' };
  assert.deepEqual(await backlog.detectar(contexto({ archivos, cerradas: [14] })), []);
  assert.equal((await backlog.detectar(contexto({ archivos }))).length, 1);
});

const maestro = 'docs/plans/inteligencia-artificial/plan-maestro.md';
const planIA = 'docs/plans/inteligencia-artificial/etapas/ia-p1-demo/plan.md';
const specIA = 'docs/plans/inteligencia-artificial/etapas/ia-p1-demo/spec.md';
function propuesta() {
  return {
    [maestro]: '| [P1 · Demo](etapas/ia-p1-demo/plan.md) | [Spec P1](etapas/ia-p1-demo/spec.md) | Base | A1 | Demo |\n| prueba | P1 | 1 | 2 | Demo |',
    [planIA]: '**Spec:** [Demo](spec.md)\n## Tareas\n| Leer | Equipo | Prueba | Pendiente |',
    [specIA]: '## Acciones del asistente ✓\n| Operación y ruta | Acceso | Acción | Reporte | MCP | Prueba y tarea |\n| Lectura | Actor | Voz | Datos | Denegar | Leer · acceso ajeno |'
  };
}

test('propuestas de IA: la matriz exige una tarea del mismo plan y una prueba', async () => {
  const archivos = propuesta();
  archivos[specIA] = archivos[specIA].replace('Leer · acceso ajeno','Otra · acceso ajeno');
  const avisos = await ia.detectar(contexto({archivos,sinFront:true}));
  assert(avisos.some(h=>h.tipo==='ia-tarea' && h.archivo===specIA));
  assert(!avisos.some(h=>h.tipo==='ia-tablero'));
  archivos[specIA] = archivos[specIA].replace('Otra · acceso ajeno','Leer · ');
  assert((await ia.detectar(contexto({archivos}))).some(h=>h.tipo==='ia-tarea'));
});

test('propuestas de IA: detecta plan omitido, spec ausente, anexo sin declarar y enlace roto', async () => {
  const archivos = propuesta();
  archivos[specIA.replace('.md','-parte-reglas.md')] = '[origen](sin-origen.md)';
  const tipos = async () => (await ia.detectar(contexto({archivos,sinFront:true}))).map(h=>h.tipo);
  assert((await tipos()).includes('parte-sin-declarar'));
  assert((await tipos()).includes('enlace-roto'));
  delete archivos[specIA];
  assert((await tipos()).includes('falta-spec'));
  delete archivos[planIA];
  assert((await tipos()).includes('falta-plan'));
});

test('propuestas de IA: distingue tablero móvil, guía y estado sin mezclar FRM ni WA', async () => {
  const ctx = contexto({archivos:propuesta()});
  ctx.hermano.existe = ruta => !ruta.endsWith('/M-IA-Demo.dc.html');
  const leer = async ruta => ruta.endsWith('.json')
    ? JSON.stringify({ pasos:[{tablero:'IA-Demo',tweaks:{estado:'Viejo'}}] })
    : 'data-props=\'{"estado":{"options":["Actual"]}}\'';
  const avisos = await ia.detectar(ctx, leer);
  assert(avisos.some(h=>h.tipo==='ia-tablero' && h.real.includes('M-IA-Demo')));
  assert(avisos.some(h=>h.tipo==='ia-guia'));
  assert(avisos.some(h=>h.tipo==='ia-estado'));
  assert(!avisos.some(h=>h.tipo==='ia-tarea'));
  assert.deepEqual(await ia.detectar(contexto({archivos:{[PLAN]:'FRM-A y WA-B'}})),[]);
});

test('propuestas de IA: acepta el programa completo y señala una familia omitida aunque se borre la fila', async () => {
  const archivos = propuesta();
  for (let i=0;i<8;i++) {
    if (i===1) continue;
    const ajustar = texto=>texto.replaceAll('p1','p'+i).replaceAll('P1','P'+i);
    archivos[maestro]+='\n'+ajustar(archivos[maestro].split('\n')[0]);
    archivos[ajustar(planIA)] = ajustar(archivos[planIA]);
    archivos[ajustar(specIA)] = archivos[specIA];
  }
  for (const documento of Object.keys(archivos).filter(a=>a.endsWith('/spec.md')))
    archivos[documento]+='\n## Qué leer\n## Pantallas\n## Contrato\n## Datos\n## Pasos\n## Qué verificar\n## Cómo se cierra';
  const ctx = contexto({archivos});
  ctx.hermano = {existe:()=>true,archivos:['docs/design/recorridos/ia-prueba-telefono.json']};
  const leer = async ruta => ruta.endsWith('.json')
    ? JSON.stringify({pasos:[{tablero:(ruta.endsWith('telefono.json')?'M-':'')+'IA-Demo',tweaks:{estado:'Actual'}}]})
    : 'data-props=\'{"estado":{"options":["Actual"]}}\'';
  assert.deepEqual(await ia.detectar(ctx,leer),[]);
  ctx.hermano.archivos.push('docs/design/recorridos/ia-otra-escritorio.json');
  assert((await ia.detectar(ctx,leer)).some(h=>h.tipo==='ia-inventario'));
});

test('N1 exige contrato y pantallas propios aunque estén presentes en un insumo', async () => {
  const ctx = contexto({ cerradas: [7], archivos: {
    'docs/plans/modernizacion-visual/etapas/v7a-modernizacion-visual/spec.md': '## Pantallas\n## Contrato',
    'docs/plans/notificaciones/etapas/n01-bandeja/spec.md': '## Qué leer\n## Datos\n## Pasos\n## Acciones del asistente\n## Qué verificar al arrancar\n## Cómo se cierra',
  } });
  assert.deepEqual((await leerEtapas(ctx)).map(e => e.id), ['N1']);
  const faltas = await secciones.detectar(ctx);
  assert.deepEqual(faltas.map(f => f.clave), ['N1']);
  assert.match(faltas[0].real, /Pantallas.*Contrato/);
});
