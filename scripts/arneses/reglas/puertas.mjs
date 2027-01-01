/** Matriz de puertas declaradas. No llama al proveedor ni acredita una operación realizada. */
import { isDeepStrictEqual } from 'node:util';
import { pathToFileURL } from 'node:url';
import { git } from '../comun/git.mjs';
import { leerRecurso } from './recursos.mjs';

const contratos = 'docs/contracts/';
const fuentes = 'tests/ArquitecturaBaseMultitenant.ArchitectureTests/CapabilityCoverage/';
const archivos = {api:'openapi',acciones:'assistant-actions',catalogo:'assistant-capabilities',pantallas:'assistant-screens'};
const normalizar = texto => texto.trim().toLowerCase().replace(/\s+\/?/,' ');
const clave = a => (a.id ?? a.key)+'@'+a.version;
const motivo = texto => typeof texto==='string' && /[\p{L}\d]/u.test(texto) &&
  !/^(?:no|pendiente|todo|falta programarlo|n\/a|no aplica)$/i.test(texto.trim());

function antecedentes(tsv) {
  const mapa = new Map();
  for (const [nombre,texto] of Object.entries(tsv)) {
    for (const linea of texto.split(/\r?\n/)) {
      if (!linea.trim() || linea.startsWith('#')) continue;
      const [a,b,c,d] = linea.split('\t').map(s=>s.trim());
      const deuda = nombre==='pendientes.tsv';
      const trabajo = nombre==='jobs.tsv';
      const ruta = normalizar(deuda?b:a);
      if (!mapa.has(ruta)) mapa.set(ruta,[]);
      if (trabajo && c==='-') continue;
      mapa.get(ruta).push({canal:deuda?'pendiente':trabajo?c:b,
        razon:deuda?'Pendiente · '+a:trabajo?d:c, nombre});
    }
  }
  return mapa;
}

function contexto(ruta,operacion) {
  // Son familias del transporte y del ingreso, sin una operación delegable.
  if (operacion['x-access']==='consumer' && / api\/me\/assistant(\/|$)/.test(ruta))
    return 'Sesión privada del Asistente personal';
  if (operacion['x-access']==='consumer' && ruta.includes(' api/me/whatsapp/'))
    return 'Conversación y vinculación del teléfono del titular';
  if (ruta.endsWith(' webhooks/whatsapp')) return 'Recepción técnica del canal';
  if (operacion['x-access']) return;
  if (ruta==='post webhooks/helpdesk/jira' && operacion.parameters?.some(p=>
    p.in==='header' && p.name==='X-Hub-Signature' && p.required===true))
    return 'Recepción técnica de Jira con firma. No representa a una persona.';
  if (/^\w+ api\/(auth|account-recovery|invitations)(\/|$)/.test(ruta)) return 'Ingreso y aceptación personal';
  if (/^get api\/(public-site|reference-data|directory|legal|contact)(\/|$)/.test(ruta))
    return 'Recurso de referencia o sitio público';
}

// McpCapabilityCatalog publica para Empresa. Una lectura general también admite esa identidad.
function accesoMcp(tipo,acceso,habilitado) {
  if (acceso==='consumer') return 'Excluido · acceso personal';
  if (!habilitado) return 'Excluido por canal';
  if (acceso==='platform') return 'Pendiente de P5 · conexión personal de operador de Plataforma';
  if (acceso==='business' || (tipo==='reads' && acceso==null)) return 'Empresa · según permisos';
  return 'Sin conexión compatible';
}

// La ruta sigue cubierta por MCP. Solo la versión que exige otra identidad queda excluida.
function exclusionesPorVersion(reglas,acciones,errores) {
  const porClave=new Map(acciones.map(a=>[clave(a),a]));
  const excluidas=new Set();
  for (const regla of reglas) {
    const personal=porClave.get(regla.accion), tecnica=porClave.get(regla.mcp);
    if (!personal || !tecnica || personal.id!==tecnica.id || personal.version===tecnica.version
      || personal.saveRoute!==regla.ruta || tecnica.saveRoute!==regla.ruta
      || personal.kind!==tecnica.kind || personal.module!==tecnica.module
      || !isDeepStrictEqual(personal.requirement,tecnica.requirement)
      || !motivo(regla.motivo) || excluidas.has(regla.accion)
      || !personal.channels?.some(c=>c.channel==='mcp' && c.on===false && c.reason===regla.motivo)
      || !tecnica.channels?.some(c=>c.channel==='mcp' && c.on===true)) {
      errores.push(regla.accion+' · exclusión MCP por versión inválida en CapabilityCoverage');
      continue;
    }
    excluidas.add(regla.accion);
  }
  return excluidas;
}

export function matriz({api,acciones,catalogo,pantallas,fuentes:tsv,porVersion=[]}) {
  const filas=[], errores=[], usadas=new Set();
  const motivos = antecedentes(tsv);
  const excluidas = exclusionesPorVersion(porVersion,catalogo.actions,errores);
  const rutas = new Map();
  for (const [path,metodos] of Object.entries(api.paths)) {
    for (const [verbo,operacion] of Object.entries(metodos))
      if (/^(get|post|put|patch|delete)$/i.test(verbo)) rutas.set(normalizar(verbo+' '+path),operacion);
  }
  const vistas = new Set(pantallas.screens.map(s=>s.key));
  const pendientes = new Map(acciones.actions.map(a=>[clave(a),a]));
  if (pendientes.size!==acciones.actions.length) errores.push('Acción y versión repetidas');
  for (const tipo of ['actions','reads','reports']) {
    for (const a of catalogo[tipo]) {
      const funcion=clave(a);
      const accion=tipo==='actions';
      if (accion) {
        const base=pendientes.get(funcion);
        if (!base) errores.push(funcion+' · acción ausente o repetida');
        else for (const campo of ['saveRoute','screen','requirement','confirmIn','kind','module'])
          if (!isDeepStrictEqual(base[campo],a[campo])) errores.push(funcion+' · difiere '+campo);
        pendientes.delete(funcion);
      }
      const screens=typeof a.screen==='string'?[a.screen]:Object.values(a.screen??{});
      for (const key of screens) if (!vistas.has(key)) errores.push(funcion+' · falta pantalla '+key);
      const operaciones=accion?[a.saveRoute]:a.routes;
      const publicados=[];
      for (const ruta of operaciones) {
        const id=normalizar(ruta);
        usadas.add(id);
        if (!rutas.has(id)) errores.push(funcion+' · falta en OpenAPI '+ruta);
        for (const regla of motivos.get(id)??[]) {
          // Un POST de búsqueda no es la escritura a la que corresponde la exclusión del canal.
          if (!accion && id.startsWith('post ') && regla.canal!=='todos') continue;
          publicados.push({...regla,ruta});
        }
      }
      function puerta(nombre) {
        const opciones=(a.channels??[]).filter(c=>c.channel===nombre);
        const canal=opciones[0];
        if (opciones.length!==1 || typeof canal.on!=='boolean') {
          errores.push(funcion+' · falta o se repite '+nombre);
          return {on:false,detalle:'Revisar'};
        }
        const vetos=publicados.filter(r=>r.canal==='todos' || r.canal===nombre ||
          (nombre==='mcp' && r.canal==='pendiente-mcp'));
        if (accion && nombre==='mcp' && !canal.on && !excluidas.has(funcion) && !vetos.some(v=>motivo(v.razon)))
          errores.push(funcion+' · falta motivo MCP en CapabilityCoverage');
        if (canal.on) for (const veto of vetos)
          errores.push(funcion+' · '+nombre+' contradice '+veto.nombre+' · '+veto.ruta);
        if (!canal.on && !motivo(canal.reason)) errores.push(funcion+' · '+nombre+' sin motivo');
        return {on:canal.on,detalle:canal.on?'Sí':canal.reason};
      }
      const asistente=puerta('assistant'),mcp=puerta('mcp');
      filas.push({funcion,tipo,web:screens.join(', ') || (operaciones.length?'API sin pantalla declarada':'Sin ruta propia'),
        asistente:asistente.detalle,mcp:mcp.detalle,accesoMcp:accesoMcp(tipo,a.access,mcp.on),rutas:operaciones});
    }
  }
  for (const id of pendientes.keys()) errores.push(id+' · falta en el catálogo de canales');
  for (const [ruta,operacion] of rutas) {
    if (usadas.has(ruta)) continue;
    const razones=motivos.get(ruta)??[];
    const comunes=razones.filter(r=>r.canal==='todos' || r.canal==='pendiente').map(r=>r.razon);
    const asistente=comunes.join(', ') || contexto(ruta,operacion);
    const mcp=razones.find(r=>r.canal==='mcp'||r.canal==='pendiente-mcp')?.razon ?? asistente;
    if (!motivo(asistente) || !motivo(mcp)) errores.push(ruta+' · ruta sin motivo ni declaración');
    filas.push({funcion:ruta,tipo:'http',web:'API',asistente,mcp,accesoMcp:'Sin capacidad declarada',rutas:[ruta]});
  }
  return {filas,errores};
}

export async function desdeGit(raiz,revision='') {
  const ruta = revision ? ['ls-tree','-r','--name-only',revision,'--',fuentes] : ['ls-files','--',fuentes];
  const entradas = (await git(raiz,ruta)).split(/\r?\n/);
  const nombres = entradas.filter(p=>p.endsWith('.tsv'));
  const datos = {fuentes:{}};
  const leer = p=>leerRecurso(raiz,revision,p);
  for (const [clave,nombre] of Object.entries(archivos))
    datos[clave]=JSON.parse(await leer(contratos+nombre+'.json'));
  const versiones=fuentes+'acciones.json';
  if (entradas.includes(versiones)) datos.porVersion=JSON.parse(await leer(versiones));
  for (const archivo of nombres) datos.fuentes[archivo.slice(fuentes.length)]=await leer(archivo);
  return matriz(datos);
}

export async function revisarPuertas(raiz,revisiones) {
  const cambios=(await git(raiz,['diff','--name-only','--no-renames',...revisiones,'--',fuentes,
    ...Object.values(archivos).map(n=>contratos+n+'.json')])).trim();
  if (!cambios) return [];
  const revision=revisiones.includes('--cached')?'':revisiones.at(-1);
  const hallazgo=real=>({archivo:cambios.split(/\r?\n/)[0],linea:1,tipo:'integrarse-con-lo-comun',real});
  try {
    return (await desdeGit(raiz,revision)).errores.map(hallazgo);
  } catch (error) {
    return [hallazgo('No se pudo leer la matriz de puertas · '+error.message)];
  }
}

if (process.argv[1] && pathToFileURL(process.argv[1]).href===import.meta.url) {
  const {filas,errores}=await desdeGit(process.cwd());
  if (!process.argv.includes('--resumen')) {
    console.log('Función\tTipo\tWeb (pantalla o API)\tAsistente\tMCP declarado\tAcceso MCP actual\tRutas');
    for (const f of filas) console.log([f.funcion,f.tipo,f.web,f.asistente,f.mcp,f.accesoMcp,f.rutas.join(', ')]
      .map(s=>String(s??'').replace(/[\t\r\n]/g,' ')).join('\t'));
  }
  console.error('Matriz declarada · '+filas.length+' filas · '+errores.length+' errores');
  for (const mensaje of errores) console.error(mensaje);
  if (errores.length) process.exitCode=1;
}
