import { revisarHttp } from './http.mjs';
import { revisarOperaciones } from './operaciones.mjs';
import { revisarReplicas, revisarLiteral } from './replicas.mjs';
import { revisarValores, revisarFormato } from './valores.mjs';
import { revisarContactos } from './contactos.mjs';
import { revisarTextos } from './textos.mjs';
import { revisarListados, revisarCodigo } from './listados.mjs';
import { revisarArquitectura } from './arquitectura.mjs';
import { revisarModulos } from './modulos.mjs';
import { revisarPruebas } from './pruebas.mjs';

const infra = 'src/ArquitecturaBaseMultitenant.Infrastructure/';
const persistencia = infra + 'Persistence/';
const escritores = new Set([persistencia+'Repositories/AuditLog.cs', persistencia+'Interceptors/AuditTrailInterceptor.cs']);
const vinculos = infra+'Modules/WhatsApp/Persistence/WhatsAppConversationLinkRepository.cs';

// Conserva posiciones y saltos para ubicar llamadas partidas. Solo se inspeccionan
// literales concretos de filtros, SQL, claves, horarios, formatos y catálogos.
export const literal = /\/\/[^\n]*|\/\*[\s\S]*?(?:\*\/|$)|'(?:[^\n'\\]|\\.)*'|"{3}[\s\S]*?"{3}|@"(?:[^"]|"")*"|"(?:[^"\\\n]|\\.)*"/g;
const ocultar = valor => valor.replace(/[^\n]/g, ' ');
export const esConfiguracion = archivo => /(?:^|\/)appsettings(?:\.[^/]+)?\.json$/i.test(archivo);
const detalle = 'Desactivá Include Error Detail para que una falla de PostgreSQL no exponga valores de la fila.';

export function inspeccionar(archivo, texto, tocada, codigos, crecientes) {
  const hallazgos = [];
  const inicios = [0];
  for (const m of texto.matchAll(/\n/g)) inicios.push(m.index + 1);
  function linea(posicion) {
    let i = 0, fin = inicios.length;
    while (i + 1 < fin) {
      const medio = (i + fin) >>> 1;
      if (inicios[medio] <= posicion) i = medio;
      else fin = medio;
    }
    return i + 1;
  }
  function marcar(inicio, largo, tipo, real, aviso = false, retiro) {
    const n = tocada(linea(inicio), linea(inicio + largo - 1), retiro);
    if (n) hallazgos.push({archivo, linea:n, tipo, real, aviso});
    return Boolean(n);
  }
  function buscar(patron, tipo, mensaje, aviso = false) {
    for (const m of codigo.matchAll(patron)) marcar(m.index, m[0].length, tipo, mensaje, aviso);
  }

  const prueba = archivo.startsWith('tests/');
  const configuracion = esConfiguracion(archivo);
  const produccion = !prueba && /\.(?:Domain|Application|Infrastructure|Api)\//.test(archivo);
  const sql = [], clavesYHorarios = [], formatos = [];
  const codigo = texto.replace(literal, (valor, posicion) => {
    if (prueba || valor.startsWith('/') || valor.startsWith("'")) return ocultar(valor);
    if (/include\s*error\s*detail/i.test(valor)) {
      const cadena = valor.replace(/^@?"+|"+$/g,'');
      if (/(?:^|;)\s*include\s*error\s*detail\s*=\s*['"]?(?:true|yes|1)['"]?\s*(?:;|$)/i.test(cadena))
        marcar(posicion,valor.length,'logs',detalle);
      if (configuracion && /^include\s*error\s*detail$/i.test(cadena)) {
        const activo = /^\s*:\s*(?:true|"true")/i.exec(texto.slice(posicion+valor.length));
        if (activo) marcar(posicion,valor.length+activo[0].length,'logs',detalle);
      }
    }
    if (configuracion) return ocultar(valor);
    if (produccion && /^@?"AR-(?:CUIT|CUIL|DNI)"$/.test(valor))
      marcar(posicion,valor.length,'identificacion-fiscal','Resolvé el tipo fiscal habilitado con ITaxIdTypeCatalog en vez de fijar el código en C#.');
    else if (produccion && codigos?.has(valor.slice(valor.startsWith('@') ? 2 : 1,-1)))
      revisarCodigo(archivo,texto,valor,posicion,marcar);
    if (produccion && /^@?"(?:[tsup]:|\s*\*)/.test(valor)) clavesYHorarios.push({valor,posicion});
    if (produccion && /^"(?:[CcPp]\d*|[NnFf]\d+|(?:yyyy-MM-dd|dd\/MM\/yyyy|MM\/dd\/yyyy|HH:mm)(?:[ T:0-9Hms]*)?)"$/.test(valor))
      formatos.push({valor,posicion});
    if (/^"(?:SoftDelete|Tenant|Public|Parties)"$/.test(valor)) return valor;
    if (/AuditEntries|jsonb_array_elements|jsonb_each_text/i.test(valor)) sql.push({valor, posicion});
    return '"' + ocultar(valor.slice(1,-1)) + '"';
  });

  if (configuracion) return hallazgos;
  if (prueba) {
    revisarPruebas(archivo,codigo,buscar,marcar);
    return hallazgos;
  }
  if (codigo.includes('IncludeErrorDetail'))
    buscar(/\bIncludeErrorDetail\s*=(?!=)\s*true\b/g,'logs',detalle);
  if (/AuditEntr/.test(codigo) || sql.length) auditoria(archivo, codigo, sql, marcar, buscar);
  if (codigo.includes('IgnoreQueryFilters')) multitenancy(archivo, codigo, marcar);
  if (/SaveChanges|ExecuteUpdate|ExecuteDelete|BeginTransaction/.test(codigo)) guardado(archivo, codigo, marcar, buscar);
  revisarHttp(archivo, codigo, buscar, marcar, texto);
  revisarOperaciones(archivo, codigo, sql, buscar, marcar);
  if (produccion) {
    for (const {valor,posicion} of clavesYHorarios) revisarLiteral(archivo,valor,posicion,codigo,marcar);
    revisarReplicas(archivo,codigo,buscar);
    for (const {valor,posicion} of formatos) revisarFormato(archivo,valor,posicion,codigo,marcar);
    revisarValores(archivo,codigo,buscar,marcar);
    revisarContactos(archivo,codigo,buscar,marcar);
    revisarTextos(archivo,codigo,buscar,marcar);
    revisarListados(archivo,codigo,buscar,marcar,crecientes);
    revisarArquitectura(archivo,codigo,buscar,marcar);
    revisarModulos(archivo,codigo,buscar,marcar,texto);
  }
  return hallazgos;
}

function auditoria(archivo, codigo, sql, marcar, buscar) {
  function enBorrado(posicion) {
    if (archivo !== vinculos) return false;
    const antes = codigo.slice(0, posicion);
    const inicio = antes.lastIndexOf('private async Task AuditAsync(');
    if (inicio < 0) return false;
    const cuerpo = antes.slice(inicio);
    return cuerpo.split('{').length > cuerpo.split('}').length;
  }

  function insertaBorrado(valor, posicion, m) {
    if (!/^INSERT/i.test(m[1]) || !enBorrado(posicion)) return false;
    const fabrica = /var\s+entry\s*=\s*AuditEntry\.Create\([^;]*AuditAction\.Deleted\s*,\s*nameof\(WhatsAppConversationLink\)[^;]*;\s*await\s+context\.Database\.ExecuteSqlAsync\(\s*\$$/;
    return fabrica.test(codigo.slice(0,posicion)) && /\bVALUES\s*\(\s*\{entry\./i.test(valor.slice(m.index))
      && !/AuditEntries/i.test(valor.slice(0,m.index));
  }

  const usarAuditoria = 'Registrá el cambio por el interceptor o por IAuditLog.Record dentro de la transacción.';
  for (const {valor, posicion} of sql) {
    const escritura = /\b(INSERT\s+INTO|UPDATE|DELETE\s+FROM|TRUNCATE(?:\s+TABLE)?)\s+(?:tenant\s*\.\s*)?AuditEntries\b/gi;
    for (const m of valor.replace(/["\\]/g, ' ').matchAll(escritura)) {
      const punto = posicion + m.index;
      if (insertaBorrado(valor, posicion, m)) continue;
      const ejecuta = /\bExecuteSql(?:Raw|Interpolated)?(?:Async)?\s*\(\s*\$*$/.test(codigo.slice(0,posicion));
      const sentencia = valor.slice(m.index).split(';',1)[0];
      marcar(punto, sentencia.length, 'auditoria', usarAuditoria, !ejecuta);
    }
  }
  buscar(/\b(?:AuditEntries|Set\s*<\s*AuditEntry\s*>\s*\(\s*\))\s*\.\s*(?:Add|AddRange|Update|UpdateRange|Remove|RemoveRange|ExecuteDelete|ExecuteUpdate)(?:Async)?\s*\(/g,
    'auditoria', usarAuditoria);
  if (!escritores.has(archivo)) {
    for (const m of codigo.matchAll(/\bAuditEntry\s*\.\s*Create\s*\(/g)) {
      if (enBorrado(m.index) && /^[^;]*AuditAction\.Deleted\s*,\s*nameof\(WhatsAppConversationLink\)/.test(codigo.slice(m.index))) continue;
      const agrega = /\bAdd(?:Async)?\s*\(\s*$/.test(codigo.slice(0,m.index));
      marcar(m.index, m[0].length, 'auditoria', usarAuditoria, !agrega);
    }
  }
}

function multitenancy(archivo, codigo, marcar) {
  const login = archivo === persistencia+'Repositories/LoginInvitationRepository.cs';
  for (const m of codigo.matchAll(/\bIgnoreQueryFilters\s*\(([^;]*?)\)/g)) {
    const argumento = m[1].replace(/\s+/g,'');
    const lista = argumento.match(/^(?:\[(.*)\]|new(?:string)?\[\]\{(.*)\})$/);
    const filtros = lista ? (lista[1] ?? lista[2]).replace(/,$/,'').split(',') : [];
    if (filtros.length && filtros.every(f => f === (login ? '"Tenant"' : '"SoftDelete"'))) continue;
    const variable = argumento !== '' && (!lista || filtros.some(f => f && !/^"[^"]*"$/.test(f)));
    marcar(m.index, m[0].length, 'multitenancy',
      'Conservá los filtros de aislamiento. Usá la lista literal permitida por QueryFilterBypassTests.', variable);
  }
}

function guardado(archivo, codigo, marcar, buscar) {
  if (archivo !== persistencia+'UnitOfWork.cs') {
    buscar(/\.\s*BeginTransaction(?:Async)?\s*\(/g, 'guardado',
      'Comprobá que TransactionBoundaryTests permita abrir la transacción en esta clase.', true);
    for (const m of codigo.matchAll(/\.\s*SaveChanges(?:Async)?\s*\(/g)) {
      if (archivo === persistencia+'ApplicationDbContext.cs' && /\bbase$/.test(codigo.slice(0,m.index))) continue;
      marcar(m.index, m[0].length, 'guardado', 'Guardá mediante IUnitOfWork.ExecuteInTransactionAsync.');
    }
  }
  buscar(/\.\s*(?:ExecuteUpdate|ExecuteDelete)(?:Async)?\s*\(/g, 'guardado',
    'Revisá la excepción en TransactionBoundaryTests y que se conserven la auditoría y la transacción.', true);
}
