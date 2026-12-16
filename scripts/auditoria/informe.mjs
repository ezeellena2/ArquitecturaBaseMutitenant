import { readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
const leer = archivo => readFileSync(new URL(archivo,import.meta.url),'utf8');
const porcentaje = n => n==null ? 'Sin medir' : n.toLocaleString('es-AR',{maximumFractionDigits:1})+' %';

export function html(datos) {
  const motor = readFileSync(createRequire(import.meta.url).resolve('echarts/dist/echarts.min.js'),'utf8');
  return leer('tablero.html').replace('/*ESTILO*/',()=>leer('tablero.css'))
    .replace('/*GRAFICOS*/',()=>motor.replace(/<\/script/gi,'<\\/script'))
    .replace('/*VISTA*/',()=>leer('tablero.js'))
    .replace('/*DATOS*/',()=>JSON.stringify(datos).replaceAll('<','\\u003c'));
}

export function csv({hallazgos}) {
  const columnas = ['id','gravedad','nombre','motivo','propuesta','fuente'];
  const celda = valor => '"'+String(valor??'').replace(/^\s*[=+@-]/,x=>"'"+x).replaceAll('"','""')+'"';
  return '\ufeff'+[columnas,...hallazgos.map(h=>columnas.map(c=>h[c]))].map(f=>f.map(celda).join(',')).join('\r\n');
}

export function markdown({corte,areas,total,hallazgos,bloqueado,medidas=[],controles=[]}) {
  return ['# Auditoría técnica · '+corte.horizonte, '', 'Back `'+corte.back+'` · Front `'+corte.front+'`',
    '', (bloqueado?'**Bloqueado** · ':'')+total.evaluados+' de '+total.aplicables+' controles evaluados.',
    '', '| Área | Cumplimiento | Avance | Cumplen |','|---|---|---|---|',
    ...areas.map(a=>'| '+a.nombre+' | '+(a.aplicables?porcentaje(a.cumplimiento):'No aplica')+
      ' | '+porcentaje(a.avance)+' | '+a.cumplen+'/'+a.aplicables+' |'),
    '', '## Mejoras',...hallazgos.map(h=>'- '+h.id+' · '+h.gravedad+' · '+h.motivo+' '+h.propuesta),
    ...medidas.flatMap(g=>['','## '+g.titulo,'',...g.filas.map(m=>'- '+m.nombre+' · '+m.valor+' · '+m.detalle)]),
    '', '## Pendientes','',...controles.filter(c=>c.estado==='pendiente').map(c=>
      '- '+c.id+' · '+c.nombre+' — '+(c.pruebas.map(p=>p.motivo).join(' ')||'Sin evidencia suficiente.')),''].join('\n');
}
