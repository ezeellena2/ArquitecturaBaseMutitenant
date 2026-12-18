import { esControlador } from './http.mjs';
import { argumentos } from './valores.mjs';

const ef = 'persistencia-ef', http = 'api-http', capas = 'capas-y-flujo';

function persistencia(archivo,codigo,buscar,marcar) {
  if (/SqlRaw|SqlQueryRaw/.test(codigo)) {
    const crudo = /\b(?:FromSqlRaw|ExecuteSqlRaw(?:Async)?|SqlQueryRaw)\s*(?:<[^;(){}<>]+>)?\s*\(/g;
    for (const m of codigo.matchAll(crudo)) {
      const inicio = m.index+m[0].length;
      const fin = argumentos(codigo,inicio)?.fin ?? inicio;
      marcar(m.index,fin-m.index,ef,
        'Usá LINQ o FromSql, ExecuteSql o SqlQuery con interpolación para que EF parametrice los valores.');
    }
  }
  if (codigo.includes('Compile'))
    buscar(/\bEF\s*\.\s*Compile(?:Async)?Query\s*[(<]/g,ef,
      'Revisá si la consulta usa conversores que necesitan PersistenceOperation. La consulta compilada omite OperationQueryCompiler.',true);
  if (!archivo.includes('.Application/')) return;
  if (codigo.includes('ConstraintName'))
    buscar(/\bConstraintName\s*(?:==|!=|is\b)\s*@?"/g,ef,
      'Compará la restricción con la constante de UniqueKeys o ForeignKeys compartida con la configuración de EF.');
  if (/\/Interfaces\/Persistence\/I\w+Reader\.cs$/.test(archivo))
    buscar(/\b(?:Value)?Task(?:\s*<[^;(){}]+>)?\s+Get(?![a-z])\w*\s*\(/g,ef,
      'En un reader usá Find, List, Exists o Count según el resultado. Get carga una entidad desde el repositorio.');
}

function contratos(archivo,codigo,buscar,marcar,controlador) {
  if (codigo.includes('Map') && !archivo.includes('.Domain/'))
    buscar(/\bMap(?:Get|Post|Put|Patch|Delete|Methods)\s*\(/g,http,
      'Exponé la ruta de negocio desde un controller. Los endpoints de salud van en ServiceDefaults.');
  if (!archivo.includes('.Api/')) return;
  const instante = 'En el contrato HTTP usá DateTime UTC con sufijo Utc para instantes o DateOnly para fechas civiles.';
  if (archivo.includes('/Contracts/') && codigo.includes('DateTimeOffset')) {
    // Solo propiedades públicas y parámetros posicionales de records. Un conversor puede usar variables locales.
    buscar(/\bpublic\s+(?:required\s+)?[\w.<,? ]*\bDateTimeOffset\b[?>[\]]*\s+\w+\s*(?=\{|=>)/g,http,instante);
    for (const m of codigo.matchAll(/\brecord\s+(?:(?:class|struct)\s+)?\w+\s*\(/g)) {
      const inicio = m.index+m[0].length;
      const lista = argumentos(codigo,inicio);
      if (!lista) continue;
      for (const tipo of codigo.slice(inicio,lista.fin).matchAll(/\bDateTimeOffset\b(?!\s*\.)/g))
        marcar(inicio+tipo.index,tipo[0].length,http,instante);
    }
  }
  if (!controlador) return;
  buscar(/(?:\[|,)\s*(?:[\w.]+\.)?DisableRequestSizeLimit(?:Attribute)?\b/g,http,
    'Conservá el límite del cuerpo o declaralo con RequestSizeLimit. Para archivos agregá RequestFormLimits.');
  if (!/FromBody|FromQuery/.test(codigo)) return;
  buscar(/\[\s*From(?:Body|Query)(?:Attribute)?\s*\]\s*(?:System\.)?DateTimeOffset\b/g,http,instante);
  // El nombre orienta. Solo ControllerInputContractTests conoce el ensamblado y el namespace del tipo.
  buscar(/\[\s*From(?:Body|Query)(?:Attribute)?\s*\]\s*(?:[\w.]+\.)?\w+(?<!Http)Request\b/g,http,
    'Verificá que la entrada sea un contrato de Api/Contracts o del módulo. Mapealo al pedido de Application en el controller.',true);
}

function dependencias(archivo,codigo,buscar,marcar,controlador) {
  const capa = /\.(Domain|Application|Infrastructure|Api)\//.exec(archivo)[1];
  if (codigo.includes('using')) {
    const imports = /\busing\s+(?:static\s+|\w+\s*=\s*)?(?:global::)?([\w.]+)\s*;/g;
    for (const m of codigo.matchAll(imports)) {
      const destino = m[1];
      const interna = /^ArquitecturaBaseMultitenant\.(Api|Infrastructure|Application)\b/.exec(destino)?.[1];
      const prohibida = interna && interna !== capa && (
        interna === 'Api' || capa === 'Domain' ||
        (interna === 'Infrastructure' && !archivo.endsWith('.Api/Program.cs')));
      const framework = (capa === 'Domain' || capa === 'Application') &&
        /^(?:Microsoft\.(?:EntityFrameworkCore|AspNetCore)|Npgsql)\b/.test(destino);
      if (prohibida || framework)
        marcar(m.index,m[0].length,capas,'Revisá la dirección de la dependencia. Definí el puerto en Application, implementalo en Infrastructure y componé en Program.cs.');
      else if (/^(?:MediatR|AutoMapper|Scrutor)\b/.test(destino))
        marcar(m.index,m[0].length,capas,'Usá servicios, mapeos y registro de dependencias explícitos.');
    }
  }
  if (controlador)
    buscar(/\b(?:I\w+(?:Reader|Repository)|IUnitOfWork|ApplicationDbContext|DbContext)\s+\w+/g,capas,
      'Inyectá la interfaz del servicio en el controller. El acceso a persistencia se coordina desde Application.');
  if (codigo.includes('Repository'))
    buscar(/\b(?:class|interface|record)\s+(?:I?(?:Repository|GenericRepository|RepositoryBase|BaseRepository)\b|\w+Repository\s*<)/g,capas,
      'Definí un repositorio específico por agregado, como IRoleRepository.');
}

export function revisarArquitectura(archivo,codigo,buscar,marcar) {
  if (archivo.includes('.Application/'))
    buscar(/[:,]\s*(?:IReadCapabilitySource|IAssistantAction(?:Save|Preparation|WithoutFields)?Source|IReportDatasetSource)\b(?=\s*(?:[,;{]|where\s+\w+\s*:|$))/g,capas,
      'Revisá el contexto del Asistente y su matriz de identidad por canal. Probá voz y texto, alcance por empresa, permisos revocados y alta sin modificar el agente.',true);
  const controlador = esControlador(archivo);
  persistencia(archivo,codigo,buscar,marcar);
  contratos(archivo,codigo,buscar,marcar,controlador);
  dependencias(archivo,codigo,buscar,marcar,controlador);
}
