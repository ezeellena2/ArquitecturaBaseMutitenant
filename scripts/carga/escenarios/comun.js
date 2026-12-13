// Lo común de los escenarios de k6 (E18, KAN-728): la dirección de la Api, los datos que sembró el preparador y los pedidos
// con su etiqueta `paso`. Los datos (tokens y cookies) los deja el runner en su temporal; nunca se imprimen.
import http from 'k6/http';
import { check } from 'k6';
import { apiLocal, textoCorto } from './logica.js';

export const api = apiLocal(__ENV.CARGA_API ?? '');
if (!__ENV.CARGA_DATOS) throw new Error('Falta CARGA_DATOS: corré los escenarios con scripts/carga/correr.mjs.');
export const datos = JSON.parse(open(__ENV.CARGA_DATOS));
export const grande = datos.organizations.find((organizacion) => organizacion.big);
export const chicas = datos.organizations.filter((organizacion) => !organizacion.big);

// El entorno aislado usa un certificado efímero propio; nunca se corre contra otra cosa (apiLocal).
export const opcionesBase = { insecureSkipTLSVerify: true, summaryTrendStats: ['avg', 'p(90)', 'p(95)', 'p(99)', 'max'] };

/** Un GET autenticado; comprueba el 200 y devuelve la respuesta. */
export function obtener(ruta, token, etiquetas) {
  const respuesta = http.get(`${api}${ruta}`, { headers: { Authorization: `Bearer ${token}` }, tags: etiquetas });
  check(respuesta, { [`${etiquetas.paso} 200`]: (r) => r.status === 200 });
  return respuesta;
}

/** Los elementos de una respuesta paginada (en `ruta`, por ejemplo `conversations.items`), o una lista vacía si no vino JSON. */
export function elementos(respuesta, ruta = 'items') {
  try { return respuesta.json(ruta) ?? []; } catch { return []; }
}

/** `handleSummary` de cada escenario: el JSON completo para el informe del runner y una línea corta en la consola. */
export function resumen(nombre) {
  return (data) => {
    const salida = { stdout: textoCorto(nombre, data) };
    if (__ENV.CARGA_RESUMEN) salida[__ENV.CARGA_RESUMEN] = JSON.stringify(data);
    return salida;
  };
}
