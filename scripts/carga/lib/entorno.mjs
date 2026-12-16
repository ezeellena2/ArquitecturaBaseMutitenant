// El entorno aislado de la prueba de carga (E18, KAN-728): lo mínimo de `createEnvironment` del recorrido del front, sin
// depender de ese repo. Levanta el AppHost con MT_E2E_ISOLATED=1, espera al preparador, le pasa órdenes por archivo y lo
// apaga siempre. Nunca toca un AppHost que ya estaba corriendo.
import { execFile } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { mkdtemp, readFile, rename, rm, writeFile } from 'node:fs/promises';
import os from 'node:os';
import path from 'node:path';
import { setTimeout as delay } from 'node:timers/promises';
import { fileURLToPath } from 'node:url';
import { promisify } from 'node:util';

export const raiz = fileURLToPath(new URL('../../../', import.meta.url));
const appHostDirectory = path.join(raiz, 'src/ArquitecturaBaseMultitenant.AppHost');
const appHostProject = path.join(appHostDirectory, 'ArquitecturaBaseMultitenant.AppHost.csproj');
const ejecutar = promisify(execFile);
export const api = 'https://localhost:7280';
export const prefijoTemporal = 'mt-e2e-carga-';

async function aspire(args, env = process.env) {
  try {
    return await ejecutar(process.platform === 'win32' ? 'cmd.exe' : 'aspire',
      process.platform === 'win32' ? ['/d', '/s', '/c', 'aspire', ...args] : args,
      { cwd: appHostDirectory, env, timeout: 300_000, maxBuffer: 10 * 1024 * 1024, windowsHide: true });
  } catch { throw new Error(`Falló Aspire ${args[0]}.`); }
}

async function esperarArchivo(archivo, plazo) {
  const limite = Date.now() + plazo;
  while (Date.now() < limite) {
    try { return await readFile(archivo, 'utf8'); } catch (error) { if (error.code !== 'ENOENT' && error.code !== 'EBUSY') throw error; }
    await delay(250);
  }
  throw new Error('El preparador aislado no completó la orden a tiempo.');
}

/** Una orden al preparador y su respuesta. La siembra con volumen grande tarda: el plazo es de la orden. */
function crearOrden(listo) {
  return async (sufijo, datos, plazo = 60_000) => {
    const archivo = listo.replace(/\.ready$/, `.${sufijo}.json`);
    const temporal = `${archivo}.tmp`;
    try {
      await rm(archivo, { force: true }); await rm(`${archivo}.done`, { force: true });
      await writeFile(temporal, JSON.stringify(datos), { flag: 'wx' });
      await rename(temporal, archivo);
      const texto = await esperarArchivo(`${archivo}.done`, plazo);
      let respuesta;
      try { respuesta = JSON.parse(texto); } catch { throw new Error('El preparador no devolvió JSON válido.'); }
      if (respuesta && typeof respuesta.rejected === 'string')
        throw new Error(`El preparador rechazó la orden «${sufijo}» (${respuesta.rejected})${typeof respuesta.detail === 'string' ? `: ${respuesta.detail}` : '.'}`);
      return respuesta;
    } finally {
      await Promise.all([archivo, `${archivo}.done`, temporal].map((item) => rm(item, { force: true })));
    }
  };
}

/** Levanta el entorno; devuelve la carpeta temporal, la función de órdenes y `apagar`, que se llama siempre. */
export async function levantarEntorno({ build = true } = {}) {
  const { stdout } = await aspire(['ps', '--format', 'Json', '--non-interactive']);
  if (JSON.parse(stdout).length !== 0) throw new Error('Hay un AppHost activo; no se puede ocupar su puerto ni detenerlo.');
  const carpeta = await mkdtemp(path.join(os.tmpdir(), prefijoTemporal));
  const listo = path.join(carpeta, `mt-e2e-${randomUUID()}.ready`);
  let arrancado = false;
  let apagado = false;
  const apagar = async () => {
    if (apagado) return;
    apagado = true;
    try {
      if (arrancado) await aspire(['stop', '--non-interactive', '--apphost', appHostProject]);
    } finally {
      // Solo la carpeta propia dentro del temporal del sistema: ahí quedaron los tokens.
      if (path.dirname(carpeta) === os.tmpdir()) await rm(carpeta, { recursive: true, force: true });
    }
  };
  try {
    if (build) {
      try {
        await ejecutar('dotnet', ['build', 'ArquitecturaBaseMultitenant.slnx', '--nologo'],
          { cwd: raiz, timeout: 600_000, maxBuffer: 10 * 1024 * 1024, windowsHide: true });
      } catch { throw new Error('Falló el build; compilá la solución para ver el diagnóstico.'); }
    }
    arrancado = true;
    await aspire(['run', '--detach', '--no-build', '--non-interactive', '--nologo', '--format', 'Json', '--apphost', appHostProject], {
      ...process.env, MT_E2E_ISOLATED: '1', MT_E2E_BUSINESS_EMAIL: `e2e-carga-${randomUUID()}@example.test`,
      MT_E2E_PICKUP_DIR: carpeta, MT_E2E_READY_FILE: listo,
    });
    await esperarArchivo(listo, 300_000);
    return { carpeta, orden: crearOrden(listo), apagar };
  } catch (error) {
    try { await apagar(); } catch (limpieza) { throw new AggregateError([error, limpieza], 'Fallaron el inicio y el apagado del entorno.'); }
    throw error;
  }
}
