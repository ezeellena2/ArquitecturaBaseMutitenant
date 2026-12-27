import assert from 'node:assert/strict';
import { test } from 'node:test';
import { mkdir, mkdtemp, rm, writeFile } from 'node:fs/promises';
import { dirname, join } from 'node:path';
import { tmpdir } from 'node:os';
import { git } from '../comun/git.mjs';
import { controlar } from './cambio.mjs';

const puertos = 'src/App.Application/Interfaces/Integrations/';
const lista = 'tests/App.ArchitectureTests/CommonPieces.txt';

test('avisa si entra un puerto que otras áreas podrían usar y nadie contestó por ellas', async t => {
  const dir = await mkdtemp(join(tmpdir(),'comunes-'));
  t.after(()=>rm(dir,{recursive:true,force:true}));
  const escribir = async (ruta,texto) => {
    await mkdir(dirname(join(dir,ruta)),{recursive:true});
    await writeFile(join(dir,ruta),texto);
    await git(dir,['add',ruta]);
  };
  const tipo = nombre => `/// <summary>Lo que cada área aporta a los recordatorios de una persona.</summary>\npublic interface ${nombre};\n`;
  const avisos = async () => (await controlar(dir)).filter(h=>h.tipo === 'integrarse-con-lo-comun').map(h=>[h.archivo.split('/').pop(),h.aviso]);
  await git(dir,['init','-q']);
  await escribir(lista,'avisar | roles | no | Nadie espera nada de esta área\n');
  await escribir(puertos+'Notices/INoticeSource.cs',tipo('INoticeSource'));
  await git(dir,['-c','user.name=Prueba','-c','user.email=test@example.invalid','-c','commit.gpgsign=false','commit','-qm','Base']);

  // Tocar un puerto que ya estaba, sumar un servicio común o un puerto propio de un módulo no agrega una pieza.
  await escribir(puertos+'Notices/INoticeSource.cs',tipo('INoticeSource')+'// Se ordena por fecha.\n');
  await escribir('src/App.Application/Interfaces/Services/IReminderService.cs',tipo('IReminderService'));
  await escribir('src/App.Application/Modules/Forms/Interfaces/Integrations/IFormSource.cs',tipo('IFormSource'));
  assert.deepEqual(await avisos(),[]);

  await escribir(puertos+'Reminders/IReminderSource.cs',tipo('IReminderSource'));
  assert.deepEqual(await avisos(),[['IReminderSource.cs',true]]);

  await escribir(lista,'avisar | roles | no | Nadie espera nada de esta área\nrecordar | roles | no | Un rol no tiene una fecha que recordar\n');
  assert.deepEqual(await avisos(),[]);
});
