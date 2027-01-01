import { appendFile } from 'node:fs/promises';
import { pathToFileURL } from 'node:url';
import { git } from '../comun/git.mjs';
import { esConfiguracion, inspeccionar } from './reglas.mjs';
import { esDocumento, revisarDocumento, revisarDestinos } from './documentacion.mjs';
import { detectorDeCopias } from './duplicacion.mjs';
import { esControlador } from './http.mjs';
import { revisarPlantillas } from './modulos.mjs';
import { esRecurso, leerRecurso, revisarRecursos } from './recursos.mjs';
import { lectorDeCodigos, lectorDeCrecimiento } from './listados.mjs';
import { revisarResumen } from './resumen.mjs';
import { revisarPiezas } from './comunes.mjs';
import { revisarPuertas } from './puertas.mjs';
import { revisarImagen } from './imagenes.mjs';
import { PLAN } from '../alinear-etapas/etapas.mjs';
import { esPlan } from '../comun/planes.mjs';
import { estadosDeHijos, faltantes, planesEnHoja } from '../alinear-etapas/entregas.mjs';
import { revisarPremisas } from './premisas.mjs';

function esFuente(archivo) {
  return /^(?:src|tests)\/.*\.cs$/.test(archivo) && !/\/(?:Migrations|bin|obj)\//.test(archivo);
}

const protecciones = [
  [/\bOperationLog\s*\.\s*Run(?:Quiet)?(?:Value)?Async\b/, 'logs', 'Al retirar OperationLog, verificá que el método siga cubierto, incluso si delega en uno privado.'],
  [/^[+-]\s*\[(?:[^\n]*[,\[])?\s*RateLimit(?:Attribute)?\s*\(/, 'cuotas', 'Verificá qué perfil de cuota protege la ruta tras retirar RateLimit.'],
  [/\buint\s*\??\s+Version\b|\[\s*ResponseVersion(?:Attribute)?\s*\(/, 'concurrencia', 'Verificá la versión de entrada y de salida con VersionedContractTests.'],
  [/\[\s*Has(?:Any|Company|Platform)?Permission(?:Attribute)?\s*\(/, 'permisos', 'Confirmá qué permiso protege ahora la ruta y probá el rechazo sin permiso.'],
  [/\[\s*NotAudited\s*\]/, 'auditoria', 'Al quitar NotAudited, comprobá que el historial no exponga datos sensibles.'],
  [/\.\s*RequireTransaction\s*\(/, 'guardado', 'Comprobá que la operación siga exigiendo una transacción.'],
];
const marcasController = [
  ['rutaModulo', /(?:\[|,)\s*(?:[\w.]+\.)?(?:FeatureGate|InstalledModuleRoute)(?:Attribute)?\s*\(/],
  ['Idempotent', /(?:\[|,)\s*Idempotent(?:Attribute)?\b/],
  ['IdempotencyDurable', /(?:\[|,)\s*IdempotencyDurable(?:Attribute)?\b/],
];

// Los tickets ya tienen el texto y un diff -U0. El hook reconstruye el texto del índice
// desde el propio parche, sin leer archivos del directorio de trabajo ni lanzar Git por archivo.
export function revisarArchivo(archivo, texto, diff, codigos, copias = detectorDeCopias(), crecientes) {
  const configuracion = esConfiguracion(archivo);
  if (!esFuente(archivo) && !configuracion) return [];
  const nuevas = new Set(), bajas = new Set();
  const prueba = archivo.startsWith('tests/');
  if (prueba && !/\b(?:Skip|Moq|NSubstitute|FluentAssertions|Sleep|UtcNow|Now|Today|None|ConsumerCountAsync|DoesNotContain|ReleasedAtUtc)\b|\basync\s+void\b/.test(texto)) return [];
  const retiros = new Map();
  const avisos = [];
  let bloque;
  const plantillas = archivo.endsWith('.Infrastructure/Modules/WhatsApp/WhatsAppTemplateCatalog.cs');
  function cerrarBloque() {
    if (plantillas && bloque && !prueba) revisarPlantillas(archivo,bloque,avisos);
    if (configuracion || prueba || !bloque?.quita.length) {
      bloque = null;
      return;
    }
    const retiradas = patron => bloque.quita.filter(l=>patron.test(l)).length - bloque.suma.filter(l=>patron.test(l)).length;
    const accionesQuitadas = Math.min(retiradas(/\[\s*Http(?:Get|Post|Put|Delete|Patch|Head|Options)\b/), retiradas(/\bpublic\s+.*\(/));
    if (accionesQuitadas <= 0 && esControlador(archivo)) {
      for (const [marca, patron] of marcasController) {
        if (retiradas(patron) > 0) {
          if (!retiros.has(marca)) retiros.set(marca, new Set());
          retiros.get(marca).add(bloque.linea);
        }
      }
    }
    for (const [patron,tipo,real] of protecciones) {
      if (tipo === 'logs' && (!/\.Application\/.*Services\//.test(archivo) || retiradas(/\bpublic\s+.*\(/) > 0)) continue;
      if (tipo === 'cuotas' && !/\.Api\//.test(archivo)) continue;
      if (tipo === 'concurrencia' && !esControlador(archivo) && !/\.Api\/.*Contracts\//.test(archivo)) continue;
      const cantidad = retiradas(patron);
      if (cantidad <= 0) continue;
      if (tipo === 'concurrencia' && bloque.quita.some(l => {
        const contrato = /\brecord\s+(\w+)\s*\(.*\buint\s*\??\s+Version\b.*\)\s*;/.exec(l);
        return contrato && !bloque.suma.some(n => n.includes(contrato[1]));
      })) continue;
      // Una acción retirada completa también pierde sus atributos.
      if (['permisos','concurrencia','cuotas'].includes(tipo) && accionesQuitadas >= cantidad) continue;
      avisos.push({archivo, linea:bloque.linea, tipo, real, aviso:true});
    }
    bloque = null;
  }
  let linea = 0;
  for (const fila of diff.split(/\r?\n/)) {
    const inicio = fila.match(/^@@ -[\d,]+ \+(\d+)(?:,(\d+))? @@/);
    if (inicio) {
      cerrarBloque();
      linea = Number(inicio[1]) + (inicio[2] === '0' ? 1 : 0);
    } else if (linea && /^[+-]/.test(fila)) {
      bloque ??= {linea, suma:[], quita:[]};
      if (fila.startsWith('+')) {
        if (plantillas || !/^\+\s*\/\//.test(fila)) bloque.suma.push(fila);
        nuevas.add(linea++);
      } else {
        if (!/^-\s*\/\//.test(fila)) bloque.quita.push(fila);
        bajas.add(linea);
      }
    } else if (linea && fila.startsWith(' ')) {
      cerrarBloque();
      linea++;
    }
  }
  cerrarBloque();
  const controles = inspeccionar(archivo, texto, (desde, hasta, retiro) => {
    if (retiro) {
      for (const n of retiros.get(retiro) ?? []) if (n >= desde && n <= hasta) return n;
      return 0;
    }
    if (!diff) return desde; // archivo nuevo de un ticket
    for (let n = desde; n <= hasta; n++)
      if (nuevas.has(n) || (n > desde && bajas.has(n))) return n;
    return 0;
  },codigos,crecientes);
  return prueba || configuracion ? controles : [...controles, ...avisos, ...copias(archivo,texto,diff ? nuevas : null)];
}

// Solo la ruta de una salida nueva. No abrimos adjuntos, informes ni logs para clasificarla.
export function revisarSalida(archivo) {
  if (!archivo.startsWith('docs/manual/') && !/\.(?:cs|csproj|resx|mjs)$/i.test(archivo) &&
      /(?:\.(?:log|binlog|trx)$|(?:^|\/)(?:TestResults|evidencias?|recibos|logs)\/)/i.test(archivo))
    return [{archivo,linea:1,tipo:'documentacion',aviso:true,
      real:'Si es una salida de ejecución, dejala en .local/ y prepará solo las fuentes.'}];
  return [];
}

// Si solo se toca la hoja, informar los retiros nuevos sin repetir deudas anteriores.
async function revisarEntregas(raiz,revision,cambios) {
  const hoja = cambios.find(c=>c.archivo===PLAN);
  const planes = new Map(cambios.filter(c=>esPlan(c.archivo)).map(c=>[c.archivo,c.despues]));
  if (!hoja && !planes.size) return [];
  const texto = hoja?.despues ?? await leerRecurso(raiz,revision,PLAN);
  const leer = ruta=>leerRecurso(raiz,revision,ruta);
  const avisos = [];
  for (const [archivo,plan] of planes)
    avisos.push(...faltantes(archivo,plan,texto,await estadosDeHijos(archivo,plan,leer)));
  if (hoja?.antes) for (const archivo of new Set(planesEnHoja(hoja.antes+'\n'+texto))) {
    if (planes.has(archivo)) continue;
    const plan = await leer(archivo);
    const hijos = await estadosDeHijos(archivo,plan,leer);
    const previos = new Set(faltantes(archivo,plan,hoja.antes,hijos).map(a=>a.real));
    avisos.push(...faltantes(archivo,plan,texto,hijos).filter(a=>!previos.has(a.real)));
  }
  return avisos;
}

export async function controlar(raiz, revisiones = ['--cached']) {
  const altas = (await git(raiz,['diff','--no-renames','--name-only','-z','--diff-filter=A',...revisiones,'--'])).split('\0');
  const diff = await git(raiz, ['diff','--no-color','--no-ext-diff','--no-textconv','--find-renames',
    '--src-prefix=a/','--dst-prefix=b/','--diff-filter=ACDMR','-U9999999', ...revisiones,
    '--','src/*.cs','src/*.resx','tests/*.cs','docs/*.md','docs/*.mdx',':(icase,glob)**/appsettings*.json',':(exclude)**/Migrations/**']);
  const salida = altas.flatMap(revisarSalida), recursos = [], documentos = [], cambios = [];
  salida.push(...await revisarPiezas(raiz,revisiones,altas));
  salida.push(...await revisarPuertas(raiz,revisiones));
  const indice = revisiones.includes('--cached');
  const base = indice ? 'HEAD' : revisiones[0];
  const destino = indice ? '' : revisiones.at(-1);
  const codigos = lectorDeCodigos(raiz,destino);
  const crecimiento = lectorDeCrecimiento(raiz,destino);
  const copias = detectorDeCopias();
  for (const parche of diff.split(/^diff --git /m)) {
    const anterior = /^(?:--- a\/|rename from )([^\r\n\t]+)/m.exec(parche)?.[1];
    const ruta = /^(?:\+\+\+ b\/|rename to )([^\r\n\t]+)/m.exec(parche)?.[1];
    const inicio = parche.indexOf('\n@@ ');
    const filas = inicio < 0 ? [] : parche.slice(inicio).split(/\r?\n/).slice(2);
    const version = signo => filas.filter(l => l.startsWith(signo) || l.startsWith(' ')).map(l => l.slice(1)).join('\n');
    if (anterior?.endsWith('/plan.md') && anterior!==ruta)
      cambios.push({archivo:anterior,antes:await leerRecurso(raiz,base,anterior),despues:''});
    if (ruta && filas.length && (ruta==='docs/despliegue/base-de-datos.md' ||
        (ruta.endsWith('.cs') && (ruta.endsWith('/AppHost.cs') || parche.includes('postgres')))))
      salida.push(...revisarImagen(ruta,version('+')));
    if (esDocumento(ruta)) {
      const despues = filas.length ? version('+')+'\n' : await leerRecurso(raiz,destino,ruta);
      const antes = anterior === ruta ? version('-')+'\n' : null;
      cambios.push({archivo:ruta,antes,despues});
      const {salida:formato,nuevos} = revisarDocumento(ruta,antes,despues);
      salida.push(...formato);
      if (nuevos.length) documentos.push({archivo:ruta,despues,nuevos});
    }
    if (esRecurso(anterior) && anterior !== ruta)
      recursos.push({archivo:anterior,antes:filas.length ? version('-') : await leerRecurso(raiz,base,anterior),despues:''});
    if (esRecurso(ruta))
      recursos.push({archivo:ruta,antes:anterior === ruta ? version('-') : '',
        despues:filas.length ? version('+') : await leerRecurso(raiz,destino,ruta)});
    if (ruta && (esFuente(ruta) || esConfiguracion(ruta)) && filas.length) {
      const catalogo = ruta.startsWith('src/') && esFuente(ruta) ? await codigos(filas.filter(l => l.startsWith('+')).join('\n')) : undefined;
      const texto = version('+');
      salida.push(...revisarArchivo(ruta,texto,parche,catalogo,copias,await crecimiento(ruta,texto)),
        ...revisarResumen(ruta,texto,anterior !== ruta));
    }
  }
  return salida.concat(await revisarRecursos(raiz,recursos,destino),await revisarDestinos(raiz,destino,documentos),
    await revisarPremisas(raiz,destino,cambios,altas),await revisarEntregas(raiz,destino,cambios));
}

export function describir(h) {
  return (h.aviso ? 'Aviso' : 'Error')+' · '+h.archivo+':'+h.linea+' · '+h.tipo+' · '+h.real+' (docs/rules/'+h.tipo+'.md)';
}

if (process.argv[1] && pathToFileURL(process.argv[1]).href === import.meta.url) {
  const desde = process.argv[2] === '--desde';
  const base = desde ? process.argv[3] : 'HEAD^';
  if (!base || base.startsWith('-')) throw new Error('Indicá la revisión de base después de --desde.');
  const ultimo = desde || process.argv[2] === '--ultimo';
  // tocado.mjs compara con una foto de la carpeta de trabajo, que incluye lo que todavía no se commiteó.
  const hasta = desde && process.argv[4] === '--hasta' ? process.argv[5] : 'HEAD';
  if (!hasta || hasta.startsWith('-')) throw new Error('Indicá la revisión final después de --hasta.');
  const hallazgos = await controlar(process.cwd(), ultimo ? [base,hasta] : undefined);
  const mensajes = hallazgos.map(describir);
  for (const mensaje of mensajes) console.error(mensaje);
  if (ultimo && process.env.GITHUB_STEP_SUMMARY) {
    const detalle = mensajes.length ? mensajes.map(m => '    '+m).join('\n') : 'Sin hallazgos en el cambio.';
    await appendFile(process.env.GITHUB_STEP_SUMMARY, '### Reglas del cambio\n\n'+detalle+'\n');
  }
  if (hallazgos.some(h => !h.aviso)) process.exitCode = 1;
}
