// Perfil de aceptación de la auditoría, independiente de la configuración del producto.
export const perfilLimites = 'Hoy 2026-12-16 v1';
export const plazoHoras = {Crítica:24, Alta:168, Media:720, Baja:2160};
export const presupuesto = {ideal:100, aviso:120, maximo:150};

// Umbrales de advertencia y crítico, y duración continua mínima en segundos.
// fallidos5m recibe el conteo de los últimos cinco minutos, cola la edad en segundos.
export const alertas = {
  cpu:[70,90,300], memoria:[75,90,300], conexiones:[70,85,60], errores:[1,5,300],
  redis:[75,90,0], cola:[30,120,0], fallidos5m:[1,5,0], caida:[null,1,60],
  gasto:[presupuesto.aviso,presupuesto.maximo,0]
};
const natural = v => Number.isSafeInteger(v) && v>=0;
const magnitud = v => Number.isFinite(v) && v>=0;
export function nivelAlerta(tipo,valor,segundos) {
  if (!Object.hasOwn(alertas,tipo) || !magnitud(valor) || !magnitud(segundos))
    throw new Error('Muestra de alerta inválida.');
  const [aviso,critico,minimo]=alertas[tipo];
  if(segundos<minimo) return 'normal';
  if(valor>=critico) return 'crítico';
  return aviso!==null && valor>=aviso ? 'advertencia' : 'normal';
}

const max = (nombre,limite,unidad='')=>[nombre,'≤',limite,unidad];
const min = (nombre,limite,unidad='')=>[nombre,'≥',limite,unidad];
const si = nombre=>[nombre,'=',true,''];
const completo = nombre=>min(nombre,100,'%');
const reglas = {
  'A04.2':{
    backPct:completo('Alcance back'),frontPct:completo('Alcance front'),
    revisadasPct:completo('Alertas revisadas'),defectos:max('Defectos confirmados abiertos',0)
  },
  'A04.3':{
    inventarioPct:completo('Inventario'),clasificadosPct:completo('Avisos clasificados'),
    abiertos:max('Avisos aplicables sin tratamiento',0),vencidos:max('Plazos excedidos',0)
  },
  'A04.4':{
    identificadasPct:completo('Licencias identificadas'),desconocidas:max('Desconocidas',0),
    sinAutorizar:max('Excepciones sin autorización',0),revision:si('Revisión del responsable para este uso')
  },
  'A11.4':{
    planes:si('Planes SQL dentro de presupuesto'),mediaPct:max('Ocupación media',70,'%'),
    minutoPct:max('Ocupación en 60 s',85,'%'),esperaMs:max('Obtener conexión p95',50,'ms'),
    sqlMs:max('SQL interactivo p95',100,'ms'),agotamientos:max('Errores por agotamiento',0),
    libres:min('Conexiones libres en B1ms',2)
  },
  'A12.4':{
    filtroMs:max('Filtrar p95',750,'ms'),retornoMs:max('Volver p95',1000,'ms'),
    teclaMs:max('Desde la última tecla · mediana',250,'ms'),
    crecimientoMiB:max('Incremento tras 20 ciclos',5,'MiB'),heapMiB:max('Heap tras recolección',25,'MiB'),
    estable:si('Sin crecimiento continuo de memoria, elementos u oyentes'),series:min('Series completas',12)
  },
  'A15.4':{
    recuperacionMs:max('Recuperación integral',3600000,'ms'),perdidaMs:max('Ventana de pérdida',300000,'ms'),
    perdidasReplica:max('Operaciones perdidas al caer una copia',0),consistente:si('Datos y adjuntos verificados')
  },
  'A16.3':{
    errores:si('Errores HTTP'),cola:si('Cola y fallidos'),saturacion:si('Saturación'),
    disponibilidad:si('Indisponibilidad'),procedimiento:si('Recepción, atención y recuperación'),
    entregaMs:max('Entrega crítica desde la activación',120000,'ms')
  },
  'A16.4':{
    mensualUsd:max('Infraestructura mensual',presupuesto.maximo,'USD'),librePct:min('Capacidad libre',30,'%'),
    operadores:min('Operadores simultáneos',50),erroresPct:['Errores','<',1,'%'],
    costoMilUsd:min('Costo por mil solicitudes documentado',0,'USD'),variables:si('Presupuestos variables por organización')
  }
};
export const controlesConLimites=Object.keys(reglas);

function evaluarAvisos({avisos,...datos}) {
  if ('abiertos' in datos || 'vencidos' in datos) throw new Error('Se requieren los avisos aplicables.');
  if (avisos==null) return datos;
  if (!Array.isArray(avisos) || avisos.some(a=>!a || !Object.hasOwn(plazoHoras,a.gravedad)
    || !magnitud(a.horas) || typeof a.tratado!=='boolean')) throw new Error('Aviso inválido.');
  return {...datos,abiertos:avisos.filter(a=>!a.tratado).length,
    vencidos:avisos.filter(a=>a.horas>plazoHoras[a.gravedad]).length};
}

const formato = (n,precision=false)=>typeof n==='boolean' ? (n?'Sí':'No') :
  n.toLocaleString('es-AR',precision?{maximumSignificantDigits:17}:{maximumFractionDigits:2});
export function contrastar(id,valores) {
  if(!controlesConLimites.includes(id) || !valores || typeof valores!=='object' || Array.isArray(valores))
    throw new Error('Control sin perfil o mediciones inválidas.');
  const datos=id==='A04.3'?evaluarAvisos(valores):valores;
  if(Object.keys(datos).some(k=>!Object.hasOwn(reglas[id],k))) throw new Error('Medición desconocida en '+id);
  const criterios=Object.entries(reglas[id]).map(([clave,[nombre,op,limite,unidad]])=>{
    const v=datos[clave];
    const meta=[op,formato(limite),unidad].join(' ').trim();
    if(v==null) return {nombre,meta,valor:'Sin verificar',estado:'pendiente'};
    const valido=limite===true ? typeof v==='boolean' : unidad==='%' ? magnitud(v)&&v<=100 :
      !unidad ? natural(v) : clave==='crecimientoMiB' ? Number.isFinite(v) : magnitud(v);
    if(!valido) throw new Error('Medición inválida en '+id+' · '+clave);
    const pasa=op==='≤'?v<=limite:op==='≥'?v>=limite:op==='<'?v<limite:v===limite;
    const preciso=typeof v==='number' && v!==limite && (formato(v)===formato(limite) || Math.abs(v)<0.01);
    return {nombre,meta,valor:formato(v,preciso),estado:pasa?'cumple':clave==='series'?'pendiente':'falla'};
  });
  const estado=['falla','pendiente','cumple'].find(e=>criterios.some(c=>c.estado===e));
  return {estado,criterios};
}

export function aplicarLimites(casos) {
  const medidos=new Set();
  const resultado=casos.map(c=>{
    if(c.valores===undefined) {
      if(c.estado==='cumple' && controlesConLimites.includes(c.id))
        throw new Error('Faltan valores verificables para aprobar '+c.id);
      return c;
    }
    if(c.estado!=='pendiente' || medidos.has(c.id)) throw new Error('Se espera una medición por control pendiente.');
    medidos.add(c.id);
    const {estado,criterios}=contrastar(c.id,c.valores);
    const fallos=criterios.filter(k=>k.estado==='falla').map(k=>k.nombre+' ('+k.valor+' frente a '+k.meta+')');
    const prueba={...c,estado,criterios};
    if(estado!=='pendiente') delete prueba.siguiente;
    if(fallos.length) prueba.motivo='Fuera del límite · '+fallos.join(', ')+'. '+c.motivo;
    return prueba;
  });
  return resultado.filter(c=>!(c.esperaPerfil && c.estado==='pendiente' && c.valores===undefined && medidos.has(c.id)));
}
