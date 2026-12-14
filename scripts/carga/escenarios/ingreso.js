// Ingreso: pedir el código por correo y, con una sesión ya abierta, autorizar como empresa con PKCE y canjear el código
// por el token. Un 429 del pedido de código (cuota o espera entre envíos) es esperado: no cuenta como error y se informa
// aparte en `cuota_esperada`.
import http from 'k6/http';
import { check } from 'k6';
import { randomBytes } from 'k6/crypto';
import { Counter } from 'k6/metrics';
import { api, datos, opcionesBase, resumen } from './comun.js';
import { codigoDeRetorno, elegir, escenarioDeTasa, formulario, metas, perfiles, rutaAutorizar, uuidV4 } from './logica.js';

const cuotaEsperada = new Counter('cuota_esperada');
const operadores = datos.organizations.flatMap((organizacion) =>
  organizacion.operators.map((operador) => ({ ...operador, tenantId: organizacion.tenantId })));

export const options = {
  ...opcionesBase,
  scenarios: { ingreso: escenarioDeTasa(perfiles.ingreso, 'default') },
  thresholds: metas('ingreso'),
};

export default function () {
  const operador = elegir(operadores, Math.random());
  const pedido = http.post(`${api}/api/auth/login-code`, JSON.stringify({ email: operador.email }), {
    headers: { 'Content-Type': 'application/json', 'Idempotency-Key': uuidV4(new Uint8Array(randomBytes(16))) },
    tags: { paso: 'codigo' },
    responseCallback: http.expectedStatuses(202, 429),
  });
  if (pedido.status === 429) cuotaEsperada.add(1);
  check(pedido, { 'codigo 202 o 429': (r) => r.status === 202 || r.status === 429 });

  const autorizado = http.get(`${api}${rutaAutorizar(datos, operador.tenantId)}`, {
    headers: { Cookie: operador.cookie }, redirects: 0, tags: { paso: 'autorizar' },
    responseCallback: http.expectedStatuses(302),
  });
  const codigo = codigoDeRetorno(autorizado.headers.Location);
  if (!check(autorizado, { 'autorizar 302 con código': (r) => r.status === 302 && codigo !== null })) return;

  const canje = http.post(`${api}/connect/token`, formulario({
    grant_type: 'authorization_code', code: codigo, client_id: datos.clientId, redirect_uri: datos.redirectUri,
    code_verifier: datos.verifier,
  }), { headers: { 'Content-Type': 'application/x-www-form-urlencoded' }, tags: { paso: 'token' } });
  check(canje, { 'token 200': (r) => r.status === 200 });
}

export const handleSummary = resumen('ingreso');
