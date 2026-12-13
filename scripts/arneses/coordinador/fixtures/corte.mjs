export function incidencia(n, estado = '10000', archivos = []) {
  return { key: 'KAN-' + n, fields: { summary: 'Caso ' + n, issuetype: { id: '10006', name: 'Error' },
    status: { id: estado }, priority: { name: 'High' }, labels: ['back'], issuelinks: [],
    description: 'Ejemplo privado\n' + archivos.join(' ') } };
}
export const pr = (title, repo = 'back') => ({ title, repo, number: 5 });
