# C07-03 · I02 — persistencia de incidentes en fixture aislado

**Estado:** candidato parcial de C07-03, dependiente del incremento I01. No certificación integral, activación ni migración de producto.  
**Base del contenido:** I01 `02fb9f1ffaabbe698bd3a231751f89bce920c97c`; este incremento se integra únicamente después de I01 y con el mismo árbol base.  
**Diseño:** [C07-02](C07_02_DISENO_TECNICO.md), [controles](C07_02_DISENO_CONTROLES.json), [I01](C07_03_I01_NUCLEO_INCIDENTES.md).

## Implementación y alcance

- Adaptador interno de infraestructura `MySqlC07IncidentFixtureLedger`, explícitamente de fixture: solo conexión 127.0.0.1, puerto aleatorio distinto de 3306, esquema crecisol_c07_fixture, principal de ensayo y transacción activa. No registrado en DI ni API. No lee datos reales ni demuestra la fuente de autoridad independiente C05/C06.
- Usa el núcleo I01 real. Bloquea head exacto por realm, tenant, sucursal e incidente; obtiene hora UTC de MySQL después del bloqueo; reevalúa decisión, compara CAS, añade evento y consume los dos proofs de operaciones con aprobación. El caller posee commit/rollback; excepciones de persistencia no se convierten en recibo exitoso.
- Codificación canónica binaria tipada y versionada de la intención, SHA-256 calculado en servidor de fixture. Un evento contiene el recibo mínimo: scope, clave, digest, versión y transición. Replay idéntico exige política vigente y devuelve la versión anterior, no repite efectos; colisión de clave con intención diferente deniega. No se expone el recibo a cliente.
- Tres tablas **solo en database/tests**, no migración: head, evento y proofs consumidos. FK compuesta por ámbito, sentinel cero permitido únicamente para realm plataforma, unicidad de recibo y aprobación, proof ID único entre realms y duties, triggers de transición y de inmutabilidad. Principal temporal del fixture con SELECT y UPDATE solo de estado/revisión del head, SELECT/INSERT de evento/proof. No se alteran grants del runtime.
- El principal de prueba permite escribir el head y las filas del evento dentro de la transacción de la aplicación; no constituye una barrera contra un escritor SQL malicioso que conozca el principal. El adaptador definitivo deberá derivar y revalidar autoridad de fuentes reales, restringir mutaciones (p. ej., EXECUTE-only según diseño revisado), demostrar retención y cifrado de evidencias y validar transacción completa. No afirmar cumplimiento productivo por el fixture.
- Las aprobaciones y proofs del runner son sintéticos, no MFA real. Un resultado de la política o del escritor NO es grant ni autenticación. Los siete pendientes C06 se preservan. No se activa tenant-wide, plataforma privada, datos sensibles ni módulos futuros.

## Prueba y calidad del incremento

A: trazabilidad a SEC-03, SEC-06 y SEC-07 y pruebas .NET/MySQL reales.  
B: carrera CAS, replay exacto, conflicto de intención, ámbito A/B/sucursal/plataforma, revocación, MFA/aprobación ausentes, duplicación de proof entre tenant/duty, rollback posterior a fallo, cierre con P0/P1, permisos SQL y triggers inmutables.  
C: compilación .NET/API, alcance exacto, schema fixture, imagen MySQL 8.4 fijada por digest, sin cambios a producto existente, C06 ni Maestro.

Se ejecuta en contenedor desechable de MySQL, loopback/puerto aleatorio, credenciales generadas y limpieza al salir. Ningún dato productivo, VPS, coste, despliegue, red real, operación monetaria o servicio adicional. Las pruebas de rendimiento, UI, proveedor real de MFA y autorización operativa quedan pendientes de su superficie correspondiente. El análisis de compra sigue pendiente y cada dimensión deberá superar 9.5/10 sin compensación. I02 no completa por sí sola C07-03; no abrir C07-04 ni C08. Rollback: revertir el PR y desechar el contenedor; no hay modificación persistente de esquemas del producto.
