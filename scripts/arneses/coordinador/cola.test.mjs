import assert from 'node:assert/strict';
import { test } from 'node:test';
import { incidencia, pr } from './fixtures/corte.mjs';
import { preparar, ordenar, claves } from './cola.mjs';
import { consultar } from './fuentes.mjs';
import { informe } from './detectores/cola.mjs';
import { planificar } from './reservas.mjs';

test('la comparación de una devolución usa el alcance revisado y muestra el cruce con la reserva activa',()=>{
  const datos=preparar([incidencia(773),incidencia(852)],[]);
  const activa={key:'KAN-852',rutas:['back/tests/Support/Data.cs']};
  const reservas=new Map([[activa.key,{reserva:activa}]]);
  const informe=ruta=>planificar(ordenar(datos),[],reservas,datos.fecha,[],[{key:'KAN-773',rutas:[ruta],vuelta:1}]);
  assert.match(informe('back/src/Forms/Excel.cs'),/preparar KAN-773 --devolucion=1 · sin cruce de rutas/);
  assert.match(informe('back/tests/Support/Data.cs'),/KAN-773.*Reserva local KAN-852.*Data.cs/);
});

test('un fallo ayuda a desempatar sin saltar una prioridad o un bloqueo', () => {
  const items = [incidencia(395), incidencia(773), incidencia(774), incidencia(758)];
  items[2].fields.priority.name = 'Medium';
  items[3].fields.issuelinks = [{ type:{name:'Blocks'}, inwardIssue:{key:'KAN-12'} }];
  const r = ordenar(preparar(items, []), { fallos:['KAN-773','KAN-773','KAN-774','KAN-758'] });
  assert.deepEqual(r.listos.map(t => t.key), ['KAN-773','KAN-395','KAN-774']);
  assert.equal(r.listos[0].fallos, 2);
});

test('un corte viejo no sugiere trabajo y el informe mantiene una sola fila por ticket', () => {
  const a = incidencia(123);
  a.fields.summary = 'Cobros | dos filas\n[enlace](url)';
  const data = preparar([a, incidencia(124,'10002')], [pr('KAN-124')]);
  data.fecha = '2020-01-01T00:00:00Z';
  const r = ordenar(data);
  assert.equal(r.listos.length, 0);
  const md = informe(r, data.fecha, ['back 000','front 111']);
  assert.match(md, /Actualizá el corte/);
  assert.equal(md.split('\n').filter(s => s.startsWith('| [KAN-')).length, 2);
  assert.ok(!md.includes('[enlace](url)'));
});

test('una página incompleta de GitHub no reemplaza el corte', async () => {
  const env = { JIRA_EMAIL:'test@acme.example',JIRA_TOKEN:'falso',GITHUB_TOKEN:'simulado' };
  await assert.rejects(consultar(env, async url => {
    if (url.hostname !== 'api.github.com') return Response.json({issues:[incidencia(12)], isLast:true});
    if (url.searchParams.get('page') === '2') return new Response(null, {status:503});
    return Response.json(Array.from({length:100}, (_,i) => ({number:i+1,title:'A'})));
  }), /503/);
});

test('lee listas y rangos explícitos sin tomar la dependencia de la descripción', () => {
  assert.deepEqual(claves('KAN-713 a KAN-715, 720 y 724'), ['KAN-713','KAN-714','KAN-715','KAN-720','KAN-724']);
  assert.deepEqual(claves('(KAN-699, 701) y KAN-14'), ['KAN-699','KAN-701','KAN-14']);
  assert.deepEqual(claves('KAN-685, 681, 687'), ['KAN-685','KAN-681','KAN-687']);
  assert.deepEqual(claves('KAN-11 a 13'), ['KAN-11','KAN-12','KAN-13']);
  assert.deepEqual(claves('kan-11 a 13 y kan-15'), ['KAN-11','KAN-12','KAN-13','KAN-15']);
  assert.deepEqual(claves('KAN-353..355 y KAN-11–13'), ['KAN-353','KAN-354','KAN-355','KAN-11','KAN-12','KAN-13']);
  assert.deepEqual(claves('KAN-11-KAN-13'), ['KAN-11','KAN-12','KAN-13']);
  assert.deepEqual(claves('KAN-1111 y KAN-1111'), ['KAN-1111']);
  assert.equal(claves('KAN-1 a 501').length, 501);
  assert.throws(() => claves('KAN-1 a 502'), /Rango de KAN inválido/);
  assert.throws(() => claves('KAN-1 a 999999'), /Rango de KAN inválido/);
  assert.throws(() => claves('KAN-15 a 12'), /Rango de KAN inválido/);
  assert.throws(() => claves('KAN-15..12'), /Rango de KAN inválido/);
  assert.throws(() => claves('KAN-15–12'), /Rango de KAN inválido/);
  assert.throws(() => claves('KAN-15-KAN-12'), /Rango de KAN inválido/);
});

test('ignora sufijos numéricos de ramas sin fallar ni inventar claves', () => {
  assert.deepEqual(claves('Merge pull request #38 from ezeellena2/kan-685-413-legales'), ['KAN-685']);
  assert.deepEqual(claves('Merge pull request #39 from ezeellena2/kan-685-700-legales'), ['KAN-685']);
  assert.deepEqual(claves('ezeellena2/kan-685-700'), ['KAN-685']);
});

test('ordena el historial con ramas con sufijos numéricos sin descartar menciones reales', () => {
  const items = [incidencia(413), incidencia(685), incidencia(686)];
  const res = ordenar(preparar(items, []), {
    historial: [
      'front/4139aa95bc Merge pull request #38 from ezeellena2/kan-685-413-legales',
      'back/e94bf55401 Tope de tamaño por ruta (KAN-685)',
      'front/1111111111 Merge pull request #39 from ezeellena2/kan-685-687-legales',
    ],
  });
  assert.equal(res.todos.find(x => x.key === 'KAN-685').commit, 'front/4139aa95bc');
  assert.equal(res.todos.find(x => x.key === 'KAN-413').commit, undefined);
  assert.equal(res.todos.find(x => x.key === 'KAN-686').commit, undefined);
  assert.deepEqual(res.listos.map(x => x.key), ['KAN-413', 'KAN-686']);
});

test('excluye trabajo tomado, PR abierto, decisión, épico, bloqueo entrante y estado desconocido', () => {
  const items = [incidencia(10), incidencia(11,'3'), incidencia(12,'10002'), incidencia(13),
    incidencia(14), incidencia(15), incidencia(16,'99'), incidencia(17)];
  items[3].fields.parent = { key: 'KAN-11' };
  items[4].fields.issuetype = { hierarchyLevel: 1 };
  items[5].fields.issuelinks = [{ type:{name:'Blocks'}, inwardIssue: {key:'KAN-11'} }];
  items[0].fields.issuelinks = [{ type:{name:'Blocks'}, outwardIssue: {key:'KAN-15'} },
    { type:{name:'Blocks'}, inwardIssue:{key:'KAN-9',fields:{status:{statusCategory:{key:'done'}}}} }];
  const data = preparar(items, [pr('KAN-17'),pr('KAN-17','front')]);
  const res = ordenar(data);
  assert.deepEqual(res.listos.map(x=>x.key), ['KAN-10']);
  assert.deepEqual(res.revisar.map(x=>x.key), ['KAN-12']);
  assert.equal(res.todos.length, 7);
  assert.equal(res.todos.find(x=>x.key==='KAN-17').prs.length, 2);
  assert.ok(!JSON.stringify(data).includes('Ejemplo privado'));
});

test('advierte coincidencias de rutas y commits sin equipararlas con un cierre', () => {
  const items = [incidencia(773,'10000',['src/Reader.cs']), incidencia(774,'10000',['Reader.cs']),
    incidencia(775,'10000',['Writer.cs']), incidencia(776), incidencia(777,'3',['Writer.cs'])];
  const res = ordenar(preparar(items, []), { cambios:['src/Reader.cs'], historial:['abc KAN-776'] });
  assert.deepEqual(res.listos, []);
  assert.ok(res.todos.find(x=>x.key==='KAN-773').vecinos.includes('KAN-774'));
  assert.ok(res.todos.find(x=>x.key==='KAN-775').ocupados.includes('KAN-777'));
});

test('rechaza cortes incompletos o duplicados y campos ausentes', () => {
  assert.throws(() => preparar([incidencia(1),incidencia(1)], []));
  assert.throws(() => preparar([{}], []));
  assert.throws(() => preparar([incidencia(1)], [pr('KAN-1','ajeno')]));
  assert.throws(() => ordenar({ tickets: [] }));
});

test('recorre páginas y ambos repos sin escribir ni reenviar credenciales', async () => {
  const env = { JIRA_EMAIL:'test@acme.example',JIRA_TOKEN:'falso',GITHUB_TOKEN:'simulado' };
  const peticiones = [];
  const fetch = async (url, opts) => {
    assert.equal(opts.method, 'GET');
    assert.equal(opts.redirect, 'error');
    peticiones.push(url.toString());
    if (url.hostname === 'api.github.com') {
      assert.equal(opts.headers.Authorization,'Bearer simulado');
      return Response.json([]);
    }
    assert.match(opts.headers.Authorization,/^Basic /);
    return Response.json(url.searchParams.has('nextPageToken')
      ? {issues:[incidencia(2)], isLast:true} : {issues:[incidencia(1)],nextPageToken:'sigue'});
  };
  const data = await consultar(env, fetch);
  assert.equal(data.tickets.length,2);
  assert.equal(peticiones.length,4);
  await assert.rejects(consultar(env, async () => Response.json({issues:[],isLast:false})));
});
