---
name: evaluar-alternativas
description: Compará la solución existente con librerías, servicios externos y cambios de arquitectura antes de definir un contrato o incorporar tecnología. Usá esta revisión en planes de desarrollo, integraciones y cambios de escala o aislamiento. Para tareas ya decididas verificá si siguen válidos los supuestos.
---

# Evaluar alternativas técnicas

**[Ciclo de vida](../../../docs/rules/ciclo-de-vida.md).** Compará costo de escritura y lectura a diez años, preservación de PK, FK y RLS, disponibilidad histórica, recuperación y carga sobre otras organizaciones. Conservá la opción simple hasta que fallen las mediciones acordadas.

## Antes de elegir

1. Delimitá el problema en un caso verificable. Identificá usuario, ámbito, datos, resultado, fallos que no se admiten y qué motivó revisar la solución. Separá decisiones aprobadas, propuestas y supuestos. Respetá el alcance solicitado, incluidos los límites de una revisión sin implementación.
2. Seguí el recorrido real desde la entrada hasta el efecto y su prueba. Leé AGENTS.md de raíz y carpetas, fichas funcionales, reglas de ambos repos aplicables al cambio, ADR, spec, anexos y restricciones de despliegue. Buscá puertos, servicios, dependencias instaladas y ejemplos ya probados. Señalá la versión instalada y qué falta comprobar.
3. Si una decisión vigente sigue cubriendo el caso, citá su evidencia y la prueba a conservar. Terminá ahí. Reabrí únicamente si cambian el riesgo, el volumen, el soporte, la licencia o el requisito, o si falla una prueba. No hace falta investigar el mercado por cada tarea.

## Cuando hay una elección real

- Compará reutilizar o extender lo existente con la alternativa más prometedora. Considerá otra librería, un proceso aislado o un servicio independiente cuando resuelvan un problema concreto. Consultá fuentes oficiales para versiones, compatibilidad y límites. Separá documentación de mediciones propias. Si falta evidencia, indicá cuál.
- Aplicá a ambas opciones el mismo ejemplo, carga y criterios. Revisá aislamiento por organización y empresa, revocación, salida de datos, errores y reintentos, consultas por operación, espera con conexiones ocupadas, recursos en reposo y pico, costo por uso, licencia, actualización, soporte, despliegue, observabilidad y reversión. Seleccioná lo pertinente. Usá los [límites aprobados](../../../docs/operations/auditoria-tecnica.md#límites-aprobados) cuando correspondan.
- Descartá opciones que incumplan una regla o restricción esencial. Para separar un servicio exigí una razón verificable de aislamiento, disponibilidad, escala o despliegue y un dueño del contrato y de la operación. Contá también red, credenciales, consistencia, fallas parciales y guardias. Separar procesos puede alcanzar.
- Si falta medir, definí una prueba acotada con control independiente, perfil, umbral previo, condición de descarte y tarea responsable. Conservá la alternativa vigente cuando sea segura. Nunca simules resultados, habilites servicios, gastes o uses datos reales por evaluar un diseño.

## Devolución

En la tarea del plan que decide el contrato, condensá **problema → opción recomendada y evidencia → alternativa y costo → prueba y condición para cambiar**. Identificá las reglas y la prueba dirigida existente o pendiente para cada riesgo. En una consulta de solo lectura respondé en el chat. Sin actas ni planes paralelos.

Avisá antes de incorporar una dependencia, infraestructura o costo operativo nuevo. Escalá al usuario decisiones de producto, cambios a lo aprobado y efectos externos que requieran autorización. Separá el tramo condicionado del que puede avanzar. Para IA y MCP aplicá además [arquitectura-ia](../arquitectura-ia/SKILL.md).
