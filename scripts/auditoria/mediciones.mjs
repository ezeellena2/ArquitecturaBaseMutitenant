import { metas, perfiles } from '../carga/escenarios/logica.js';

export function comprobarActualizacion(previo, actual) {
  const cubiertos = new Set(actual.indicadores.map(i=>i.proyecto));
  const evaluados = new Set(actual.casos.filter(c=>c.estado!=='pendiente').map(c=>c.id));
  if (previo.partes>actual.partes || previo.indicadores.some(i=>!cubiertos.has(i.proyecto)) ||
    (previo.vitest && !actual.vitest) || previo.casos.some(c=>c.estado!=='pendiente' && !evaluados.has(c.id)))
    throw new Error('Faltan resultados ya importados. Se conserva la medición anterior.');
}

// Perfil de consulta y edición de A12.3. Los flujos de escritura requieren
// confirmación en la pantalla recargada y una lectura independiente de la API.
function recorridosCompletos(portada,filas) {
  const flujos=['directorio','mensajes','catalogos','organizaciones','avisos',
    'reporte','integraciones','formularios','edicion'];
  if (!Array.isArray(filas) || filas.length!==4*flujos.length || portada.length!==4) return false;
  return [390,1440].every(width=>['es-AR','en-US'].every(idioma=>{
    const coincide=m=>m?.width===width && m.idioma===idioma && m.desborde===false;
    if (!portada.some(coincide)) return false;
    const grupo=filas.filter(m=>coincide(m) && m.lang===idioma.slice(0,2) && m.completo===true);
    return flujos.every(flujo=>grupo.some(m=>m.flujo===flujo && (flujo!=='edicion' ||
      (m.http===200 && m.lectura===200 && m.persistido===true && m.api===true))));
  }));
}

export function navegador({chrome,axe,muestras},recorridos) {
  if (!Array.isArray(muestras) || !muestras.length || !chrome || !axe) throw new Error('Faltan muestras del navegador.');
  const medidas = muestras.map(m=>{
    if (![390,1440].includes(m.width) || !['es-AR','en-US'].includes(m.idioma) ||
      ![m.tiempos,m.memoria].every(a=>Array.isArray(a) && a.length===5 && a.every(x=>Number.isFinite(x) && x>0)) ||
      !Array.isArray(m.violaciones) || ![m.aprobadas,m.revisar].every(Number.isSafeInteger) ||
      typeof m.foco!=='boolean' || typeof m.desborde!=='boolean') throw new Error('Muestra del navegador incompleta.');
    const mediana=[...m.tiempos].sort((a,b)=>a-b)[2];
    const pico=(Math.max(...m.memoria)/1048576).toLocaleString('es-AR',{maximumFractionDigits:1});
    return {nombre:m.width+' px · '+m.idioma,valor:mediana+' ms de mediana · '+pico+' MiB de pico JS',
      detalle:'5 cargas hasta el enlace de registro, idioma y fuentes. Primer Tab con foco visible '+(m.foco?'sí':'no')+
        ' · Desborde horizontal '+(m.desborde?'sí':'no')+' · axe '+m.aprobadas+' reglas aprobadas, '+
        m.violaciones.length+' infracciones y '+m.revisar+' por revisar.'};
  });
  const fuente='navegador.json · Chrome '+chrome+' · axe-core '+axe;
  const casos = [
    ['A12.2','Portada con datos simulados. Se verificó el primer foco y se ejecutó axe. Falta el recorrido completo de teclado y etiquetas.'],
    ['A12.3','Se midió la portada. Faltan los recorridos completos de los perfiles en ambos anchos e idiomas.'],
    ['A12.4','La portada sola no acredita los ciclos de navegación, memoria y latencia.'],
  ].map(([id,motivo])=>({id,motivo,fuente,estado:'pendiente'}));
  const portadaCompleta = muestras.length===4 && [390,1440].every(width=>['es-AR','en-US'].every(idioma=>
    muestras.some(m=>m.width===width && m.idioma===idioma && m.foco && m.violaciones.length===0)));
  if (portadaCompleta) casos.find(c=>c.id==='A12.2').esperaTeclado=true;
  casos.find(c=>c.id==='A12.4').esperaPerfil=true;
  if (recorridosCompletos(muestras,recorridos)) {
    const caso=casos.find(c=>c.id==='A12.3');
    caso.estado='cumple';
    caso.fuente+=' · recorridos.json';
    caso.motivo='Pasaron las consultas de los ocho recorridos con datos de prueba y la edición de Catálogos con API y relectura en español e inglés a 390 y 1440 px.';
  }
  return {medidas,casos};
}

// Solo se lee el resumen saneado. Los datos de siembra y las peticiones quedan en el entorno efímero.
export function carga(texto) {
  const grupos = {'A11.1':[], 'A11.2':[], 'A11.3':[]};
  const medidas = [];
  const secciones = texto.replaceAll('\r','').split(/^## /m).slice(1);
  for (const nombre of Object.keys(perfiles)) {
    const bloques = secciones.filter(s=>s.startsWith(nombre+'\n'));
    const bloque = bloques[0] ?? '';
    const resumen = bloque.match(/^- Aguantó (\d+\.\d+) pedidos\/s \((\d+) pedidos\), p95 (\d+) ms, errores (\d+\.\d+) %\.$/m);
    const valido = bloques.length===1 && resumen && +resumen[2]>0 && +resumen[4]<=100 && !bloque.includes('k6 terminó');
    const filas = bloque.split('\n');
    if (valido) {
      const pools = [...bloque.matchAll(/^\| ([\w.-]+) \| (\d+) \| (\d+) \| (\d+|s\/d) \|$/gm)];
      const locks = bloque.match(/Esperas por lock .*: (\d+)\./);
      medidas.push({nombre,p95:Number(resumen[3]),valor:resumen[3]+' ms p95',detalle:resumen[2]+' pedidos · '+resumen[1]+' por segundo · '+
        resumen[4]+' % de errores'+(locks?' · '+locks[1]+' esperas simultáneas como máximo':'')+
        (pools.length?' · Conexiones ocupadas como máximo en '+pools.map(m=>m[1]+' '+m[3]+(m[4]==='s/d'?' (sin tope informado)':'/'+m[4])).join(', '):'')});
    }
    for (const [metrica,[condicion]] of Object.entries(metas(nombre))) {
      const id = metrica.includes('paso:')?'A11.1':metrica.includes('org:')?'A11.3':'A11.2';
      const clave = '| \`'+metrica+'\` ';
      const lineas = filas.filter(l=>l.startsWith(clave));
      const color = valido && lineas.length===1 && ['verde','rojo'].find(c=>lineas[0]===clave+condicion+' | '+c+' |');
      const paso = metrica.match(/:(.+)}/)?.[1];
      const objetivo = paso ? (id==='A11.3'?'organización ':'')+paso+' p95 < '+condicion.split('<')[1]+' ms'
        : nombre+(metrica==='checks'?' comprobaciones > 99 %':' errores < 1 %');
      grupos[id].push({color,descripcion:objetivo});
    }
  }
  const fuente = 'k6 · carga.md · Una réplica local';
  const casos = Object.entries(grupos).map(([id,metas])=>{
    const rojas=metas.filter(m=>m.color==='rojo');
    const faltantes=metas.filter(m=>!m.color);
    const detalle = (titulo,grupo) => grupo.length ? ' '+titulo+' '+grupo.map(m=>m.descripcion).join(', ')+'.' : '';
    const verdes = metas.filter(m=>m.color==='verde');
    return {id, fuente, estado:rojas.length?'falla':faltantes.length?'pendiente':'cumple',
      motivo:verdes.length+' de '+metas.length+' metas cumplidas.'+detalle('Incumplidas',rojas)+
        detalle('Sin verificar',faltantes)+(!rojas.length?detalle('Cumplidas',verdes):''),
      ...(rojas.length?{gravedad:'Alta',propuesta:'Revisar tiempos y errores por operación en las metas rojas y repetir el escenario afectado.'}:{})};
  });
  casos.push({id:'A11.4',estado:'pendiente',esperaPerfil:true,fuente,motivo:'Falta contrastar planes SQL, esperas y uso de conexiones con el presupuesto del perfil.'});
  return {casos,medidas};
}
