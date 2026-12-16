import { esControlador } from './http.mjs';
import { finDeclaracion } from './operaciones.mjs';

// El catálogo declara una plantilla por línea. El estado de aprobación y el
// nombre efectivo dependen de cada instalación y se revisan fuera del repo.
export function revisarPlantillas(archivo,{quita,suma,linea},avisos) {
  const normalizar = fila => fila.slice(1).split('//')[0].replace(/\s/g,'');
  const clave = codigo => /^new\("(\w+)",templates\.\w+,\[/.exec(codigo)?.[1];
  const categoria = codigo => codigo.includes('WhatsAppTemplateCategory.');
  const antes = quita.map(normalizar), despues = suma.map(normalizar);
  const firmas = new Map(antes.map(codigo=>[clave(codigo),codigo]));
  const cambio = despues.findIndex(codigo=>{
    const nombre = clave(codigo);
    return nombre && firmas.has(nombre) && firmas.get(nombre)!==codigo;
  });
  const cambioCategoria = antes.filter(categoria).join('') !== despues.filter(categoria).join('');
  if (cambio < 0 && !cambioCategoria) return;
  const fila = cambio >= 0 ? cambio : Math.max(0,despues.findIndex(categoria));
  avisos.push({archivo,linea:linea+fila,tipo:'modulos',aviso:true,
    real:'Contrastá variables, orden, botón y categoría por idioma con la plantilla aprobada en Meta. Si cambia su contrato, versioná el nombre.'});
}

const habilitados = 'modulos-habilitados';
const puerta = /\bFeatureGate(?:Attribute)?\s*\(/;
const instalada = /\bInstalledModuleRoute(?:Attribute)?\s*\(/;
const falta = 'Declará FeatureGate en el controller o InstalledModuleRoute si es una ruta global del módulo.';

// En Domain los módulos no llevan el segmento Modules. La lista completa se descubre
// sobre los ensamblados en ModuleIsolationTests, sin leer el catálogo desde el hook.
const referencia = /\bArquitecturaBaseMultitenant\.(?:(?:Api|Application|Infrastructure)\.Modules\.(\w+)|Domain\.(Assistant|Forms|Integrations|WhatsApp))\b/g;

function revisarController(modulo,codigo,buscar,marcar) {
  if (!modulo) {
    buscar(/(?:\[|,)\s*(?:[\w.]+\.)?(?:FeatureGate|InstalledModuleRoute)(?:Attribute)?\s*\(/g,habilitados,
      'El núcleo debe seguir disponible aunque se retire el módulo. Mové la ruta opcional al módulo.');
    return;
  }
  for (const clase of codigo.matchAll(/\bpublic\s+(?:sealed\s+)?(?:partial\s+)?class\s+\w+Controller\b/g)) {
    const fin = clase.index+clase[0].length;
    const desde = Math.max(codigo.lastIndexOf(';',clase.index),codigo.lastIndexOf('}',clase.index),codigo.lastIndexOf('{',clase.index))+1;
    const atributos = codigo.slice(desde,clase.index);
    const gate = puerta.exec(atributos), global = instalada.exec(atributos);
    const accion = global && !gate && puerta.exec(codigo.slice(fin,finDeclaracion(codigo,fin)));
    if (global && (gate || accion)) {
      const mensaje = 'Una ruta global instalada y una habilitación por organización son alternativas. Elegí una sola.';
      if (accion && marcar(fin+accion.index,accion[0].length,habilitados,mensaje)) continue;
      if (!marcar(desde+global.index,global[0].length,habilitados,mensaje) && gate)
        marcar(desde+gate.index,gate[0].length,habilitados,mensaje);
    } else if (!gate && !global) {
      // Una declaración parcial puede tener los atributos en otro archivo.
      const parcial = clase[0].includes('partial ');
      if (!parcial && marcar(clase.index,clase[0].length,habilitados,falta)) continue;
      marcar(desde,fin-desde,habilitados,falta,parcial,'rutaModulo');
    }
  }
}

export function revisarModulos(archivo,codigo,buscar,marcar,texto) {
  if (archivo.endsWith('.Api/Program.cs')) return;
  const propio = /(?:\/Modules\/|\.Domain\/)(\w+)\//.exec(archivo)?.[1];
  if (propio !== 'WhatsApp' && /whatsapp/i.test(texto)) {
    const uso = /\b(?:channel\s*(?:==|!=|is\s+(?:not\s+)?)\s*|_?config(?:uration)?\s*\[\s*|Get(?:Section|RequiredSection|Value(?:<\w+>)?)\s*\(\s*)@?"[^"]*"/gi;
    for (const m of codigo.matchAll(uso)) {
      const clave = texto.slice(m.index+m[0].indexOf('"')+1,m.index+m[0].length-1);
      if (/^whatsapp(?::|$)/i.test(clave))
        marcar(m.index,m[0].length,'modulos','Revisá la dependencia del canal. Su configuración y sus decisiones pertenecen al módulo de WhatsApp.',true);
    }
  }
  if (codigo.includes('ArquitecturaBaseMultitenant.')) {
    for (const m of codigo.matchAll(referencia)) {
      const destino = m[1] ?? m[2];
      if (propio !== destino)
        marcar(m.index,m[0].length,'modulos','Usá un puerto neutral del núcleo. Solo el propio módulo y la composición en Program.cs pueden referenciarlo directamente.');
    }
  }
  if (esControlador(archivo)) revisarController(propio,codigo,buscar,marcar);
  if (codigo.includes('Plan'))
    buscar(/\b(?:tenant|organization)\s*\.\s*Plan\s*(?:==|!=|is\b)\s*@?"/gi,habilitados,
      'Si estás decidiendo la disponibilidad de un módulo, consultá IFeatureService. Puede haber varios orígenes vigentes.',true);
}
