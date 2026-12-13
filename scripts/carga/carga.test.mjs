// Lógica pura de la prueba de carga manual (E18, KAN-728): argumentos, la orden y la respuesta del preparador, los
// escenarios y el informe. La corrida con k6 es manual (README.md).
import assert from 'node:assert/strict';
import { createHmac } from 'node:crypto';
import { test } from 'node:test';
import {
  apiLocal, codigoDeRetorno, cuerpoWebhook, elegir, escenarioDeTasa, formulario, metas, perfiles, rutaAutorizar, segundos,
  tasaObjetivo, telefono, textoCorto,
} from './escenarios/logica.js';
import { informe, maximos, primeraSaturacion, queSeSaturo, resumirK6, seccion } from './lib/informe.mjs';
import {
  argumentosK6, escenarios, leerArgumentos, ordenDeSiembra, tokensPorVencer, validarRespuesta, volumenPorDefecto,
} from './lib/orden.mjs';

const tenant = '0f0e0d0c-0b0a-4909-8807-060504030201';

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

test('la tasa pedida sigue las etapas de ramping-arrival-rate', () => {
  const etapas = perfiles.webhook.etapas;
  assert.equal(segundos('10s'), 10);
  assert.equal(segundos('2m'), 120);
  assert.equal(tasaObjetivo(etapas, 0), 0);
  assert.equal(tasaObjetivo(etapas, 5), 10);
  assert.equal(tasaObjetivo(etapas, 20), 20);
  assert.equal(tasaObjetivo(etapas, 32.5), 60);
  assert.equal(tasaObjetivo(etapas, 500), 10);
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

test('qué se saturó primero: el primer pool que abrió todas sus conexiones, con la tasa pedida en ese momento', () => {
  assert.deepEqual(primeraSaturacion(muestreo, 'webhook'), { pool: 'app', t: 32.5, abiertas: 10, tope: 10, tasa: 60 });
  assert.equal(primeraSaturacion(muestreo, 'bandeja').tasa, null);
  assert.match(queSeSaturo(resumirK6(resumenK6), muestreo, 'webhook'), /pool «app» abrió sus 10 conexiones a los 32\.5 s, con unas 60 vueltas/);
  assert.deepEqual(maximos(muestreo), { pools: { app: { abiertas: 10, ocupadas: 10 }, cache: { abiertas: 4, ocupadas: 4 } }, locks: 2 });
});

test('sin pools llenos, lo primero que cede son las vueltas descartadas o la latencia', () => {
  const tranquilo = { limits: { app: 10 }, samples: [{ t: 1, pools: { app: { open: 2, busy: 1 } }, locked: 0 }] };
  assert.match(queSeSaturo({ descartadas: 12, metas: [] }, tranquilo, 'webhook'), /descartó 12 vueltas/);
  assert.match(queSeSaturo({ descartadas: 0, metas: [{ metrica: 'm', condicion: 'p(95)<1', ok: false }] }, tranquilo, 'x'), /la latencia \(m p\(95\)<1\)/);
  assert.equal(queSeSaturo({ descartadas: 0, metas: [{ ok: true }] }, null, 'x'), 'nada llegó a su tope con esta carga');
});

test('el informe junta los escenarios y queda en verde solo si todos terminaron con sus metas', () => {
  const rojo = seccion('webhook', resumenK6, muestreo, 99);
  assert.equal(rojo.verde, false);
  assert.match(rojo.texto, /\| app \| 10 \| 10 \| 10 \|/);
  const verde = seccion('bandeja', { metrics: { http_reqs: { values: { rate: 10, count: 600 } } } }, null, 0);
  assert.equal(verde.verde, true);
  assert.match(verde.texto, /Sin muestras de los pools/);
  assert.match(seccion('listado', null, null, 107).texto, /código 107/);
  const texto = informe({ fecha: '2026-12-13', volumen: volumenPorDefecto, secciones: [verde, rojo] });
  assert.match(texto, /hay metas en rojo/);
  assert.match(texto, /50 operadores, 2000 contactos, 40000 mensajes/);
  assert.match(informe({ fecha: 'x', volumen: volumenPorDefecto, secciones: [verde] }), /todas las metas en verde/);
});
