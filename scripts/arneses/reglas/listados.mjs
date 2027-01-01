import { git } from '../comun/git.mjs';
import { esControlador } from './http.mjs';
import { finDeclaracion } from './operaciones.mjs';
import { argumentos } from './valores.mjs';

const pagina = 'paginado-y-busqueda', referencia = 'datos-de-referencia', archivos = 'archivos';
const infra = 'src/ArquitecturaBaseMultitenant.Infrastructure/';
const semilla = infra+'Persistence/Seed/ReferenceData/';

const terminal = /\b(?:To(?:Array|List|Dictionary|HashSet|PagedResult)|(?:Long)?Count)(?:Async)?\s*\(/;

// Un grep por revisión, solo ante una posible lectura. La marca sigue en Domain y el
// nombre de la propiedad en el contexto. No inferimos plurales ni mantenemos otra lista.
export function lectorDeCrecimiento(raiz,revision) {
  let indice;
  return async (archivo,texto) => {
    if (!/^src\/[^/]+\.Infrastructure\//.test(archivo) || !terminal.test(texto)) return;
    if (indice) return indice;
    const tipos = new Set(), propiedades = new Map();
    let fuente;
    try {
      fuente = await git(raiz,['grep','-h','-E','-B','4','-e','IGrowsWithoutBound|DbSet[[:space:]]*<',
        revision || '--cached','--','src/*.Domain/*.cs','src/*.Infrastructure/*DbContext.cs']);
    } catch (error) {
      if (error.code !== 1) throw error;
      fuente = '';
    }
    for (const m of fuente.matchAll(/^[ \t]*(?:(?:public|internal|sealed|abstract|partial)\s+)*class\s+(\w+)\s*:[^;{}/-]*\bIGrowsWithoutBound\b/gm))
      tipos.add(m[1]);
    for (const m of fuente.matchAll(/^[ \t]*(?:public|internal)\s+DbSet\s*<\s*(?:\w+\.)*(\w+)\s*>\s+(\w+)/gm))
      if (tipos.has(m[1])) propiedades.set(m[2],m[1]);
    indice = {tipos,propiedades};
    return indice;
  };
}

// Seguimos solo la cadena exterior conocida. Un Take de una colección hija no
// limita al padre. Las expresiones compuestas quedan para el SQL registrado.
function revisarCrecimiento(codigo,marcar,{tipos,propiedades}) {
  const origen = /\b(?:\w+\s*\.\s*Set\s*<\s*(?:\w+\.)*(\w+)\s*>\s*\(\s*\)|_?(?:context|db|dbContext|ctx)\s*\.\s*(\w+))(?=\s*\.)/g;
  const paso = /\s*\.\s*(\w+)\s*\(/y;
  for (const raiz of codigo.matchAll(origen)) {
    const tipo = raiz[1] ?? propiedades.get(raiz[2]);
    if (!tipos.has(tipo)) continue;
    let fin = raiz.index+raiz[0].length, filtro = false, salto = false;
    while (fin < codigo.length) {
      paso.lastIndex = fin;
      const llamada = paso.exec(codigo);
      if (!llamada) break;
      const operacion = llamada[1], lista = argumentos(codigo,paso.lastIndex);
      if (!lista) break;
      fin = lista.fin;
      const primero = lista.args[0];
      if (operacion === 'Take') {
        if (!salto) break;
      } else if (operacion === 'Skip') {
        salto ||= primero !== '0';
      } else if (operacion === 'Where') {
        const condicion = primero.replace(/^\w+\s*=>\s*(?:\w+\.TenantId\s*==\s*[\w.]+\s*&&\s*)?/,'');
        if (/^(?:\w+\.Id\s*==\s*[\w.]+|[\w.]+\.Contains\(\w+\.Id\))$/.test(condicion)) break;
        filtro ||= !/^\w+\.TenantId\s*==\s*[\w.]+$/.test(condicion);
      } else if (terminal.test(llamada[0])) {
        const conteo = operacion.includes('Count');
        filtro ||= conteo && (primero.includes('=>') || lista.args.length > 1 || !operacion.endsWith('Async') && !!primero);
        const accion = salto || operacion === 'ToPagedResultAsync' ? 'paginar por desplazamiento'
          : conteo ? 'calcular el total' : 'materializar la consulta';
        marcar(raiz.index, fin-raiz.index, 'ciclo-de-vida',
          tipo+' crece sin límite. Antes de '+accion+', usá cursor o un lote con Take en la base. Verificá el SQL y el alcance del filtro.',filtro);
        break;
      } else if (!/^(?:AsNoTracking(?:WithIdentityResolution)?|AsQueryable|OrderBy(?:Descending)?|ThenBy(?:Descending)?|Select|ApplySort|TagWith)$/.test(operacion)) break;
    }
  }
}

// Una consulta Git por cambio como máximo. Solo se piden códigos, sin generar
// catálogos y sin aceptar los datos sin preparar del directorio de trabajo.
export function lectorDeCodigos(raiz,revision) {
  let indice;
  return async agregado => {
    if (!/"(?:[A-Z]{2,3}|[a-z]{2,3}-[A-Z]{2}|[A-Za-z_]+\/[\w/+.-]+)"/.test(agregado)) return;
    if (indice) return indice;
    const rutas = ['countries','currencies','time-zones','cultures'].map(n=>semilla+n+'.json');
    const patron = '"(Code|Id)"[[:space:]]*:[[:space:]]*"[^"]+"';
    try {
      const texto = await git(raiz,['grep','-h','-o','-E','-e',patron,revision || '--cached','--',...rutas]);
      indice = new Set([...texto.matchAll(/"(?:Code|Id)"\s*:\s*"([^"]+)"/g)].map(m=>m[1]));
    } catch (error) {
      if (error.code !== 1) throw error;
      indice = new Set(); // el corte no contiene estos catálogos
    }
    return indice;
  };
}

export function revisarCodigo(archivo,texto,valor,posicion,marcar) {
  if (archivo === infra+'Persistence/DatabaseBootstrapExtensions.cs' || archivo === infra+'Modules/WhatsApp/WhatsAppOptions.cs') {
    const fin = texto.indexOf('\n',posicion);
    const linea = texto.slice(texto.lastIndexOf('\n',posicion)+1,fin < 0 ? texto.length : fin).trim();
    if (archivo.endsWith('/DatabaseBootstrapExtensions.cs') && linea === 'internal const string DatabaseIcuLocale = "es-AR";') return;
    if (archivo.endsWith('/WhatsAppOptions.cs') && linea === 'public string[] AllowedCountries { get; set; } = ["AR"];') return;
  }
  marcar(posicion,valor.length,referencia,'Consultá el catálogo de referencia. Para un dato nuevo verificá también que esté habilitado.');
}

function paginado(codigo,buscar,marcar) {
  if (/Skip|PagedResult/.test(codigo)) {
    buscar(/\.\s*Skip\s*\(\s*\(\s*(\w+)\s*\.\s*Page\s*-\s*1\s*\)\s*\*\s*\1\s*\.\s*PageSize\s*\)\s*\.\s*Take\s*\(\s*\1\s*\.\s*PageSize\s*\)/g,
      pagina,'Usá ToPagedResultAsync para paginar la consulta con un orden estable y conservar el total.');
    buscar(/\bnew\s+PagedResult\s*<[^;{}<>]+>\s*\(/g,pagina,
      'Si armás una página manualmente, verificá el total fuera de rango. Preferí ToPagedResultAsync, Map o WithItems.',true);
  }
  const mensaje = 'Si es una búsqueda de texto, usá ApplySearch para tratar acentos y comodines. Revisá el índice con SearchIndexTests.';
  buscar(/\.\s*Contains\s*\(\s*(?:\w+\s*\.\s*)?[Ss]earch\b/g,pagina,mensaje,true);
  // La sobrecarga con escape explícito también se usa para verificar nombres exactos.
  for (const m of codigo.matchAll(/\bEF\s*\.\s*Functions\s*\.\s*I?Like\s*\(/g)) {
    const llamada = argumentos(codigo,m.index+m[0].length);
    if (llamada?.args.length === 2) marcar(m.index,llamada.fin-m.index,pagina,mensaje,true);
  }
}

const limpieza = 'Si el archivo es de StoredFiles, liberá el vínculo en la transacción del dueño y dejá el borrado a la cola del núcleo.';

function revisarEntidades(archivo,codigo,marcar) {
  if (!/(?:Storage|Thumbnail)Key|File(?:s?Cleanup|Deletion)|Phone(?:Number)?Country|(?:Utc|TimeZone)Offset/.test(codigo)) return;
  for (const clase of codigo.matchAll(/\bclass\s+(\w+)[^;{}]*:\s*(?:[\w.]+\.)?Entity\b/g)) {
    const nombre = clase[1];
    const cuerpo = codigo.slice(clase.index,finDeclaracion(codigo,clase.index));
    // Una propiedad calculada, el país de residencia y los datos de entrada son independientes.
    const propiedad = /\b(?:public|private|internal|protected)\s+(?:(?:required|virtual|override|new|sealed)\s+)*[\w.]+\s*\??\s+(\w*(?:Phone(?:Number)?Country(?:Code)?|(?:Utc|TimeZone)Offset(?:Minutes|Hours)?))\b(?=\s*\{\s*get\s*;)/g;
    for (const p of cuerpo.matchAll(propiedad)) {
      if (p[1].includes('Phone'))
        marcar(clase.index+p.index,p[0].length,'telefonos',
          'Si el país solo sirve para interpretar el teléfono, guardá el E.164. Un país de residencia tiene otro propósito.',true);
      else
        marcar(clase.index+p.index,p[0].length,referencia,
          'Para una zona horaria guardá su identificador IANA. Verificá si el desplazamiento pertenece a un hecho histórico.',true);
    }
    if (archivo.includes('.Domain/Files/') || (['AssistantAttachmentBase','AssistantFileCleanup','PlatformAssistantFileCleanup'].includes(nombre)
      && archivo === 'src/ArquitecturaBaseMultitenant.Domain/Assistant/'+nombre+'.cs')) continue;
    if (/(?:Files?Cleanup|PendingFileDeletion|FileDeletionPending)$/.test(nombre))
      marcar(clase.index,clase[0].indexOf(nombre)+nombre.length,archivos,limpieza,true);
    for (const p of cuerpo.matchAll(/\b(?:public|private|internal|protected)\s+(?:(?:required|virtual|override|new|sealed)\s+)*[\w.]+\s*\??\s+(?:StorageKey|ThumbnailKey)\b(?=\s*(?:\{|=>))/g))
      marcar(clase.index+p.index,p[0].length,archivos,
        'Guardá el vínculo por FileId. Las claves del original y la miniatura pertenecen a la entidad de Files.');
  }
}

export function revisarListados(archivo,codigo,buscar,marcar,crecientes) {
  if (crecientes) revisarCrecimiento(codigo,marcar,crecientes);
  buscar(/\benum\s+\w*(?:Currency|Country|TimeZone|Culture|TaxId)\w*\b/gi,referencia,
    'Usá el catálogo en vez de declarar un enum de datos de referencia. Consultá ReferenceDataHardcodeTests.');
  if (/\.Infrastructure\/.*(?:\/Readers\/|\/Repositories\/|Reader\.cs$|Repository\.cs$)/.test(archivo))
    paginado(codigo,buscar,marcar);
  if (archivo.includes('.Domain/')) revisarEntidades(archivo,codigo,marcar);
  if (archivo.includes('.Infrastructure/Modules/'))
    buscar(/\bclass\s+\w*Files?(?:Cleanup|Deletion|Purge)(?:Job|Worker|Service)\b/g,archivos,limpieza,true);
  if (archivo.includes('.Application/'))
    buscar(/\busing\s+(?:static\s+)?(?:\w+\s*=\s*)?(?:SkiaSharp|OpenMcdf)\b/g,archivos,
      'Dejá la inspección de archivos en Infrastructure. Application usa los puertos del núcleo.');
  if (esControlador(archivo))
    buscar(/\b(?:File|PhysicalFile|VirtualFile|FileStreamResult|FileContentResult|PhysicalFileResult)\s*\(/g,archivos,
      'Revisá la entrega HTTP con ToFileResult. Para un archivo guardado usá también IStoredFileService.OpenAsync.',true);
  if (archivo.includes('/Modules/'))
    buscar(/\b_?(?:[Ff]ileStore|store|storage)\s*\.\s*(?:PutAsync\s*\(|DeleteAsync\s*\(\s*(?:\w+\s*\.\s*)*(?:[Ss]torageKey|[Tt]humbnailKey)\b)/g,
      archivos,'Si es un archivo del núcleo, usá IFileIntake para subirlo y StoredFileWriter para liberarlo dentro de la transacción.',true);
}
