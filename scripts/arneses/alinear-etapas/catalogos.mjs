import { readFile } from 'node:fs/promises';
import { join } from 'node:path';
import { porSpec } from '../coordinador/programa.mjs';

const raiz = 'docs/plans/traspasos/22/';
const contrato = raiz+'spec-parte-catalogos.md';
const estudio = 'docs/design/estudio/V4A-Formularios/';
const api = 'src/ArquitecturaBaseMultitenant.Api/Modules/Forms/Controllers/BusinessFormCatalogsController.cs';
const pruebas = 'tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Forms/FormCatalogsMigrationTests.';
const origenes = ['draft','suggestion','version','rule','source','person','value','row','import'];

// La decisión pertenece al anexo. El cierre del diseño general de T22 no acredita el borrado.
export async function revisarCatalogos(ctx, leerFront = ruta=>readFile(join(ctx.hermano.raiz,ruta),'utf8'), fase = porSpec(contrato)) {
  const errores = [];
  const avisar = (archivo, clave, real)=>errores.push(ctx.crear({archivo,linea:1,tipo:'catalogos-320',
    clave:'320:'+clave,real:'320 · '+real,accion:'humano'}));
  const leer = ruta=>ctx.archivos.existe(ruta) ? ctx.leer(ruta) : '';
  const spec = await leer(raiz+'spec.md');
  const seccion = spec.split(/^### Catálogos\s*$/m)[1]?.split(/^#{1,3} /m)[0] ?? '';
  if (fase?.id!=='320' || !/\b320\b/.test(await leer(contrato)) || !/\bA16\b/.test(seccion)
      || !seccion.includes('](spec-parte-catalogos.md)'))
    avisar(raiz+'spec.md','contrato','Vincular el anexo de Catálogos y el par A16 con su decisión.');
  const codigoDe = async ruta=>(await leer(ruta)).replace(/\/\*[^]*?\*\/|\/\/[^\n]*/g,'');
  const controller = await codigoDe(api);
  if (!controller.includes('[Route("api/organization/forms/catalogs")]') || !/\[HttpGet\("\{id:guid\}\/deletion"\)\]\s*\[HasPermission\(Permissions\.Forms\.CatalogsManage\)\]/.test(controller))
    avisar(api,'ruta','Falta la consulta de borrado con el permiso de administración.');
  if (['código listo','verificada'].includes(fase?.estado) && !controller.includes('[HttpDelete("{id:guid}/deletion")]'))
    avisar(api,'borrado','No acreditar el cierre sin la ruta de borrado definitivo.');

  const captura = pruebas+'Capture.cs', historial = pruebas+'Recovery.cs';
  const codigo = await codigoDe(captura);
  const lista = codigo.match(/\bLegacyOrigins\s*=\s*\[([^\]]*)\]/)?.[1] ?? '';
  const presentes = new Set([...lista.matchAll(/"([a-z]+)"/g)].map(m=>m[1]));
  const ramas = new Set([...codigo.matchAll(/^\s*"([a-z]+)"\s*=>/gm)].map(m=>m[1]));
  for (const origen of origenes) {
    if (!presentes.has(origen) || !ramas.has(origen))
      avisar(captura,origen,'Falta el escritor '+origen+' en la prueba de reconstrucción y concurrencia.');
  }
  if (!/\[Theory\]\s*\[MemberData\(nameof\(LegacyWriters\)\)\]\s*public async Task Catalog_capture_serializes_a_legacy_writer_and_a_physical_delete\(/.test(codigo)
      || !codigo.includes('foreach (var origin in LegacyOrigins)') || !codigo.includes('LegacyWrite(origin)')
      || !['false','true'].every(orden=>codigo.includes('cases.Add(origin, '+orden+')')))
    avisar(captura,'carrera','Comprobar los dos órdenes de la carrera para cada escritor.');
  const recuperacion = await codigoDe(historial);
  if (!/\[Fact\]\s*public async Task Backfill_recovers_each_writer_only_for_its_organization_without_certifying_missing_history\(/.test(recuperacion)
      || !recuperacion.includes('LegacyOrigins.ToDictionary(') || !recuperacion.includes('LegacyWrite(origin)'))
    avisar(historial,'historial','Falta la prueba de reconstrucción por organización con los mismos escritores.');

  let canvas;
  if (ctx.hermano?.existe(estudio+'canvas.json')) {
    try { canvas = JSON.parse(await leerFront(estudio+'canvas.json')); }
    catch { /* El hallazgo de A16 cubre también un manifiesto ilegible. */ }
  }
  const control = canvas?.controles?.['V4A-Eliminar'];
  if (!/\bA16\b/.test(control?.spec) || !/\b320\b/.test(control?.control))
    avisar(contrato,'A16','No se pudo comprobar el vínculo de A16 con 320 en el Estudio del front.');
  else {
    for (const [id,ancho] of [['V4A-Eliminar','Escritorio'],['M-V4A-Eliminar','Celular']]) {
      const nombre = id+'.dc.html', archivo = estudio+nombre;
      const titulo = ctx.hermano.existe(archivo) ? (await leerFront(archivo)).match(/<title>([^<]+)<\/title>/)?.[1] : '';
      if (!canvas.boards?.[nombre] || !control.revisiones?.[id] || !/\bA16\b/.test(titulo) || !titulo.includes(ancho))
        avisar(contrato,id,'Falta el tablero A16 de '+ancho+' en '+archivo);
    }
  }
  if (!errores.length) ctx.avisar?.('320 · A16 · nueve orígenes declarados. La ejecución y el cierre se verifican por separado.');
  return errores;
}
