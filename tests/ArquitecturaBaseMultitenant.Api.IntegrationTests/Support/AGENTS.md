Pruebas de integración: Support.
Leé [docs/rules/tests.md](../../../docs/rules/tests.md).
Copiá de [AccountJourney.cs](AccountJourney.cs).
- `ApiTestCollectionFactory` reparte las clases de `ApiTestGroup` en 32 colecciones, cada una con su `ApiFactory` (su copia de la base en `SharedPostgres`), y `ApiTestCollectionOrderer` larga primero las más lentas según `api-test-durations.json`; `update-api-test-durations.ps1` la regenera desde el informe de una corrida entera. Una clase que levanta la Api en Development o corre el bootstrap va en `DevelopmentHostTestGroup`.
