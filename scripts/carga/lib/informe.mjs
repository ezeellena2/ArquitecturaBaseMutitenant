// Lógica pura del informe de carga (E18, KAN-728): de lo que devolvió k6 (`handleSummary`) y del muestreo de los pools
// arma cuántos pedidos por segundo aguantó la copia, qué metas quedaron en rojo y qué se saturó primero.
const numero = (valor, decimales = 0) => (typeof valor === 'number' && Number.isFinite(valor) ? valor.toFixed(decimales) : 's/d');

/** Lo que importa del resumen de k6. */
export function resumirK6(data) {
  const metricas = data?.metrics ?? {};
  const valor = (metrica, clave) => metricas[metrica]?.values?.[clave];
  const metas = Object.entries(metricas).flatMap(([metrica, detalle]) =>
    Object.entries(detalle.thresholds ?? {}).map(([condicion, estado]) => ({ metrica, condicion, ok: estado?.ok === true })));
  return {
    pedidosPorSegundo: valor('http_reqs', 'rate'),
    pedidos: valor('http_reqs', 'count'),
    p95: valor('http_req_duration', 'p(95)'),
    errores: valor('http_req_failed', 'rate') ?? 0,
    descartadas: valor('dropped_iterations', 'count') ?? 0,
    cuotaEsperada: valor('cuota_esperada', 'count') ?? 0,
    metas,
  };
}

/**
 * El primer pool que abrió todas sus conexiones, con el segundo del muestreo; null si ninguno llegó. Sin la tasa pedida en
 * ese momento: el muestreo arranca antes que k6 (que además prepara sus datos antes de la primera vuelta) y no hay un reloj
 * común confiable para restar, así que una tasa calculada con ese segundo sería inventada.
 */
export function primeraSaturacion(muestreo) {
  const limites = muestreo?.limits ?? {};
  for (const muestra of muestreo?.samples ?? []) {
    for (const [pool, uso] of Object.entries(muestra.pools ?? {})) {
      const tope = limites[pool];
      if (typeof tope === 'number' && uso.open >= tope) return { pool, t: muestra.t, abiertas: uso.open, tope };
    }
  }
  return null;
}

/** El máximo de conexiones abiertas y ocupadas por pool, y el máximo de esperas por lock. */
export function maximos(muestreo) {
  const pools = {};
  let locks = 0;
  for (const muestra of muestreo?.samples ?? []) {
    locks = Math.max(locks, muestra.locked ?? 0);
    for (const [pool, uso] of Object.entries(muestra.pools ?? {})) {
      const actual = pools[pool] ?? { abiertas: 0, ocupadas: 0 };
      pools[pool] = { abiertas: Math.max(actual.abiertas, uso.open ?? 0), ocupadas: Math.max(actual.ocupadas, uso.busy ?? 0) };
    }
  }
  return { pools, locks };
}

/** Qué cedió primero, en una frase. */
export function queSeSaturo(resumen, muestreo) {
  const saturacion = primeraSaturacion(muestreo);
  if (saturacion)
    return `el pool «${saturacion.pool}» abrió sus ${saturacion.tope} conexiones a los ${numero(saturacion.t, 1)} s de empezar el muestreo`;
  if (resumen.descartadas > 0)
    return `k6 descartó ${resumen.descartadas} vueltas: la copia respondió más lento de lo que llegaban los pedidos`;
  const roja = resumen.metas.find((meta) => !meta.ok);
  if (roja) return `la latencia (${roja.metrica} ${roja.condicion}) antes que los pools de conexiones`;
  return 'nada llegó a su tope con esta carga';
}

/** La sección del informe de un escenario, en Markdown. */
export function seccion(escenario, data, muestreo, codigoSalida) {
  const resumen = resumirK6(data);
  const { pools, locks } = maximos(muestreo);
  const limites = muestreo?.limits ?? {};
  const lineas = [
    `## ${escenario}`,
    '',
    `- Aguantó ${numero(resumen.pedidosPorSegundo, 1)} pedidos/s (${resumen.pedidos ?? 's/d'} pedidos), p95 ${numero(resumen.p95)} ms, `
      + `errores ${numero(resumen.errores * 100, 2)} %.`,
    `- Qué se saturó primero: ${queSeSaturo(resumen, muestreo)}.`,
  ];
  if (resumen.cuotaEsperada > 0) lineas.push(`- Rechazos esperados por cuota (429, no cuentan como error): ${resumen.cuotaEsperada}.`);
  if (codigoSalida !== 0 && codigoSalida !== 99) lineas.push(`- k6 terminó con el código ${codigoSalida}: la corrida no se completó.`);
  lineas.push('', '| Meta | Estado |', '|---|---|');
  for (const meta of resumen.metas) lineas.push(`| \`${meta.metrica}\` ${meta.condicion} | ${meta.ok ? 'verde' : 'rojo'} |`);
  if (Object.keys(pools).length > 0) {
    lineas.push('', '| Pool | Abiertas (máx.) | Ocupadas (máx.) | Tope |', '|---|---|---|---|');
    for (const [pool, uso] of Object.entries(pools).sort(([a], [b]) => a.localeCompare(b)))
      lineas.push(`| ${pool} | ${uso.abiertas} | ${uso.ocupadas} | ${limites[pool] ?? 's/d'} |`);
    lineas.push('', `Esperas por lock en PostgreSQL (máx. a la vez): ${locks}.`);
  } else lineas.push('', 'Sin muestras de los pools de conexiones.');
  // Sin resumen de k6 (no se escribió o no se pudo leer) no hay metas que mirar: la sección no queda en verde.
  if (resumen.metas.length === 0) lineas.push('', 'Sin metas: no se pudo leer el resumen de k6.');
  const verde = codigoSalida === 0 && resumen.metas.length > 0 && resumen.metas.every((meta) => meta.ok);
  return { texto: lineas.join('\n'), verde };
}

/**
 * El código de salida del runner: 0 solo si no se cortó, corrió todos los escenarios pedidos (al menos uno) y todos quedaron
 * en verde. Una lista vacía de resultados no es un éxito.
 */
export function codigoDeSalida({ pedidos, secciones, cortado }) {
  const completo = !cortado && pedidos.length > 0 && secciones.length === pedidos.length;
  return completo && secciones.every((item) => item.verde) ? 0 : 1;
}

/** El informe entero. */
export function informe({ fecha, volumen, secciones }) {
  const verde = secciones.length > 0 && secciones.every((item) => item.verde);
  return [
    `# Prueba de carga del ${fecha}`,
    '',
    `Resultado: ${verde ? 'todas las metas en verde' : 'hay metas en rojo o escenarios sin terminar'}.`,
    `Volumen: organización grande con ${volumen.bigOperators} operadores, ${volumen.big.contacts} contactos, `
      + `${volumen.big.messages} mensajes y ${volumen.big.auditEntries} entradas de auditoría; ${volumen.smallOrganizations} chicas `
      + `con ${volumen.smallOperators} operadores y ${volumen.small.contacts} contactos cada una.`,
    '',
    ...secciones.map((item) => `${item.texto}\n`),
  ].join('\n');
}
