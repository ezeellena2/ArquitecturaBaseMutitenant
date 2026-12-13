import { mkdir, mkdtemp, readFile, writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { crearCopia, quitarCopia } from '../../comun/copia.mjs';
import { ejecutarProceso } from '../../comun/proceso.mjs';
import { conCandado } from '../../carril.mjs';
import { fallosDeTests, resumenDeTests } from '../../verificar.mjs';

export const nombre = 'excel';
const proyecto = 'ArquitecturaBaseMultitenant.Api.IntegrationTests';
const clase = 'OperacionesExcelTests';
const archivo = 'scripts/arneses/regresiones/casos/' + clase + '.cs';
const criterios = {
  Control: 'Dos cobros normales conservan sus valores y su suma',
  Kan773Total: 'Dos cobros por 100 y 200 suman 300, sin una tercera operación',
  Kan773Limite: 'El total no ocupa uno de los 50 lugares',
  Kan774Hojas: 'Se conservan los dos cobros de hojas distintas',
  Kan774PrimeraVacia: 'La primera hoja vacía no oculta los cobros de la siguiente',
  Kan758RechazoLocal: 'El servicio intenta la tercera fila aunque la segunda ya esté resuelta',
};

export function clasificar(codigo, texto, casos) {
  const { total, pasaron, fallaron, omitidos } = resumenDeTests(texto);
  const fallos = fallosDeTests(texto);
  const rojos = fallos.map(f => f.test.split('.').at(-1));
  if (total !== casos.length || omitidos !== 0 || fallaron !== rojos.length ||
      pasaron !== total - fallaron || (codigo === 0) !== (fallaron === 0) ||
      rojos.some(c => c === 'Control' || !casos.includes(c)) || new Set(rojos).size !== rojos.length ||
      fallos.some(f => !f.detalle.some(l => /Assert\.(Equal|NotNull)\(/.test(l))))
    throw new Error('Corrida inválida. Revisá compilación, control, filtros y excepciones.');
  return rojos;
}

async function preparar(ctx, copia) {
  if (ctx.opciones.binarios) {
    const ruta = proyecto + '.csproj';
    const plantilla = join(ctx.raiz, 'scripts/arneses/regresiones/casos/Binarios.proj');
    await writeFile(join(copia, 'Directory.Build.props'),
      '<Project><Import Project="../../../../tests/Directory.Build.props" /></Project>');
    await writeFile(join(copia, ruta), await readFile(plantilla));
    return { corte:'Binarios locales de Debug, sin verificar HEAD', ruta, carpeta:copia };
  }
  const { corte } = await crearCopia(ctx.raiz, copia);
  return { corte:'HEAD ' + corte, ruta:'tests/' + proyecto + '/' + proyecto + '.csproj',
    carpeta:join(copia, 'tests', proyecto, 'Modules/Forms') };
}

async function ejecutar(ctx, dir) {
  const copia = await mkdtemp(join(dir, 'tmp-'));
  try {
    const { corte, ruta, carpeta } = await preparar(ctx, copia);
    const destino = join(carpeta, clase + '.cs');
    await writeFile(destino, await readFile(join(ctx.raiz, archivo)), { flag: 'wx' });
    const log = join(dir, copia.split('tmp-').at(-1) + '.log');
    const correr = async (args) => {
      const r = await ejecutarProceso(['dotnet', ...args], {
        cwd: copia, timeoutMs: 600000, env: { ...process.env, DOTNET_CLI_UI_LANGUAGE: 'en' },
      });
      const texto = r.stdout + '\n' + r.stderr;
      await writeFile(log, texto, { flag: 'a' });
      if (r.cortado || r.codigo < 0) throw new Error('Proceso interrumpido. ' + log);
      return { codigo: r.codigo, texto };
    };
    const build = ctx.opciones.solucion;
    if (build) {
      const r = await correr(['build', 'ArquitecturaBaseMultitenant.slnx', '-v:q', '-m:2']);
      if (r.codigo) throw new Error('Falló el build. ' + log);
    }
    const r = await correr(['test', '--project', ruta,
      ...(build ? ['--no-build'] : []), '--', '--filter-class', proyecto + '.Modules.Forms.' + clase]);
    let rojos;
    try { rojos = clasificar(r.codigo, r.texto, Object.keys(criterios)); }
    catch (e) { throw new Error(e.message + ' ' + log); }
    ctx.avisar(corte + ' · lector real · ' + (Object.keys(criterios).length - rojos.length) +
      ' de ' + Object.keys(criterios).length + ' casos correctos. Log local ' + log);
    ctx.avisar('KAN-758 prueba el servicio con dobles por fila. Quedan fuera el adaptador de cola, la base y los proveedores.');
    ctx.avisar('KAN-775 pendiente de automatizar. Cambiar de formulario debe recuperar las columnas originales sin enviar valores al modelo.');
    return rojos.map(clave => ctx.crear({ archivo, tipo: 'regresión', clave, accion: 'humano',
      real: clave.replace(/^Kan(\d+).*$/, 'KAN-$1') + ' · falló el criterio «' + criterios[clave] + '»' }));
  } finally {
    await quitarCopia(copia);
  }
}

export async function detectar(ctx) {
  if (!ctx.opciones.detectar) throw new Error('Usá regresiones --detectar.');
  if (ctx.opciones.binarios && ctx.opciones.solucion) throw new Error('Elegí --binarios o --solucion.');
  const dir = join(ctx.raiz, '.local/arneses/regresiones');
  await mkdir(dir, { recursive: true });
  if (ctx.opciones.binarios) return ejecutar(ctx, dir);
  return conCandado(ctx.raiz, 'pesada', () => ejecutar(ctx, dir), { esperaMaxima: 600000 });
}
