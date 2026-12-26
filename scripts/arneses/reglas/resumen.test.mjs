import assert from 'node:assert/strict';
import { test } from 'node:test';
import { mkdir, mkdtemp, rm, writeFile } from 'node:fs/promises';
import { dirname, join } from 'node:path';
import { tmpdir } from 'node:os';
import { git } from '../comun/git.mjs';
import { controlar } from './cambio.mjs';
import { revisarResumen } from './resumen.mjs';

const carpeta = 'src/App.Application/Services/Orders/';
const resumen = '/// <summary>Nadie anula un pedido que ya salió del depósito.</summary>';
const revisar = (...lineas) => revisarResumen(carpeta+'OrderPolicy.cs',['using System;','namespace App;',...lineas].join('\n'),true)
  .map(h=>[h.linea,/de (\w+)/.exec(h.real)[1]]);

test('pide el resumen del tipo que abre el archivo y el de cada clase', () => {
  assert.deepEqual(revisar('internal static partial class OrderPolicy;'),[[3,'OrderPolicy']]);
  assert.deepEqual(revisar('// Nadie anula un pedido que ya salió.','public sealed record Order(int Id);'),[[4,'Order']]);
  assert.deepEqual(revisar('/// <summary>Política de pedidos.</summary>','public sealed class OrderPolicy;'),[[4,'OrderPolicy']]);
  assert.deepEqual(revisar(resumen,'public interface IOrderPolicy;','public sealed class OrderPolicy;'),[[5,'OrderPolicy']]);
  assert.deepEqual(revisar(resumen,'public interface IOrderPolicy;','public readonly record struct Row(int Id);','public enum State { On }'),[]);
  assert.deepEqual(revisar(resumen,'[Route("a",','    Name = "b")]','public sealed class OrderPolicy','{','    private sealed class Nested;','}'),[]);
  assert.deepEqual(revisar('/// <summary>','/// Decide si <see cref="Order" /> se anula:','/// nadie anula lo que salió.','/// </summary>','public delegate Task<bool> Decide(int id);'),[]);
  assert.deepEqual(revisar('[assembly: CLSCompliant(false)]'),[]);
});

test('frena un archivo nuevo o movido, avisa al tocar uno viejo y omite pruebas, migraciones y lo que no cambió', async t => {
  const dir = await mkdtemp(join(tmpdir(),'resumen-'));
  t.after(()=>rm(dir,{recursive:true,force:true}));
  const clase = nombre => `namespace App;\n\npublic sealed class ${nombre}\n{\n    private const int Rows = 3;\n    private const int Days = 5;\n}\n`;
  const escribir = async (ruta,texto) => {
    await mkdir(dirname(join(dir,ruta)),{recursive:true});
    await writeFile(join(dir,ruta),texto);
  };
  await git(dir,['init','-q']);
  for (const nombre of ['Viejo','Movido','Ajeno']) await escribir(carpeta+nombre+'.cs',clase(nombre));
  await git(dir,['add','.']);
  await git(dir,['-c','user.name=Prueba','-c','user.email=test@example.invalid','-c','commit.gpgsign=false','commit','-qm','Base']);
  await git(dir,['mv',carpeta+'Movido.cs',carpeta+'Mudado.cs']);
  await escribir(carpeta+'Mudado.cs',clase('Mudado'));
  await escribir(carpeta+'Viejo.cs',clase('Viejo').replace('3','4'));
  await escribir(carpeta+'Nuevo.cs',clase('Nuevo'));
  await escribir(carpeta+'Explicado.cs',clase('Explicado').replace('public',resumen+'\npublic'));
  await escribir('src/App.Infrastructure/Persistence/Migrations/Primera.cs',clase('Primera'));
  await escribir('tests/App.UnitTests/OrderPolicyTests.cs',clase('OrderPolicyTests'));
  await git(dir,['add','.']);
  assert.deepEqual((await controlar(dir)).map(h=>[h.archivo.split('/').pop(),h.tipo,h.aviso,h.linea]),
    [['Mudado.cs','capas-y-flujo',false,3],['Nuevo.cs','capas-y-flujo',false,3],['Viejo.cs','capas-y-flujo',true,3]]);
});
