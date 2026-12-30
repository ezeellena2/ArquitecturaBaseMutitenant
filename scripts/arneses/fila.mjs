// Turnos entre procesos del mismo checkout. SQLite de Node solo arbitra la admisión
// y la salida. No hay transacciones abiertas durante las pruebas ni se guardan comandos.
import { mkdirSync, readFileSync, realpathSync } from 'node:fs';
import { basename, dirname, join } from 'node:path';
import { setTimeout as pausa } from 'node:timers/promises';

export const capacidad = { pesada: 1, recorrido: 1, visual: 2, manual: 1, rapida: 4 };
// La captura del manual abre un puerto fijo: usa un lugar visual y no coincide con otra igual.
const compuestos = { exclusiva: ['pesada', 'recorrido'], manual: ['visual', 'manual'] };
const recursos = tipo => compuestos[tipo] ?? [tipo];
const promocion = 120_000;

export function tipoDeComando(comando, solicitado) {
  const cmd = comando.trim().replaceAll('\\', '/');
  // Una cadena corre un paso por vez: ocupa el turno de su paso más pesado.
  const pasos = cmd.split('&&');
  if (pasos.length > 1) {
    const tipos = pasos.map(paso => tipoDeComando(paso));
    if (tipos.every(t => t === 'rapida')) return 'rapida';
    return tipos.every(t => ['rapida', 'pesada'].includes(t)) ? 'pesada' : 'exclusiva';
  }
  if (/[&|;<>\r\n]/.test(cmd)) return 'exclusiva';
  if (/^node (?:\.\/)?scripts\/arneses\/reglas\/indice\.mjs$/.test(cmd)) return 'pesada';
  // Compila y prueba solo lo tocado (tocado.mjs): un par de minutos con un turno pesado, sin frenar los recorridos.
  if (/^node (?:\.\/)?scripts\/tocado\.mjs(?: |$)/.test(cmd)) return / --plan(?: |$)/.test(cmd) ? 'rapida' : 'pesada';
  if (/^node (?:\.\/)?scripts\/recorrido-usuario\.mjs(?: |$)/.test(cmd))
    return /(?:^| )--no-build(?: |$)/.test(cmd) ? 'recorrido' : 'exclusiva';
  if (/^node (?:\.\/)?scripts\/capturas-manual-funciones\.mjs(?: |$)/.test(cmd)) return 'manual';
  if (/^node (?:\.\/)?(?:scripts\/capturar-etapa|visor)\.mjs(?: |$)/.test(cmd)) return 'visual';
  // Tipos y lint del front leen el código y no publican archivos que use otro paso.
  if (/^(?:npm run lint|npx (?:--yes |-y )?(?:oxlint|tsc (?:-b|-p|--noEmit)))(?: |$)/.test(cmd)) return 'rapida';
  if (/^(?:npm (?:run )?test|npx (?:--yes |-y )?vitest run|node --test)(?: |$)/.test(cmd)) {
    const dirigida = /(?:^| )["']?[^ ]+\.(?:test|spec)\.[cm]?[jt]sx?["']?(?: |$)/.test(cmd);
    // Vitest también admite la carpeta de un módulo o de una página, nunca `src` ni `src/modules` enteros.
    const carpeta = !cmd.startsWith('node') && /(?:^| )["']?(?:\.\/)?src(?:\/[^/ "']+){2,}\/?["']?(?: |$)/.test(cmd);
    const amplia = /[?*]|(?:^| )(?:--coverage|["']?(?:\.\/)?src(?:\/[^/. "']+)?\/?["']?)(?: |$)/.test(cmd);
    return (dirigida || carpeta) && !amplia ? 'rapida' : 'pesada';
  }
  if (/^dotnet test /.test(cmd) && /UnitTests\.csproj/.test(cmd) && / --no-build /.test(cmd)
      && / --filter-(?:class|method) [^\s*]+/.test(cmd)) return 'rapida';
  if (/^(?:dotnet (?:build|test|restore|format)|npm (?:ci|run (?:build|contracts:check)))(?: |$)/.test(cmd))
    return 'pesada';
  // Una declaración de captura propia nunca reemplaza la reserva de una orden conocida.
  if (solicitado === 'visual' && /^node (?:-e |[^\s"]+\.[cm]?js(?: |$))/.test(cmd)) return 'visual';
  return 'exclusiva';
}

// Solo estas órdenes completas permiten compartir una pesada. No se deduce el perfil del tipo de carpeta
// ni se aceptan argumentos adicionales que puedan cambiar los proyectos, trabajadores o destinos.
export function perfilPesado(comando, copia) {
  const cmd = comando.trim().replaceAll('\\', '/');
  if (/^ArquitecturaBaseMutitenantFront$/i.test(basename(copia)))
    return /^node (?:\.\/)?scripts\/tocado\.mjs --trabajadores [12]$/.test(cmd) ? 'web' : null;
  if (!/^ArquitecturaBaseMutitenant$/i.test(basename(copia))) return null;
  if (/^dotnet build ArquitecturaBaseMultitenant\.slnx (?:--no-restore -m:[12]|-m:[12] --no-restore)$/.test(cmd)) return 'compilar';
  if (/^dotnet test (?:--no-build )?--project tests\/([\w.]+\.IntegrationTests)\/\1\.csproj (?:--no-build )?-- --filter-(?:class|method) ("?)[\w.]+\2$/.test(cmd)
      && cmd.includes(' --no-build ')) return 'integracion';
  return null;
}

const perfiles = new Set(['web', 'compilar', 'integracion']);
const perfilDe = t => t.tipo === 'pesada' && t.copia && perfiles.has(t.perfil) ? t.perfil : null;

/**
 * Si un comando corre toda la integración del back: una hora con la PC tomada y los demás esperando. Eso va en GitHub, de noche
 * o con `gh workflow run ci.yml`. Las unitarias y las de arquitectura tardan poco y no cuentan.
 */
export function esSuiteEntera(comando) {
  return comando.replaceAll('\\', '/').split('&&').some((paso) => /(?:^|\s)dotnet test(?:\s|$)/.test(paso) && !/\s--filter-/.test(paso)
    && (!/\.csproj/.test(paso) || /\.IntegrationTests\.csproj/.test(paso)));
}

export function copiaDe(dir) {
  const real = realpathSync.native(dir);
  return process.platform === 'win32' ? real.toLowerCase() : real;
}

// El back y el front hermanos forman un entorno. Solo una corrida con la app levantada, o desconocida, usa los dos.
const entorno = copia => /^(?:ArquitecturaBaseMul?titenant(?:Front)?|back|front)$/i.test(basename(copia)) ? dirname(copia) : copia;
const usaLosDos = turno => ['exclusiva', 'recorrido'].includes(turno.tipo);
// Los pasos rápidos de una misma copia solo la leen y pueden acompañar una captura. Otro turno la necesita entera.
const soloLeen = (a, b) => [a.tipo, b.tipo].includes('rapida') && [a.tipo, b.tipo].every(t => ['rapida', 'visual'].includes(t));

function chocan(a, b) {
  if (!a.copia || !b.copia || entorno(a.copia) !== entorno(b.copia)) return false;
  if (perfilDe(a) && perfilDe(b)) return true; // La web contrasta contratos del back hermano.
  return (a.copia === b.copia || usaLosDos(a) || usaLosDos(b)) && !soloLeen(a, b);
}

function prioridad(t, ahora) {
  return t.alta || ahora - t.desde >= promocion ? 0 : 1;
}

// Recorre la fila en orden: primero lo que ya corre, después por prioridad y llegada. Quien espera un recurso
// conserva su lugar. Quien espera a su propia copia no lo reserva, así no frena a las demás.
export function puedeEntrar(turnos, id, ahora, conMargen = false) {
  const fila = [...turnos].sort((a, b) => (a.inicio === null) - (b.inicio === null)
    || prioridad(a, ahora) - prioridad(b, ahora) || a.id - b.id);
  const uso = {};
  const pesadas = new Set();
  const antes = [];
  for (const turno of fila) {
    const libre = turno.inicio !== null || !antes.some(t => chocan(t, turno));
    const pide = recursos(turno.tipo);
    const perfil = perfilDe(turno);
    // Una pesada sin perfil (incluido el lanzador anterior) reserva toda la capacidad pesada.
    // Dos solicitudes del mismo perfil en espera no consumen el lugar de uno distinto.
    if (turno.id === id) {
      const comparte = conMargen && perfil && pesadas.size === 1 && !pesadas.has(null) && !pesadas.has(perfil);
      return libre && pide.every(r => (r === 'pesada' && comparte) || (uso[r] ?? 0) < capacidad[r]);
    }
    if (libre) for (const r of pide) {
      if (r === 'pesada') pesadas.add(perfil);
      uso[r] = (uso[r] ?? 0) + 1;
    }
    antes.push(turno);
  }
  return false;
}

export function vivo(pid) {
  try { process.kill(pid, 0); return true; }
  catch (e) { return e.code === 'EPERM'; }
}

// Durante una actualización todavía puede haber un proceso del carril viejo.
// Si hay un dueño antiguo, no sabemos si está usando Aspire o compilando.
function anterior(main, filas) {
  try {
    const { pid, desde } = JSON.parse(readFileSync(join(main,'.local','copias','.candado-pesada','dueno.json'),'utf8'));
    if (filas.some(t => t.pid === pid && t.inicio && recursos(t.tipo).includes('pesada')) || !vivo(pid)) return [];
    return [{ id:0, pid, desde:Date.parse(desde), inicio:Date.parse(desde), tipo:'exclusiva', copia:'carril anterior' }];
  } catch (e) {
    if (e.code === 'ENOENT' || e instanceof SyntaxError) return [];
    throw e;
  }
}

function abrir(main) {
  const dir = join(main, '.local', 'copias');
  mkdirSync(dir, { recursive: true });
  const { DatabaseSync } = process.getBuiltinModule('node:sqlite');
  const db = new DatabaseSync(join(dir, '.turnos.sqlite'), { timeout: 5000 });
  try {
    db.exec('CREATE TABLE IF NOT EXISTS turnos (id INTEGER PRIMARY KEY AUTOINCREMENT, pid INTEGER, hijo INTEGER, tipo TEXT, copia TEXT, alta INTEGER, desde INTEGER, inicio INTEGER)');
    // El lanzador anterior sigue leyendo e insertando «pesada» sin cambiar su tabla ni sus identificadores.
    db.exec('CREATE TABLE IF NOT EXISTS perfiles (id INTEGER PRIMARY KEY REFERENCES turnos(id) ON DELETE CASCADE, perfil TEXT NOT NULL)');
    return db;
  } catch (err) { db.close(); throw err; }
}

function transaccion(db, fn) {
  db.exec('BEGIN IMMEDIATE');
  try {
    const filas = db.prepare('SELECT t.*, p.perfil FROM turnos t LEFT JOIN perfiles p ON p.id=t.id ORDER BY t.id').all();
    const vigentes = filas.filter(t => {
      if (vivo(t.pid) || (t.hijo && vivo(t.hijo))) return true;
      db.prepare('DELETE FROM turnos WHERE id=?').run(t.id);
      return false;
    });
    const resultado = fn(vigentes);
    db.exec('COMMIT');
    return resultado;
  } catch (err) { db.exec('ROLLBACK'); throw err; }
}

export function estadoFila(main) {
  const db = abrir(main);
  try { return transaccion(db, filas => [...anterior(main,filas), ...filas]); }
  finally { db.close(); }
}

export async function conTurno(main, tipo, trabajo, {
  copia = '', perfil = null, margen = () => false, alta = false, esperaMaxima = 3 * 3600_000, cadaCuanto = 350, avisar = () => {},
} = {}) {
  if (!['exclusiva', ...Object.keys(capacidad)].includes(tipo)) throw Error('Tipo de fila desconocido');
  const db = abrir(main);
  const desde = Date.now();
  let id;
  try {
    id = db.prepare('INSERT INTO turnos(pid,tipo,copia,alta,desde) VALUES(?,?,?,?,?)')
      .run(process.pid, tipo, copia, Number(alta), desde).lastInsertRowid;
    if (perfilDe({ tipo, copia, perfil }))
      db.prepare('INSERT INTO perfiles(id,perfil) VALUES(?,?)').run(id, perfil);
    let aviso = 0;
    let compatible = null;
    let proximaMuestra = 0;
    let motivo = '';
    const etiqueta = 'Turno '+id+' (pesada '+perfil+')';
    for (;;) {
      // Solo mide el próximo candidato a compartir. Si el otro terminó, el primer lugar no exige muestra.
      let medido = null;
      if (compatible !== null && Date.now() >= proximaMuestra) {
        if (await margen(m => { motivo = m; })) medido = compatible;
        else proximaMuestra = Date.now() + 3000;
      }
      compatible = null;
      const entra = transaccion(db, filas => {
        const ahora = Date.now();
        if (ahora - desde >= esperaMaxima) throw Error('Se agotó la espera del turno '+id+' ('+tipo+').');
        const turnos = [...anterior(main,filas), ...filas];
        const activo = perfil && turnos.find(t => t.inicio !== null && perfilDe(t));
        if (!puedeEntrar(turnos, id, ahora, activo && activo.id === medido)) {
          if (activo && puedeEntrar(turnos, id, ahora, true)) compatible = activo.id;
          else motivo = 'reserva previa o recurso ocupado';
          return false;
        }
        db.prepare('UPDATE turnos SET inicio=? WHERE id=?').run(ahora, id);
        return true;
      });
      if (entra) break;
      if (Date.now() - aviso >= 60_000) {
        aviso = Date.now();
        avisar('Esperando turno '+id+' ('+tipo+'), '+Math.floor((aviso-desde)/1000)+' s. Consultá carril.mjs estado-fila.');
      }
      await pausa(Math.min(cadaCuanto, Math.max(1, desde + esperaMaxima - Date.now())));
    }
    if (perfil) avisar(etiqueta+' · solicitud '+new Date(desde).toISOString()+' · inicio '+new Date().toISOString()
      +(motivo ? ' · espera por '+motivo : ''));
    else if (aviso) avisar('Turno '+id+' ('+tipo+') después de '+Math.floor((Date.now()-desde)/1000)+' s.');
    try { return await trabajo(pid => db.prepare('UPDATE turnos SET hijo=? WHERE id=?').run(pid,id)); }
    finally { if (perfil) avisar(etiqueta+' · fin '+new Date().toISOString()); }
  } finally {
    try { if (id) db.prepare('DELETE FROM turnos WHERE id=?').run(id); }
    finally { db.close(); }
  }
}
