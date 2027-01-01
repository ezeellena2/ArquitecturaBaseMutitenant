// Datos ficticios en memoria. No importar en el detector ni en un ejecutor de producto.
export function muestra(caso) {
  return {
    id: caso.id, revision: 'par-1', selector: caso.selector, perfil: caso.perfil,
    permitido: caso.permitido, denegado: caso.esperado, cantidad: 2, omitido: false,
  };
}
