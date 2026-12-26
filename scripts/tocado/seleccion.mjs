// De los archivos cambiados a las clases de integración que hay que correr, con el motivo de cada una.
import { COMUN, MIGRACION, SIEMPRE, destinoDe } from './destinos.mjs';

// Un tipo que nombran más clases que estas es de uso general (User, ApplicationDbContext): nombrarlo no dice nada.
const TIPO_GENERAL = 40;
// Un archivo de apoyo del que dependen más clases que estas es la base de las pruebas (ApiFactory): corre todo.
const APOYO_GENERAL = 200;
// Con más de esto elegido, el resto no cambia la espera: corre todo y se deja de adivinar.
const CASI_TODO = 0.7;
export const SEGUNDOS_SIN_MEDIR = 14;
// La medición redondea a cero las clases cortas, pero en la PC cada una carga su parte del arranque.
const MINIMO_EN_LA_PC = 2;

// Qué tan cerca está una clase del cambio. En la PC se corre desde la más cercana hasta llenar el tiempo.
export const CERCANIA = { cambiada: 0, nombra: 1, parecida: 2, siempre: 3, area: 4, usa: 5, comun: 6 };

const RAIZ = /^I?([A-Z]\w+?)(?:Service|Repository|Reader|Controller|Validator|Configuration|Contracts?|Errors|Request|Response|Options|Job|Module|Source|Store|Handler|Models?)?$/;

const enArea = (clase, area) => clase === area || clase.startsWith(`${area}.`);

/** Las clases que usan un archivo de apoyo, también a través de otros archivos de apoyo. */
export function dependientesDe(ruta, { clases, apoyos }) {
  const pendientes = [ruta];
  const vistos = new Set(pendientes);
  const salida = new Set();
  while (pendientes.length) {
    const tipos = apoyos.get(pendientes.pop())?.tipos ?? [];
    if (!tipos.length) continue;
    const usa = ({ palabras }) => tipos.some((t) => palabras.has(t));
    for (const [nombre, clase] of clases) if (usa(clase)) salida.add(nombre);
    for (const [otra, apoyo] of apoyos) {
      if (!vistos.has(otra) && usa(apoyo)) { vistos.add(otra); pendientes.push(otra); }
    }
  }
  return salida;
}

/**
 * @param cambios [{ ruta, tipos, usan }] los de cambiosDesde: los tipos que declara cada archivo de C#, también los
 * borrados, y las áreas que usan los contratos que cumple.
 * @returns { todo, motivoTodo, clases: Map(nombre → { cercania, motivo }), destinos }
 */
export function seleccionar(cambios, indice, duraciones) {
  const { clases } = indice;
  const elegidas = new Map();
  const elegir = (nombre, cercania, motivo) => {
    if (clases.has(nombre) && (elegidas.get(nombre)?.cercania ?? 9) > cercania) elegidas.set(nombre, { cercania, motivo });
  };
  const elegirDonde = (cumple, cercania, motivo) => { for (const n of clases.keys()) if (cumple(n)) elegir(n, cercania, motivo); };
  const destinos = cambios.map((c) => ({ ...c, destino: destinoDe(c.ruta) }));
  const completo = destinos.find((d) => d.destino.todo);
  let motivoTodo = completo && `${completo.ruta}: ${completo.destino.motivo}`;
  let producto = false;

  for (const { ruta, tipos = [], usan: areasQueUsan = [], destino } of destinos) {
    const nombre = ruta.slice(ruta.lastIndexOf('/') + 1);
    if (destino.prueba) {
      producto = true;
      const propias = [...clases].filter(([, c]) => c.rutas.includes(ruta)).map(([n]) => n);
      for (const n of propias) elegir(n, CERCANIA.cambiada, 'cambió la prueba');
      if (propias.length) continue;
      const usan = dependientesDe(ruta, indice);
      if (usan.size > APOYO_GENERAL) motivoTodo ??= `${ruta}: lo usan ${usan.size} clases de prueba`;
      for (const n of usan) elegir(n, CERCANIA.nombra, `usa ${nombre}`);
      continue;
    }
    if (destino.porNombre) {
      const usa = (n) => clases.get(n).texto.includes(nombre) || tipos.some((t) => clases.get(n).palabras.has(t));
      elegirDonde(usa, CERCANIA.nombra, `usa ${nombre}`);
      continue;
    }
    if (!destino.areas.length && !destino.comun && !destino.migracion && !destino.todo) continue;
    producto = true;

    for (const tipo of tipos) {
      const usan = [...clases].filter(([, c]) => c.palabras.has(tipo)).map(([n]) => n);
      if (usan.length <= TIPO_GENERAL) for (const n of usan) elegir(n, CERCANIA.nombra, `nombra ${tipo}`);
    }
    const raiz = RAIZ.exec(nombre.split('.')[0])?.[1];
    if (raiz?.length >= 4 && !destino.migracion) {
      elegirDonde((n) => n.split('.').at(-1).startsWith(raiz) && destino.areas.some((a) => enArea(n, a)), CERCANIA.parecida, `prueba ${raiz}`);
    }
    for (const area of destino.areas) elegirDonde((n) => enArea(n, area), CERCANIA.area, area);
    for (const { area, contrato } of areasQueUsan) elegirDonde((n) => enArea(n, area) && !/Migration\w*Tests$/.test(n), CERCANIA.usa, `${area} usa ${contrato}`);
    if (destino.migracion) elegirDonde((n) => MIGRACION.test(n), CERCANIA.area, 'migraciones');
    if (destino.comun) {
      elegirDonde((n) => COMUN.some((c) => enArea(n, c)) && !(/Migration\w*Tests$/.test(n)), CERCANIA.comun, 'cambio común');
    }
  }
  if (producto) for (const n of SIEMPRE) elegir(n, CERCANIA.siempre, 'corre siempre');

  const suma = (nombres) => nombres.reduce((s, n) => s + (duraciones[n] ?? SEGUNDOS_SIN_MEDIR), 0);
  const total = suma([...clases.keys()]);
  if (!motivoTodo && total && suma([...elegidas.keys()]) > total * CASI_TODO) motivoTodo = 'el cambio toca casi todas las áreas';
  if (motivoTodo) elegirDonde(() => true, CERCANIA.comun, 'corre todo');
  // `obligado`: un paquete o la solución. Lo demás que pide correr todo se puede recortar al subir.
  return { todo: Boolean(motivoTodo), obligado: Boolean(completo), motivoTodo, clases: elegidas, segundos: suma([...elegidas.keys()]), destinos };
}

/**
 * Lo que corre en la PC: de lo más cercano al cambio a lo más lejano y, a igual cercanía, lo más corto primero, hasta
 * `presupuesto` segundos. Una prueba que se acaba de tocar entra siempre, y también las `fijas`. Lo demás lo corre GitHub.
 */
export function paraLaPc(seleccion, duraciones, { presupuesto = 300, porClase = 60, fijas = [] } = {}) {
  const orden = [...seleccion.clases].map(([nombre, m]) => ({ nombre, ...m, segundos: duraciones[nombre] ?? SEGUNDOS_SIN_MEDIR }))
    .sort((a, b) => a.cercania - b.cercania || a.segundos - b.segundos || (a.nombre < b.nombre ? -1 : 1));
  const corre = [];
  const quedan = [];
  let suma = 0;
  for (const clase of orden) {
    const entra = clase.cercania === CERCANIA.cambiada || fijas.includes(clase.nombre) || (clase.segundos <= porClase && suma + clase.segundos <= presupuesto);
    if (entra) { suma += Math.max(clase.segundos, MINIMO_EN_LA_PC); corre.push(clase); } else quedan.push(clase);
  }
  return { corre, quedan, segundos: suma };
}

// Tres trabajos de unos tres minutos. Con esto un PR termina en unos diez, también el que toca todas las áreas.
const SEGUNDOS_AL_SUBIR = 1800;

/**
 * Lo que corre GitHub en cada subida: lo más cercano al cambio, con más tiempo que en la PC, y siempre aislamiento, permisos y
 * modelo. Lo que queda afuera lo corre la pasada completa, de noche o al cerrar un grupo de PR. Un paquete o la solución corren
 * todo: pueden romper cualquier cosa.
 */
export function paraSubir(seleccion, duraciones, { presupuesto = SEGUNDOS_AL_SUBIR } = {}) {
  const sinTope = seleccion.obligado ? Infinity : presupuesto;
  return paraLaPc(seleccion, duraciones, { presupuesto: sinTope, porClase: sinTope, fijas: SIEMPRE });
}
