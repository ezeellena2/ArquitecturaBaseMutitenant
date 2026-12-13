// Lógica pura de los escenarios de carga (E18, KAN-728): sin imports de k6, así la prueban `node --test` y la usan los
// scripts de k6. Perfiles de tráfico, metas (`thresholds`), armado de pedidos y el resumen corto de cada corrida.

/**
 * Solo la copia local del entorno aislado: nunca producción ni otra máquina. Sin `URL`, que k6 no trae como global:
 * se parte la dirección a mano y se acepta solo esquema, host y puerto, con a lo sumo una barra final.
 */
export function apiLocal(valor) {
  const partes = /^([a-z][a-z0-9+.-]*):\/\/(\[[^\]/]+\]|[^:/?#@]+)(?::(\d{1,5}))?\/?$/i.exec(String(valor ?? '').trim());
  if (!partes) throw new Error('CARGA_API no es una dirección válida.');
  const [, esquema, host, puerto] = partes;
  const nombre = host.toLowerCase();
  if (esquema.toLowerCase() !== 'https' || !['localhost', '127.0.0.1', '[::1]'].includes(nombre))
    throw new Error('La prueba de carga corre solo contra el entorno aislado local (https://localhost).');
  return puerto && puerto !== '443' ? `https://${nombre}:${puerto}` : `https://${nombre}`;
}

// Cuánto tráfico arma cada escenario. Las tasas son iteraciones por segundo; cada iteración hace uno o más pedidos.
export const perfiles = {
  bandeja: { tipo: 'vus', duracion: '60s', pensar: [2, 5] },
  webhook: {
    tipo: 'tasa',
    etapas: [
      { target: 20, duration: '10s' }, { target: 20, duration: '20s' },
      { target: 100, duration: '5s' }, { target: 100, duration: '15s' },
      { target: 10, duration: '10s' },
    ],
    vus: [50, 200],
  },
  listado: { tipo: 'vus', vus: 10, duracion: '60s', pensar: [0.5, 1.5] },
  'vecino-ruidoso': {
    tipo: 'tasa',
    etapas: [{ target: 10, duration: '10s' }, { target: 40, duration: '20s' }, { target: 40, duration: '30s' }],
    vus: [40, 200],
    chicas: 5,
    duracionChicas: '60s',
  },
  ingreso: {
    tipo: 'tasa',
    etapas: [{ target: 2, duration: '10s' }, { target: 10, duration: '30s' }, { target: 10, duration: '20s' }],
    vus: [20, 100],
  },
};

const errores = { http_req_failed: ['rate<0.01'], checks: ['rate>0.99'] };

/** Las metas de cada escenario: p95 por paso y la tasa de errores. Un 429 esperado del ingreso no es error (cuenta aparte). */
export function metas(nombre) {
  const p95 = (paso, ms) => ({ [`http_req_duration{paso:${paso}}`]: [`p(95)<${ms}`] });
  switch (nombre) {
    case 'bandeja': return { ...errores, ...p95('bandeja', 800), ...p95('sin-tomar', 500), ...p95('conversacion', 800) };
    case 'webhook': return { ...errores, ...p95('webhook', 300) };
    case 'listado': return { ...errores, ...p95('contactos', 800), ...p95('busqueda', 800), ...p95('auditoria', 800) };
    case 'vecino-ruidoso': return {
      ...errores,
      'http_req_duration{org:chica}': ['p(95)<500'],
      'http_req_duration{org:grande}': ['p(95)<1500'],
    };
    case 'ingreso': return { ...errores, ...p95('codigo', 800), ...p95('autorizar', 800), ...p95('token', 800) };
    default: throw new Error(`Escenario desconocido: ${nombre}`);
  }
}

/** Segundos de una duración de k6 («10s», «2m»). */
export function segundos(duracion) {
  const partes = /^(\d+)(s|m)$/.exec(duracion);
  if (!partes) throw new Error(`Duración no soportada: ${duracion}`);
  return Number(partes[1]) * (partes[2] === 'm' ? 60 : 1);
}

/** La tasa pedida a los t segundos de empezar, interpolando entre etapas como `ramping-arrival-rate` (desde 0). */
export function tasaObjetivo(etapas, t) {
  let desde = 0;
  let inicio = 0;
  for (const etapa of etapas) {
    const largo = segundos(etapa.duration);
    if (t <= inicio + largo) return desde + (etapa.target - desde) * ((t - inicio) / largo);
    desde = etapa.target;
    inicio += largo;
  }
  return desde;
}

/** El escenario de k6 de un perfil de tasa. */
export function escenarioDeTasa(perfil, exec) {
  return {
    executor: 'ramping-arrival-rate', startRate: 0, timeUnit: '1s', stages: perfil.etapas,
    preAllocatedVUs: perfil.vus[0], maxVUs: perfil.vus[1], exec,
  };
}

/** Un webhook de Meta con un mensaje de texto para ese número, como lo arma WhatsAppBrowserControl. */
export function cuerpoWebhook({ phoneNumberId, wabaId, desde, wamid, texto, segundosUnix }) {
  return JSON.stringify({
    object: 'whatsapp_business_account',
    entry: [{
      id: wabaId,
      changes: [{
        field: 'messages',
        value: {
          messaging_product: 'whatsapp',
          metadata: { display_phone_number: '5491134567700', phone_number_id: phoneNumberId },
          messages: [{ from: desde, id: wamid, timestamp: String(segundosUnix), type: 'text', text: { body: texto } }],
        },
      }],
    }],
  });
}

/** Un teléfono argentino sintético para el remitente número n (13 dígitos, sin «+», como lo manda Meta). */
export function telefono(n) {
  return `5491${String(Math.abs(Math.trunc(n)) % 1e9).padStart(9, '0')}`;
}

/** La ruta de autorización de empresa, igual que LoadSessionIssuer.AuthorizePath del preparador. */
export function rutaAutorizar({ clientId, redirectUri, challenge }, tenantId) {
  return `/connect/authorize?client_id=${clientId}&response_type=code&redirect_uri=${encodeURIComponent(redirectUri)}`
    + `&scope=openid%20profile%20email%20api&code_challenge=${challenge}&code_challenge_method=S256&access=business&tenant=${tenantId}`;
}

/** El código de autorización de la dirección de retorno, o null. */
export function codigoDeRetorno(location) {
  if (typeof location !== 'string') return null;
  const consulta = location.includes('?') ? location.slice(location.indexOf('?') + 1) : '';
  for (const parte of consulta.split('&')) {
    const [clave, valor] = parte.split('=');
    if (clave === 'code' && valor) return decodeURIComponent(valor);
  }
  return null;
}

/** El cuerpo de un formulario `application/x-www-form-urlencoded`. */
export function formulario(campos) {
  return Object.entries(campos).map(([clave, valor]) => `${encodeURIComponent(clave)}=${encodeURIComponent(valor)}`).join('&');
}

/** Un elemento al azar (azar entre 0 y 1). */
export function elegir(lista, azar) {
  if (!Array.isArray(lista) || lista.length === 0) throw new Error('No hay de dónde elegir.');
  return lista[Math.min(lista.length - 1, Math.floor(azar * lista.length))];
}

/** El resumen corto que imprime k6 al terminar: pedidos por segundo, p95, errores y metas en rojo. */
export function textoCorto(nombre, data) {
  const metricas = data?.metrics ?? {};
  const valor = (metrica, clave) => metricas[metrica]?.values?.[clave];
  const rojas = Object.entries(metricas).flatMap(([metrica, detalle]) =>
    Object.entries(detalle.thresholds ?? {}).filter(([, estado]) => !estado.ok).map(([condicion]) => `${metrica} ${condicion}`));
  const numero = (x, decimales) => (typeof x === 'number' ? x.toFixed(decimales) : 's/d');
  return [
    `Escenario ${nombre}: ${numero(valor('http_reqs', 'rate'), 1)} pedidos/s, p95 ${numero(valor('http_req_duration', 'p(95)'), 0)} ms, `
      + `errores ${numero((valor('http_req_failed', 'rate') ?? 0) * 100, 2)} %`,
    rojas.length === 0 ? 'Metas: todas en verde.' : `Metas en rojo: ${rojas.join('; ')}`,
    '',
  ].join('\n');
}
