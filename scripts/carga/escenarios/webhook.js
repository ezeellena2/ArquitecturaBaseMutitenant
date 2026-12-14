// Webhook de Meta en ráfagas: mensajes de texto firmados con X-Hub-Signature-256 a los números de las organizaciones,
// la grande con nueve de cada diez. La Api los guarda y contesta; el bot no los procesa durante la medición.
import http from 'k6/http';
import crypto from 'k6/crypto';
import { check } from 'k6';
import { api, chicas, datos, grande, opcionesBase, resumen } from './comun.js';
import { cuerpoWebhook, elegir, escenarioDeTasa, metas, perfiles, telefono } from './logica.js';

export const options = {
  ...opcionesBase,
  scenarios: { webhook: escenarioDeTasa(perfiles.webhook, 'default') },
  thresholds: metas('webhook'),
};

export default function () {
  const organizacion = chicas.length === 0 || Math.random() < 0.9 ? grande : elegir(chicas, Math.random());
  const cuerpo = cuerpoWebhook({
    phoneNumberId: organizacion.phoneNumberId,
    wabaId: organizacion.wabaId,
    desde: telefono(Math.floor(Math.random() * 1e6)),
    wamid: `wamid.carga.${__VU}.${__ITER}.${Date.now()}`,
    texto: 'Hola, consulta de carga',
    segundosUnix: Math.floor(Date.now() / 1000),
  });
  const firma = `sha256=${crypto.hmac('sha256', datos.webhookSecret, cuerpo, 'hex')}`;
  const respuesta = http.post(`${api}/webhooks/whatsapp`, cuerpo, {
    headers: { 'Content-Type': 'application/json', 'X-Hub-Signature-256': firma },
    tags: { paso: 'webhook', org: organizacion.big ? 'grande' : 'chica' },
  });
  check(respuesta, { 'webhook 200': (r) => r.status === 200 });
}

export const handleSummary = resumen('webhook');
