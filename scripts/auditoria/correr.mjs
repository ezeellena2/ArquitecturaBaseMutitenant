import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, readFileSync, writeFileSync, renameSync, openSync, closeSync, unlinkSync, lstatSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { catalogo, comparar, evaluar, validarRevision } from './motor.mjs';
import { medir } from './github.mjs';
import { sumarEnsayos } from './fuentes.mjs';
import { incorporarSeries } from './ensayos.mjs';
import { carga, navegador, comprobarActualizacion } from './mediciones.mjs';
import { html, markdown, csv, pendientesCsv } from './informe.mjs';

const repo = resolve(import.meta.dirname,'../..');
const raiz = join(repo,'.local','auditoria');
const argumentos = process.argv.slice(2);
const valor = k => argumentos.find(a=>a.startsWith('--'+k+'='))?.split('=')[1];
const sha = (nombre,carpeta) => {
  const v = valor(nombre) ?? execFileSync('git',['-C',carpeta,'rev-parse','HEAD'],{encoding:'utf8'}).trim();
  if (!/^[0-9a-f]{40}$/.test(v)) throw new Error('Usá el SHA completo del '+nombre);
  return v;
};
const corte = {back:sha('back',repo),front:sha('front',repo+'Front'),horizonte:'Hoy',perfil:'CI main v1',catalogo};
const id = corte.back.slice(0,12)+'-'+corte.front.slice(0,12);
const carpeta = join(raiz,id);
const cargar = ruta => JSON.parse(readFileSync(ruta,'utf8'));
const json = x => JSON.stringify(x,null,2)+'\n';
for (const dir of [join(repo,'.local'),raiz,carpeta]) {
  if (!existsSync(dir)) mkdirSync(dir);
  if (lstatSync(dir).isSymbolicLink()) throw new Error('Directorio de salida enlazado');
}
const guardar = (dir,nombre,contenido) => {
  const ruta = join(dir,nombre);
  const tmp = ruta+'.'+process.pid+'.tmp';
  writeFileSync(tmp,contenido,{flag:'wx'});
  renameSync(tmp,ruta);
};
const lock = join(raiz,'.lock');
const fd = openSync(lock,'wx');
try {
  const archivo = join(carpeta,'evidencia.json');
  const evidencia = argumentos.includes('--sin-red') ? cargar(archivo) : await medir(corte,carpeta);
  if (existsSync(archivo)) comprobarActualizacion(cargar(archivo),evidencia);
  let casos = [...validarRevision(corte,evidencia)];
  const medidas = [];
  const rutaRecorridos = join(carpeta,'recorridos.json');
  let recorridos;
  if (existsSync(rutaRecorridos)) {
    const matriz = cargar(rutaRecorridos);
    validarRevision(corte,{...matriz,casos:[]});
    recorridos = matriz.filas;
  }
  for (const [nombre,titulo,lector] of [
    ['carga.md','k6 · Una réplica local',carga],
    ['navegador.json','Chrome · Portada con datos simulados',texto=>navegador(JSON.parse(texto),recorridos)],
  ]) {
    const ruta=join(carpeta,nombre);
    if (!existsSync(ruta)) continue;
    const perfil=cargar(join(carpeta,nombre+'.corte.json'));
    validarRevision(corte,{...perfil,casos:[]});
    const resultado = lector(readFileSync(ruta,'utf8'));
    casos.push(...resultado.casos);
    medidas.push({titulo,filas:resultado.medidas});
  }
  const revision = join(carpeta,'revision.json');
  let tickets;
  if (existsSync(revision)) {
    const revisado = cargar(revision);
    const manual = incorporarSeries(corte,validarRevision(corte,revisado),nombre=>cargar(join(carpeta,nombre)));
    tickets = revisado.tickets;
    if (revisado.medidas) medidas.push(...revisado.medidas);
    if (manual.some(c=>c.id==='A03.1' && c.estado==='falla' && c.detalle==='rapidas'))
      casos = casos.filter(c=>c.motivo!=='Falló el paso de pruebas rápidas del back.');
    if (manual.some(c=>c.id==='A03.1' && c.estado==='falla' && c.detalle==='vitest'))
      casos = casos.filter(c=>c.motivo!=='Falló el paso de pruebas de Vitest.');
    casos = sumarEnsayos(casos,manual);
  }
  const informe = evaluar(corte,casos,tickets);
  const historico = join(raiz,'historial.json');
  const previos = (existsSync(historico)?cargar(historico):[]).filter(h=>h.id!==id);
  const anterior = previos.filter(p=>p.fecha<evidencia.fecha).at(-1);
  const historial = [...previos,{id,corte,perfilLimites:informe.perfilLimites,fecha:evidencia.fecha,areas:informe.areas,
    controles:informe.controles.map(({id,estado})=>({id,estado}))}].sort((a,b)=>a.fecha.localeCompare(b.fecha));
  const datos = {...evidencia,...informe,id,medidas,historial,actualizado:new Date().toISOString(),
    variaciones:comparar(informe,anterior)};
  const knip = join(carpeta,'knip.json');
  if (existsSync(knip)) {
    const r = cargar(knip);
    if (!Array.isArray(r.issues)) throw new Error('Informe Knip inválido.');
    const archivos = r.files ?? r.issues.filter(i=>i.files?.length).map(i=>i.file);
    datos.knip = {archivos:archivos.length,conAvisos:r.issues.length,candidatos:archivos};
  }
  delete datos.casos;
  const pagina = html(datos);
  guardar(carpeta,'evidencia.json',json(evidencia));
  guardar(carpeta,'corte.json',json(corte));
  guardar(carpeta,'controles.json',json(informe.controles));
  guardar(carpeta,'hallazgos.json',json(informe.hallazgos));
  for (const dir of [carpeta,raiz]) {
    guardar(dir,'resumen.md',markdown(datos));
    guardar(dir,'mejoras.csv',csv(informe));
    guardar(dir,'pendientes.csv',pendientesCsv(informe));
    guardar(dir,'resumen.json',json(datos));
    guardar(dir,'index.html',pagina);
  }
  guardar(raiz,'historial.json',json(historial));
  console.log(join(raiz,'index.html'),id,informe.total,datos.indicadores,datos.partes);
  console.log(datos.fuentes.map(f=>[f.estado,f.avisos]));
} finally {
  closeSync(fd);
  unlinkSync(lock);
}
