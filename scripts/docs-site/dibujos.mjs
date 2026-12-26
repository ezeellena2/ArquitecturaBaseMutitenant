// Mira los dibujos (mermaid) de docs/ sin armarlos: cuántas cajas tienen, cuántas quedan una al lado de la otra y qué les falta
// para leerse también en el celular. Lo usa la prueba de la web.
import fs from 'node:fs';
import path from 'node:path';

export const limits = { boxes: 12, columns: 3, box: 75, arrow: 34, participants: 4 };

/** Los dibujos de un texto, con el renglón donde empieza cada uno. */
export function drawings(text) {
  return [...text.replace(/\r\n/g, '\n').matchAll(/^```mermaid\n([\s\S]*?)^```/gm)]
    .map(m => ({ line: text.replace(/\r\n/g, '\n').slice(0, m.index).split('\n').length, code: m[1] }));
}

/** Lo que tiene mal un dibujo. Vacío si está bien. */
export function problems(code) {
  const lines = code.trim().split('\n').map(line => line.trim()).filter(line => line && !line.startsWith('%%'));
  // Un diagrama de secuencia muestra cómo se coordinan varias partes: ahí el ancho lo dan los participantes.
  if (lines[0] === 'sequenceDiagram') {
    const parts = lines.filter(line => /^(?:participant|actor) /.test(line)).length;
    return parts > limits.participants ? [`${parts} participantes; máximo ${limits.participants}`] : [];
  }
  const found = [];
  if (lines[0] !== 'flowchart TD') found.push('empieza con «flowchart TD»');
  const boxes = new Map(), arrows = [];
  for (const line of lines.slice(1)) {
    for (const [, id, text] of line.matchAll(/(\w+)\s*(?:\["([^"]*)"\]|\{"[^"]*"\})/g)) boxes.set(id, text ?? '');
    const ids = line.replace(/\["[^"]*"\]|\{"[^"]*"\}/g, '').replace(/\|"?[^|]*"?\|/g, ' ').split(/-\.->|-->|---/).map(part => part.trim()).filter(Boolean);
    for (let i = 1; i < ids.length; i++) arrows.push([ids[i - 1], ids[i]]);
    for (const [, text] of line.matchAll(/\|"([^"]*)"\|/g)) if (text.length > limits.arrow) found.push(`flecha larga: «${text}»`);
  }
  for (const [from, to] of arrows) for (const id of [from, to]) if (!boxes.has(id)) found.push(`la caja ${id} no tiene texto`);
  for (const text of boxes.values()) if (text.length > limits.box) found.push(`caja larga: «${text}»`);
  if (boxes.size > limits.boxes) found.push(`${boxes.size} cajas; máximo ${limits.boxes}`);
  // Cada caja va debajo de la más baja que la señala. Una flecha que vuelve para atrás no la mueve.
  const depth = new Map([...boxes.keys()].map(id => [id, 0])), order = [...boxes.keys()];
  for (let pass = 0; pass < order.length; pass++)
    for (const [from, to] of arrows) if (order.indexOf(from) < order.indexOf(to)) depth.set(to, Math.max(depth.get(to) ?? 0, (depth.get(from) ?? 0) + 1));
  const widest = Math.max(0, ...Object.values(Object.groupBy(depth.values(), value => value)).map(row => row.length));
  if (widest > limits.columns) found.push(`${widest} cajas una al lado de la otra; máximo ${limits.columns}`);
  return [...new Set(found)];
}

/** Todos los dibujos de docs/ con algo mal, como «archivo:renglón: qué». El manual tiene su propio estilo. */
export function badDrawings(root) {
  const files = fs.readdirSync(root, { recursive: true, encoding: 'utf8' }).map(file => file.replaceAll('\\', '/'))
    .filter(file => /^(?:architecture|features|guides|operations|despliegue|rules|decisions)\/.+\.md$/.test(file));
  return files.flatMap(file => drawings(fs.readFileSync(path.join(root, file), 'utf8'))
    .flatMap(({ line, code }) => problems(code).map(problem => `${file}:${line}: ${problem}`)));
}
