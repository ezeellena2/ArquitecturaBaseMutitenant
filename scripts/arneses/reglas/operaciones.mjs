import { esControlador } from './http.mjs';

const infraestructura = 'src/ArquitecturaBaseMultitenant.Infrastructure/';
const callbacks = new Map([
  [infraestructura+'Caching/CacheGenerationInterceptor.cs', 'TransactionCommitted'],
  [infraestructura+'Persistence/Interceptors/AfterCommitInterceptor.cs', 'TransactionCommitted'],
  [infraestructura+'Scheduling/ScheduledJobLocks.cs', 'Dispose'],
  [infraestructura+'Caching/RedisConnection.cs', 'Dispose'],
]);

// Opera sobre código sin literales ni comentarios. Una expresión termina con ; y un
// método o clase con cuerpo, con su llave de cierre. No se usa el resultado de la acción vecina.
export function finDeclaracion(codigo, inicio) {
  let nivel = 0, expresion = false;
  for (let i = inicio; i < codigo.length; i++) {
    if (!nivel && codigo.startsWith('=>',i)) expresion = true;
    if (codigo[i] === ';' && !nivel) return i;
    if (codigo[i] === '{') nivel++;
    if (codigo[i] === '}' && --nivel <= 0 && !expresion) return i;
  }
  return codigo.length;
}

function idempotencia(codigo, marcar) {
  const falta = 'Agregá [Idempotent] al POST que crea o envía. La clave debe conservarse en los reintentos.';
  const verificador = 'Declará [IdempotencyDurable] o indicá un verificador concreto para el modo durable.';
  for (const grupo of codigo.matchAll(/(?:\[(?:[^\[\]{};]|\[\])*\]\s*)+\bpublic\b/g)) {
    const atributos = grupo[0];
    const post = /\bHttpPost(?:Attribute)?\b/.exec(atributos);
    if (!post) continue;
    const inicio = grupo.index;
    const hasta = inicio + atributos.length;
    function cambio(m, mensaje, base = inicio, aviso = false) {
      return m && marcar(base + m.index, m[0].length, 'idempotencia', mensaje, aviso);
    }
    if (/\bIdempotent(?:Attribute)?\b/.test(atributos)) {
      const modo = /\bIdempotencyMode\s*\.\s*Durable(?:Reference|Stream)\b/.exec(atributos);
      if (!modo) continue;
      const interfaz = /\btypeof\s*\(\s*IIdempotentRequestVerifier\s*\)/.exec(atributos);
      if (!interfaz && /\bIdempotencyDurable(?:Attribute)?\b/.test(atributos)) continue;
      const temporal = /\b(?:501|Status501NotImplemented)\b/.test(atributos);
      if (cambio(interfaz,verificador,inicio,temporal) || cambio(modo,verificador,inicio,temporal)) continue;
      marcar(inicio, atributos.length, 'idempotencia', verificador, temporal, 'IdempotencyDurable');
      continue;
    }
    const estado = /\bProducesResponseType(?:Attribute)?\b[^\]]*?\b(?:201|202|Status201Created|Status202Accepted)\b/.exec(atributos);
    const metodo = codigo.slice(hasta,finDeclaracion(codigo,hasta));
    const resultado = /\.\s*To(?:Created|Accepted)Result\s*\(|\bStatusCode\s*\(\s*(?:201|202|StatusCodes\.Status201Created|StatusCodes\.Status202Accepted)\b/.exec(metodo);
    if (estado || resultado) {
      if (cambio(estado,falta) || cambio(resultado,falta,hasta) || cambio(post,falta)) continue;
      marcar(inicio, atributos.length, 'idempotencia', falta, false, 'Idempotent');
    } else {
      const posibleEnvio = /^\s*[\w.<>,? \t]+\s+(?:Send|Resend|Invite|Create)(?:Async)?\s*\(/.exec(metodo);
      const revisar = 'Comprobá si este POST crea o envía. Si tiene ese efecto, agregá [Idempotent].';
      if (posibleEnvio && (cambio(posibleEnvio,revisar,hasta,true) || cambio(post,revisar,inicio,true))) continue;
      marcar(inicio, atributos.length, 'idempotencia', revisar, true, 'Idempotent');
    }
  }
}

function concurrencia(archivo, codigo, buscar, marcar) {
  const entidades = [];
  if (/\.Domain\//.test(archivo) && codigo.includes('IVersioned')) {
    for (const m of codigo.matchAll(/\b(?:class|record)\s+\w+[^;{}]*:\s*[^;{}]*\bIVersioned\b/g))
      entidades.push([m.index,finDeclaracion(codigo,m.index)]);
  }
  const incremento = /\+\+\s*(?:this\s*\.\s*)?\b(?:RowVersion|Version)\b|\b(?:RowVersion|Version)\s*(?:\+\+|\+=|=\s*(?:this\s*\.\s*)?(?:Version|RowVersion)\s*\+)/g;
  for (const m of codigo.matchAll(incremento)) {
    const antes = codigo.slice(0,m.index).trimEnd();
    const propia = !antes.endsWith('.') || /\bthis\s*\.$/.test(antes);
    const segura = propia && entidades.some(([inicio,fin]) => inicio <= m.index && m.index < fin);
    marcar(m.index,m[0].length,'concurrencia',segura
      ? 'La versión de una entidad IVersioned la asigna PostgreSQL con xmin. Quitá el incremento manual.'
      : 'Verificá si la versión corresponde a una entidad IVersioned. En ese caso la asigna PostgreSQL.', !segura);
  }
  if (/\.Application\/.*Services\//.test(archivo))
    buscar(/\bcatch\s*\(\s*(?:[\w.]+\.)?DbUpdateConcurrencyException\b/g, 'concurrencia',
      'Dejá que UnitOfWork traduzca el conflicto a 409. Reintentarlo puede pisar la edición ajena.', true);
}

function rendimiento(archivo, codigo, sql, buscar, marcar) {
  const esperar = 'Usá await para no bloquear el hilo. NoSyncOverAsyncTests comprueba el tipo de la tarea.';
  const callback = callbacks.get(archivo);
  const permitidos = [];
  if (callback) {
    for (const m of codigo.matchAll(/\bpublic\s+(?:override\s+)?void\s+(TransactionCommitted|Dispose)\s*\(/g))
      if (m[1] === callback) permitidos.push([m.index,finDeclaracion(codigo,m.index)]);
  }
  for (const m of codigo.matchAll(/\.\s*GetAwaiter\s*\(\s*\)\s*\.\s*GetResult\s*\(\s*\)|\bTask\s*\.\s*Wait(?:All|Any)\s*\(|\b\w+Async\s*\([^;()]*\)\s*\.\s*(?:Result\b|Wait\s*\(\s*\))/g)) {
    if (!permitidos.some(([inicio,fin]) => inicio <= m.index && m.index < fin))
      marcar(m.index,m[0].length,'rendimiento',esperar);
  }
  buscar(/\b(?:\w*Task|task)\s*\.\s*(?:Result\b(?!\s*=(?!=))|Wait\s*\(\s*\))/g, 'rendimiento', esperar, true);
  if (!/\.Infrastructure\/.*(?:Readers|Repositories)\//.test(archivo)) return;
  buscar(/\.\s*(?:AsEnumerable|ToList|ToArray)\s*\(\s*\)\s*\.\s*(?:Skip|Take)\s*\(/g, 'rendimiento',
    'Revisá si se pagina en memoria. Aplicá el límite a la consulta antes de materializarla.', true);
  for (const {valor,posicion} of sql)
    for (const m of valor.matchAll(/\bjsonb_(?:array_elements|each_text)\s*\(/gi))
      marcar(posicion+m.index,m[0].length,'rendimiento','Si el listado expande JSON por fila, proyectá los datos al escribir.',true);
}

export function revisarOperaciones(archivo, codigo, sql, buscar, marcar) {
  if (codigo.includes('HttpPost') && esControlador(archivo))
    idempotencia(codigo, marcar);
  if (codigo.includes('Version') || codigo.includes('DbUpdateConcurrencyException')) concurrencia(archivo,codigo,buscar,marcar);
  rendimiento(archivo,codigo,sql,buscar,marcar);
}
