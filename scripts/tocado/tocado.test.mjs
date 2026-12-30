import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { test } from 'node:test';
import { contratosPendientes, mostrar, paraRepetir, planDe, pruebasDeScripts, sinCommitear, yaTieneTurno } from '../tocado.mjs';
import { cambiosDesde, fotoDe } from './cambios.mjs';

const planear = (cambios, resto = {}) => planDe({ cambios, base: 'b', foto: 'f', clases: [], deDocumentos: ['HarnessTests'], scripts: [], ...resto });
const nombres = (pasos) => pasos.map((p) => p.nombre);

test('un cambio de código compila y prueba; uno de documentación, solo sus reglas', () => {
  const codigo = planear([{ ruta: 'src/A.cs', estado: 'M' }], { clases: ['Legal.LegalCacheTests'] });
  assert.deepEqual(nombres(codigo.antes), ['Reglas del cambio', 'Formato']);
  assert.deepEqual(nombres(codigo.despues), ['Domain', 'Application', 'Arquitectura', 'Integración']);
  assert.deepEqual(codigo.despues.at(-1).comando.slice(-2), ['--filter-class', 'ArquitecturaBaseMultitenant.Api.IntegrationTests.Legal.LegalCacheTests']);

  const docs = planear([{ ruta: 'docs/rules/tests.md', estado: 'M' }]);
  assert.deepEqual(nombres(docs.antes), ['Reglas del cambio']);
  assert.deepEqual(docs.despues.map((p) => p.comando.slice(-2)), [['--filter-class', 'HarnessTests']]);

  assert.equal(planear([{ ruta: 'BannedSymbols.txt', estado: 'M' }]).despues.length, 3);
  assert.deepEqual(nombres(planear([{ ruta: 'src/A.cs', estado: 'D' }]).antes), ['Reglas del cambio']);
});

test('los scripts tocados corren las pruebas de su carpeta', () => {
  const hay = (carpeta) => carpeta === 'carga';
  assert.deepEqual(pruebasDeScripts(['scripts/carga/lib/x.mjs', 'scripts/datos-de-referencia/x.mjs'], hay), ['scripts/carga/*.test.mjs']);
  assert.deepEqual(pruebasDeScripts(['.agents/skills/pr/SKILL.md'], hay), ['scripts/arneses/arnes.test.mjs']);
  assert.deepEqual(pruebasDeScripts(['AGENTS.md'], hay), ['scripts/arneses/arnes.test.mjs']);
  assert.deepEqual(pruebasDeScripts(['docs/AGENTS.md'], hay), []);
  assert.deepEqual(pruebasDeScripts(['scripts/arneses/fila.mjs', 'scripts/arneses/reglas/http.mjs'], hay), ['scripts/arneses/*.test.mjs', 'scripts/arneses/reglas/**/*.test.mjs']);
  assert.deepEqual(pruebasDeScripts(['scripts/arneses/comun/git.mjs'], hay), ['scripts/arneses/**/*.test.mjs']);
  assert.deepEqual(pruebasDeScripts(['scripts/tocado.mjs', '.github/workflows/ci.yml'], hay), ['scripts/tocado/*.test.mjs']);
});

test('no pide otro turno si ya corre dentro del suyo', () => {
  const filas = [{ inicio: 1, copia: 'a', hijo: 10 }, { inicio: null, copia: 'a', hijo: 11 }];
  assert.equal(yaTieneTurno(filas, 'a', [99, 10]), true);
  assert.equal(yaTieneTurno(filas, 'a', [99, 11]), false);
  assert.equal(yaTieneTurno(filas, 'b', [99, 10]), false);
});

test('un paso que pasa ocupa un renglón y uno que falla dice qué, dónde y cómo se arregla', () => {
  const paso = { nombre: 'Formato', comando: ['dotnet', 'format'], arreglo: ['dotnet', 'format', '--include', 'src/A.cs'] };
  assert.deepEqual(mostrar(paso, { codigo: 0, texto: '', log: 'x.log', segundos: 9 }), ['  bien   Formato (9 s)']);
  const falla = mostrar(paso, { codigo: 2, texto: 'src/A.cs(3,1): error WHITESPACE\n', log: 'x.log', segundos: 9 }).join('\n');
  assert.match(falla, /FALLA {2}Formato[\s\S]*A\.cs\(3,1\)[\s\S]*x\.log[\s\S]*Se arregla con: dotnet format --include src\/A\.cs/);
});

test('un contrato publicado sin commitear es una falla, salvo que ya se haya avisado y falte commitear todo', () => {
  const api = 'docs/contracts/openapi.json';
  assert.deepEqual(contratosPendientes([api], [api, 'src/A.cs']), { falla: [api], avisa: [] });
  assert.deepEqual(contratosPendientes([], [api]), { falla: [api], avisa: [] });
  assert.deepEqual(contratosPendientes([], [api, 'src/A.cs']), { falla: [], avisa: [api] });
  // Volvió a quedar como en el commit.
  assert.deepEqual(contratosPendientes([api], ['src/A.cs']), { falla: [], avisa: [] });
});

test('un contrato que solo cambió de finales de línea no está sin commitear', () => {
  const raiz = mkdtempSync(join(tmpdir(), 'tocado-prueba-'));
  const git = (...args) => execFileSync('git', args, { cwd: raiz, encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] });
  const contrato = 'docs/contracts/openapi.json';
  try {
    git('init', '-q');
    git('config', 'core.autocrlf', 'true');
    git('config', 'user.email', 'prueba@example.com');
    git('config', 'user.name', 'Prueba');
    mkdirSync(join(raiz, 'docs/contracts'), { recursive: true });
    mkdirSync(join(raiz, 'src'));
    writeFileSync(join(raiz, contrato), '{\r\n}\r\n');
    git('add', '.');
    git('commit', '-qm', 'uno');
    writeFileSync(join(raiz, contrato), '{\n}\n');
    assert.deepEqual(sinCommitear(raiz), []);

    writeFileSync(join(raiz, contrato), '{ "a": 1 }\n');
    writeFileSync(join(raiz, 'src/Nuevo.cs'), 'class Nuevo { }\n');
    assert.deepEqual(sinCommitear(raiz), ['src/Nuevo.cs', contrato]);
  } finally {
    rmSync(raiz, { recursive: true, force: true });
  }
});

test('un archivo de un módulo suma las pruebas del módulo que usa su contrato', () => {
  const raiz = mkdtempSync(join(tmpdir(), 'tocado-prueba-'));
  const git = (...args) => execFileSync('git', args, { cwd: raiz, encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] });
  const src = 'src/ArquitecturaBaseMultitenant.';
  const canal = `${src}Application/Modules/WhatsApp/Services/Canal.cs`;
  const escribir = (ruta, texto) => { mkdirSync(join(raiz, dirname(ruta)), { recursive: true }); writeFileSync(join(raiz, ruta), texto); };
  try {
    git('init', '-q');
    escribir(`${src}Application/Interfaces/Integrations/StructuredData/ICanal.cs`, 'public interface ICanal { }\n');
    escribir(`${src}Domain/Common/ITenantOwned.cs`, 'public interface ITenantOwned { }\n');
    escribir(canal, 'public sealed class Canal(\n    IReloj reloj) : ICanal, ITenantOwned\n{\n}\n');
    escribir(`${src}Application/Modules/Forms/Services/Publicar.cs`, 'public sealed class Publicar(ICanal canal, ITenantOwned dato)\n{\n}\n');
    // Cumplirlo o registrarlo no es usarlo.
    escribir(`${src}Application/Modules/Assistant/Otro.cs`, 'public sealed class Otro : ICanal { } // ICanal\n');
    escribir(`${src}Infrastructure/Modules/Integrations/Modulo.cs`, 'internal static class Modulo { void M() => s.AddScoped<ICanal, Canal>(); }\n');
    git('add', '.');
    const vacio = git('hash-object', '-t', 'tree', '-w', '--stdin').trim();

    const cambios = cambiosDesde(raiz, vacio, fotoDe(raiz));

    assert.deepEqual(cambios.filter((c) => c.usan).map((c) => [c.ruta, c.usan]), [
      [`${src}Application/Modules/Assistant/Otro.cs`, [{ area: 'Modules.Forms', contrato: 'ICanal' }]],
      [canal, [{ area: 'Modules.Forms', contrato: 'ICanal' }]],
    ]);
  } finally {
    rmSync(raiz, { recursive: true, force: true });
  }
});

test('repite solas las clases que fallaron, si son pocas', () => {
  const falla = (clase) => `con errores ArquitecturaBaseMultitenant.Api.IntegrationTests.${clase}.Un_caso(valor: "a.b") (5s 894ms)\n  Assert.False() Failure\n`;
  assert.deepEqual(paraRepetir(falla('Messaging.OutboxTests') + falla('Messaging.OutboxTests')), ['ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging.OutboxTests']);
  assert.deepEqual(paraRepetir([1, 2, 3, 4, 5, 6].map((n) => falla(`Legal.L${n}Tests`)).join('')), []);
  assert.deepEqual(paraRepetir('se cortó'), []);
});

test('la foto incluye lo que no se commiteó y deja el índice como estaba', () => {
  const raiz = mkdtempSync(join(tmpdir(), 'tocado-prueba-'));
  const git = (...args) => execFileSync('git', args, { cwd: raiz, encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] }).trim();
  try {
    git('init', '-q');
    git('config', 'user.email', 'prueba@example.com');
    git('config', 'user.name', 'Prueba');
    writeFileSync(join(raiz, 'viejo.cs'), 'public class Viejo { }\n');
    writeFileSync(join(raiz, 'queda.cs'), 'public class Queda { }\n');
    git('add', '.');
    git('commit', '-qm', 'uno');
    rmSync(join(raiz, 'viejo.cs'));
    writeFileSync(join(raiz, 'nuevo.cs'), 'public sealed class Nuevo { }\n');
    writeFileSync(join(raiz, 'queda.cs'), 'public class Queda { int x; }\n');

    const cambios = cambiosDesde(raiz, 'HEAD', fotoDe(raiz));

    assert.deepEqual(cambios, [
      { estado: 'A', ruta: 'nuevo.cs', tipos: ['Nuevo'] },
      { estado: 'M', ruta: 'queda.cs', tipos: ['Queda'] },
      { estado: 'D', ruta: 'viejo.cs', tipos: ['Viejo'] },
    ]);
    assert.equal(git('diff', '--cached', '--name-only'), '');
  } finally {
    rmSync(raiz, { recursive: true, force: true });
  }
});
