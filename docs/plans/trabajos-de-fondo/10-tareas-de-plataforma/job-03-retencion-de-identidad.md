# E10 · Job 3 · Retención de identidad

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

Mantener `identity.retention` diario y protegido. Queda coordinar con KAN-841 los plazos de los tokens de OpenIddict: hoy todos se podan a los 14 días de vencidos o revocados, fijos en `IdentityRetentionPolicy`, y KAN-841 prueba plazos distintos para los de acceso y los de renovación. `OpenIddictPruner` ya acota cada tramo por fecha y por cantidad. Un plazo nuevo tiene que conservar esa cota y la prueba de `IdentityRetentionTests`.
