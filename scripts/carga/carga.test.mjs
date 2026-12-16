// Lógica pura de la prueba de carga manual (E18, KAN-728): argumentos, la orden y la respuesta del preparador, los
// escenarios y el informe. La corrida con k6 es manual (README.md).
import assert from 'node:assert/strict';
import { createHmac, randomBytes } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { prefijoTemporal } from './lib/entorno.mjs';
import {
  apiLocal, codigoDeRetorno, cuerpoWebhook, elegir, escenarioDeTasa, formulario, metas, perfiles, rutaAutorizar, telefono,
  textoCorto, uuidV4,
} from './escenarios/logica.js';
import { codigoDeSalida, informe, maximos, primeraSaturacion, queSeSaturo, resumirK6, seccion } from './lib/informe.mjs';
import {
  argumentosK6, escenarios, leerArgumentos, ordenDeSiembra, tokensPorVencer, validarRespuesta, volumenPorDefecto,
} from './lib/orden.mjs';

const tenant = '0f0e0d0c-0b0a-4909-8807-060504030201';

test('los pedidos de detalle de conversación respetan los tamaños admitidos por OpenAPI',()=>{
  const api = JSON.parse(readFileSync(new URL('../../docs/contracts/openapi.json',import.meta.url),'utf8'));
  const ruta = api.paths['/api/organization/whatsapp/customers/conversations/{id}'].get;
  const permitidos = ruta.parameters.find(p=>p.name==='PageSize').schema.enum;
  for (const escenario of ['bandeja','vecino-ruidoso']) {
    const fuente = readFileSync(new URL('./escenarios/'+escenario+'.js',import.meta.url),'utf8');
    const pedido = fuente.split('\n').find(linea=>linea.includes('/${id}?'));
    const tamano = Number(pedido?.match(/pageSize=(\d+)/)?.[1]);
    assert.ok(permitidos.includes(tamano),escenario+' usa '+tamano);
  }
});

test('el temporal de carga pertenece al espacio privado que acepta RecorridoPaths', () => {
  assert.match(prefijoTemporal, /^mt-e2e-[a-z]+-$/);
});

function respuesta(volumen = volumenPorDefecto) {
  const operadores = (cantidad, org) => Array.from({ length: cantidad }, (_, i) => ({
    email: `e2e-load-ab12-${org}-${i + 1}@example.test`, accessToken: 'token-secreto', cookie: '.AspNetCore.Identity.Application=x',
  }));
  const organizacion = (index) => ({
    tenantId: tenant, big: index === 0, phoneNumberId: `load-ab12-${index}`, wabaId: `load-waba-ab12-${index}`,
    contacts: 10, chats: 10, messages: 100, auditEntries: 5,
    operators: operadores(index === 0 ? volumen.bigOperators : volumen.smallOperators, index),
  });
  return {
    issuedAtUtc: '2026-12-13T10:00:00Z', webhookSecret: 'secreto', clientId: 'web', redirectUri: 'https://localtest.me:5174/auth/callback',
    verifier: 'v', challenge: 'c',
    organizations: Array.from({ length: volumen.smallOrganizations + 1 }, (_, index) => organizacion(index)),
  };
}

test('sin argumentos corre los cinco escenarios con el volumen moderado y el ingreso al final', () => {
  const opciones = leerArgumentos([]);
  assert.deepEqual(opciones.escenarios, escenarios);
  assert.equal(opciones.escenarios.at(-1), 'ingreso');
  assert.deepEqual(opciones.volumen, volumenPorDefecto);
  assert.equal(opciones.build, true);
});

test('los argumentos eligen escenarios en el orden fijo y cambian el volumen dentro de sus topes', () => {
  const opciones = leerArgumentos(['--escenarios=ingreso,bandeja', '--contactos=5000', '--mensajes=300000', '--operadores=80', '--sin-build']);
  assert.deepEqual(opciones.escenarios, ['bandeja', 'ingreso']);
  assert.equal(opciones.volumen.big.contacts, 5000);
  assert.equal(opciones.volumen.big.messages, 300000);
  assert.equal(opciones.volumen.bigOperators, 80);
  assert.equal(opciones.build, false);
  assert.equal(volumenPorDefecto.big.contacts, 2000, 'el valor por defecto no se pisa');
});

test('rechaza escenarios desconocidos, números fuera de tope y combinaciones imposibles', () => {
  assert.throws(() => leerArgumentos(['--escenarios=todo']), /Escenario desconocido/);
  assert.throws(() => leerArgumentos(['--contactos=999999999']), /va de 0 a 200000/);
  assert.throws(() => leerArgumentos(['--operadores=-1']), /entero/);
  assert.throws(() => leerArgumentos(['--contactos=0']), /necesitan al menos un contacto/);
  assert.throws(() => leerArgumentos(['--organizaciones=0']), /vecino ruidoso/);
  assert.doesNotThrow(() => leerArgumentos(['--organizaciones=0', '--escenarios=bandeja']));
  assert.throws(() => leerArgumentos(['--produccion']), /Argumento desconocido/);
});

test('rechaza --escenarios vacío en vez de correr ninguno', () => {
  for (const argumento of ['--escenarios=', '--escenarios=,', '--escenarios= , '])
    assert.throws(() => leerArgumentos([argumento]), /--escenarios necesita al menos uno/, argumento);
});

test('la orden de siembra lleva el volumen y entra en el tope del preparador', () => {
  const orden = ordenDeSiembra(volumenPorDefecto);
  assert.equal(orden.kind, 'seed');
  assert.equal(orden.big.messages, 40000);
  assert.ok(Buffer.byteLength(JSON.stringify(orden)) <= 2048);
});

test('valida la respuesta del preparador sin repetir sus secretos en el error', () => {
  assert.equal(validarRespuesta(respuesta(), volumenPorDefecto).organizations.length, 5);
  const sinToken = respuesta();
  sinToken.organizations[0].operators[3].accessToken = '';
  assert.throws(() => validarRespuesta(sinToken, volumenPorDefecto), (error) =>
    /un operador/.test(error.message) && !error.message.includes('@example.test') && !error.message.includes('secreto'));
  const dosGrandes = respuesta();
  dosGrandes.organizations[1].big = true;
  assert.throws(() => validarRespuesta(dosGrandes, volumenPorDefecto), /una sola organización grande/);
  const ajeno = respuesta();
  ajeno.organizations[2].operators[0].email = 'alguien@empresa.com';
  assert.throws(() => validarRespuesta(ajeno, volumenPorDefecto), /un operador/);
  assert.throws(() => validarRespuesta(null, volumenPorDefecto), /un objeto/);
});

test('renueva los tokens diez minutos después de emitidos', () => {
  const emitidos = '2026-12-13T10:00:00Z';
  assert.equal(tokensPorVencer(emitidos, Date.parse('2026-12-13T10:09:59Z')), false);
  assert.equal(tokensPorVencer(emitidos, Date.parse('2026-12-13T10:10:00Z')), true);
});

test('k6 recibe solo rutas y la dirección local, nunca los datos', () => {
  const args = argumentosK6({ escenario: 'webhook', carpetaEscenarios: '/c', api: 'https://localhost:7280', datos: '/t/d.json', resumen: '/t/r.json' });
  assert.equal(args[0], 'run');
  assert.ok(args.includes('CARGA_DATOS=/t/d.json'));
  assert.match(args.at(-1), /webhook\.js$/);
  assert.throws(() => argumentosK6({ escenario: 'otro' }), /desconocido/);
});

test('los escenarios solo apuntan a la copia local', () => {
  assert.equal(apiLocal('https://localhost:7280/'), 'https://localhost:7280');
  assert.equal(apiLocal('https://127.0.0.1:7280'), 'https://127.0.0.1:7280');
  assert.throws(() => apiLocal('https://app.example.com'), /entorno aislado local/);
  assert.throws(() => apiLocal('http://localhost:7280'), /entorno aislado local/);
  assert.throws(() => apiLocal('https://localhost.example.com'), /entorno aislado local/);
  assert.throws(() => apiLocal(''), /no es una dirección válida/);
  assert.throws(() => apiLocal('https://localhost:7280/api'), /no es una dirección válida/);
  // k6 no trae `URL` como global: la validación no puede depender de él.
  const urlGlobal = globalThis.URL;
  globalThis.URL = undefined;
  try { assert.equal(apiLocal('https://LOCALHOST:7280'), 'https://localhost:7280'); }
  finally { globalThis.URL = urlGlobal; }
});

test('cada escenario tiene metas de p95 y de errores', () => {
  for (const nombre of escenarios) {
    const umbrales = metas(nombre);
    assert.deepEqual(umbrales.http_req_failed, ['rate<0.01'], nombre);
    assert.ok(Object.keys(umbrales).some((clave) => clave.startsWith('http_req_duration{')), nombre);
  }
  assert.deepEqual(metas('vecino-ruidoso')['http_req_duration{org:chica}'], ['p(95)<500']);
  assert.throws(() => metas('otro'), /desconocido/);
});

test('los perfiles de tasa arman un ramping-arrival-rate', () => {
  const escenario = escenarioDeTasa(perfiles.webhook, 'default');
  assert.equal(escenario.executor, 'ramping-arrival-rate');
  assert.equal(escenario.maxVUs, 200);
});

test('el webhook se arma como lo manda Meta y la firma es la HMAC del cuerpo', () => {
  const cuerpo = cuerpoWebhook({ phoneNumberId: 'load-ab12-0', wabaId: 'load-waba-ab12-0', desde: telefono(42), wamid: 'wamid.1', texto: 'Hola', segundosUnix: 1765620000 });
  const json = JSON.parse(cuerpo);
  const valor = json.entry[0].changes[0].value;
  assert.equal(json.object, 'whatsapp_business_account');
  assert.equal(valor.metadata.phone_number_id, 'load-ab12-0');
  assert.equal(valor.messages[0].from, '5491000000042');
  assert.equal(valor.messages[0].timestamp, '1765620000');
  assert.equal(createHmac('sha256', 'secreto').update(cuerpo).digest('hex').length, 64);
  assert.equal(telefono(-3).length, 13);
});

test('el ingreso arma la autorización con PKCE, lee el código del retorno y el formulario del canje', () => {
  const ruta = rutaAutorizar({ clientId: 'web', redirectUri: 'https://localtest.me:5174/auth/callback', challenge: 'abc' }, tenant);
  assert.match(ruta, /^\/connect\/authorize\?client_id=web&response_type=code&redirect_uri=https%3A%2F%2Flocaltest\.me%3A5174%2Fauth%2Fcallback&/);
  assert.match(ruta, /&code_challenge=abc&code_challenge_method=S256&access=business&tenant=0f0e0d0c-/);
  assert.equal(codigoDeRetorno('https://localtest.me:5174/auth/callback?code=x%2By&iss=z'), 'x+y');
  assert.equal(codigoDeRetorno('/login?returnUrl=%2F'), null);
  assert.equal(codigoDeRetorno(undefined), null);
  assert.equal(formulario({ grant_type: 'authorization_code', code: 'a b' }), 'grant_type=authorization_code&code=a%20b');
  assert.equal(elegir([1, 2, 3], 0.999), 3);
  assert.throws(() => elegir([], 0.5), /No hay/);
});

test('la clave de idempotencia del ingreso es un GUID v4 distinto en cada pedido, como lo exige la Api', () => {
  const guid = /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/;
  assert.match(uuidV4(new Uint8Array(16).fill(255)), guid);
  assert.equal(uuidV4(new Uint8Array(16)), '00000000-0000-4000-8000-000000000000');
  const claves = new Set(Array.from({ length: 200 }, () => uuidV4(randomBytes(16))));
  assert.equal(claves.size, 200);
  for (const clave of claves) assert.match(clave, guid);
  assert.throws(() => uuidV4(new Uint8Array(15)), /16 bytes/);
  assert.throws(() => uuidV4([256, ...new Array(15).fill(0)]), /16 bytes/);
  assert.throws(() => uuidV4(undefined), /16 bytes/);
});

test('el escenario de ingreso manda la clave de idempotencia con uuidV4 y k6/crypto, no un texto propio', () => {
  const fuente = readFileSync(new URL('./escenarios/ingreso.js', import.meta.url), 'utf8');
  assert.match(fuente, /from 'k6\/crypto'/);
  assert.match(fuente, /'Idempotency-Key': uuidV4\(/);
});

const resumenK6 = {
  metrics: {
    http_reqs: { values: { rate: 123.45, count: 7400 } },
    http_req_duration: { values: { 'p(95)': 210.4 } },
    http_req_failed: { values: { rate: 0.002 }, thresholds: { 'rate<0.01': { ok: true } } },
    'http_req_duration{paso:webhook}': { values: { 'p(95)': 320 }, thresholds: { 'p(95)<300': { ok: false } } },
    dropped_iterations: { values: { count: 0 } },
  },
};

test('el resumen de k6 dice pedidos por segundo, p95, errores y metas en rojo', () => {
  const resumen = resumirK6(resumenK6);
  assert.equal(resumen.pedidosPorSegundo, 123.45);
  assert.equal(resumen.metas.length, 2);
  assert.equal(resumen.metas.find((meta) => !meta.ok).metrica, 'http_req_duration{paso:webhook}');
  const corto = textoCorto('webhook', resumenK6);
  assert.match(corto, /123\.5 pedidos\/s, p95 210 ms, errores 0\.20 %/);
  assert.match(corto, /Metas en rojo: http_req_duration\{paso:webhook\} p\(95\)<300/);
  assert.equal(resumirK6(null).errores, 0);
});

const muestreo = {
  intervalMs: 500,
  limits: { app: 10, cache: 4 },
  samples: [
    { t: 0.5, pools: { app: { open: 3, busy: 1 }, cache: { open: 1, busy: 0 } }, locked: 0 },
    { t: 32.5, pools: { app: { open: 10, busy: 9 }, cache: { open: 4, busy: 4 } }, locked: 2 },
    { t: 33, pools: { app: { open: 10, busy: 10 } }, locked: 1 },
  ],
};

test('qué se saturó primero: el primer pool que abrió todas sus conexiones, sin inventar la tasa con el reloj del muestreo', () => {
  assert.deepEqual(primeraSaturacion(muestreo), { pool: 'app', t: 32.5, abiertas: 10, tope: 10 });
  const frase = queSeSaturo(resumirK6(resumenK6), muestreo);
  assert.match(frase, /pool «app» abrió sus 10 conexiones a los 32\.5 s de empezar el muestreo$/);
  assert.doesNotMatch(frase, /vueltas por segundo/);
  assert.deepEqual(maximos(muestreo), { pools: { app: { abiertas: 10, ocupadas: 10 }, cache: { abiertas: 4, ocupadas: 4 } }, locks: 2 });
});

test('sin pools llenos, lo primero que cede son las vueltas descartadas o la latencia', () => {
  const tranquilo = { limits: { app: 10 }, samples: [{ t: 1, pools: { app: { open: 2, busy: 1 } }, locked: 0 }] };
  assert.match(queSeSaturo({ descartadas: 12, metas: [] }, tranquilo), /descartó 12 vueltas/);
  assert.match(queSeSaturo({ descartadas: 0, metas: [{ metrica: 'm', condicion: 'p(95)<1', ok: false }] }, tranquilo), /la latencia \(m p\(95\)<1\)/);
  assert.equal(queSeSaturo({ descartadas: 0, metas: [{ ok: true }] }, null), 'nada llegó a su tope con esta carga');
});

test('el informe junta los escenarios y queda en verde solo si todos terminaron con sus metas', () => {
  const rojo = seccion('webhook', resumenK6, muestreo, 99);
  assert.equal(rojo.verde, false);
  assert.match(rojo.texto, /\| app \| 10 \| 10 \| 10 \|/);
  const verde = seccion('bandeja', { metrics: { http_reqs: { values: { rate: 10, count: 600 } },
    http_req_failed: { values: { rate: 0 }, thresholds: { 'rate<0.01': { ok: true } } } } }, null, 0);
  assert.equal(verde.verde, true);
  assert.match(verde.texto, /Sin muestras de los pools/);
  assert.match(seccion('listado', null, null, 107).texto, /código 107/);
  const texto = informe({ fecha: '2026-12-13', volumen: volumenPorDefecto, secciones: [verde, rojo] });
  assert.match(texto, /hay metas en rojo/);
  assert.match(texto, /50 operadores, 2000 contactos, 40000 mensajes/);
  assert.match(informe({ fecha: 'x', volumen: volumenPorDefecto, secciones: [verde] }), /todas las metas en verde/);
});

test('una sección sin resumen de k6 o sin metas no queda en verde aunque k6 haya salido con 0', () => {
  for (const data of [null, {}, { metrics: { http_reqs: { values: { rate: 1, count: 1 } } } }]) {
    const sinMetas = seccion('bandeja', data, null, 0);
    assert.equal(sinMetas.verde, false);
    assert.match(sinMetas.texto, /Sin metas: no se pudo leer el resumen de k6/);
  }
  assert.match(informe({ fecha: 'x', volumen: volumenPorDefecto, secciones: [seccion('bandeja', null, null, 0)] }), /hay metas en rojo/);
});

test('el runner sale con 0 solo si completó todos los escenarios pedidos en verde y no se cortó', () => {
  const verde = { verde: true };
  assert.equal(codigoDeSalida({ pedidos: ['bandeja', 'webhook'], secciones: [verde, verde], cortado: false }), 0);
  assert.equal(codigoDeSalida({ pedidos: ['bandeja', 'webhook'], secciones: [verde], cortado: false }), 1);
  assert.equal(codigoDeSalida({ pedidos: ['bandeja'], secciones: [verde], cortado: true }), 1);
  assert.equal(codigoDeSalida({ pedidos: ['bandeja'], secciones: [], cortado: true }), 1);
  assert.equal(codigoDeSalida({ pedidos: [], secciones: [], cortado: false }), 1);
  assert.equal(codigoDeSalida({ pedidos: ['bandeja'], secciones: [{ verde: false }], cortado: false }), 1);
});
