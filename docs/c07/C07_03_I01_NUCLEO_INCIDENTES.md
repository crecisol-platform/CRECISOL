# C07-03 · Incremento I01 — núcleo de decisión de incidentes

**Estado:** candidato de implementación parcial; no certificación integral de C07-03.  
**Base dev:** `71486d550ef4765840f1eec850e87ae24093f587`, PR #229.  
**Autoridad:** [diseño aprobado](C07_02_DISENO_TECNICO.md), [controles](C07_02_DISENO_CONTROLES.json), [modelo](C07_02_MODELO_AMENAZAS_INCIDENTES.json), [Maestro](../MASTER_REFERENCE.md). C07-01 y C07-02 ya certificados en su alcance. Sin referencias externas nuevas; no se instala ni copia una skill.

## Alcance exacto

- Código productivo no expuesto: `backend/src/Crecisol.Domain/Security/C07IncidentTransitionPolicy.cs`. Núcleo puro .NET 10, separado de HTTP/SQL/UI. Implementa las seis transiciones del modelo, dos ámbitos separados, estado terminal y versión CAS como precondición, vocabulario cerrado de motivos y evidencia, revisión de vigencia de política/autoridad y MFA, aprobación independiente ligada a intención/alcance/versión/hash. No consume pruebas ni persiste eventos; tampoco constituye autorización real.
- El ámbito tenant de este incremento exige tenant + sucursal + incidente exactos. El ámbito plataforma no admite tenant/sucursal. Un caso tenant-wide requerirá autoridad explícita adicional; nunca usar sucursal nula como ampliación. Ventanas máximas propuestas de MFA y aprobación: cinco minutos; la política aprobada puede acortarlas. Valores exactos y aprobación de despliegue no se asumen.
- Los snapshots son contratos internos conceptuales para futura lectura independiente bajo bloqueo. No deben crearse desde JSON, claims del cliente, reporte de incidente ni flags de rol. No hay adaptador de autoridad C07 aprobado, DI, controller, ruta, flag, grant, migración productiva ni efecto de negocio.
- Ensayos reales .NET en un runner aislado: todos los pares estado→estado por realm, omisión de cada hecho obligatorio, versiones, contexto, MFA, expiración, revocación, revisión independiente, digest, redacción. Los datos de prueba son sintéticos; no son prueba de la autenticidad de factores reales o del almacenamiento.
- El caso de respuesta tardía de `identity-api.service.ts` sigue pendiente de correctivo y prueba browser. El workflow C06-11 incluye ese archivo en su alcance histórico exacto; no se omite ni se debilita la auditoría anterior para introducir un cambio sin revisión. Se abordará en un incremento delimitado con compatibilidad y regresión explícitas.

## Cobertura y brechas (13 controles)

| Control | Estado del incremento I01 |
|---|---|
| SEC-01 | Inventario de diseño existente; actualización viva de superficies pendiente |
| SEC-02 | Gate de este incremento y verificación Maestro; cadena de entrega integral pendiente |
| SEC-03 | Comparación exacta de realm/tenant/sucursal/recurso y revisiones en política pura; resolver real y regresiones pendientes |
| SEC-04 | Vocabulario/hash cerrados en dominio; validación de transporte, CSP, CORS, SSRF, fuzz de producto pendientes |
| SEC-05 | Cuotas y concurrencia de servicio pendientes |
| SEC-06 | Contrato de evidencia y redacción; persistencia/chain of custody/retención y pruebas SQL pendientes |
| SEC-07 | Núcleo de transición implementado, sujeto a compilación y pruebas; autoridad, CAS transaccional, idempotencia durable y simulacros pendientes |
| SEC-08 | Redacción del dominio; correctivo y validación Angular, privacidad y accesibilidad pendientes |
| SEC-09 | Fixtures de recuperación, hardening local y mediciones pendientes |
| SEC-10 | Contratos y fixtures de idempotencia/QR/pagos pendientes; módulos futuros no activados |
| SEC-11 | Contratos y fixtures de archivos/CMS pendientes; módulos futuros no activados |
| SEC-12 | Contratos y fixtures de expedientes pendientes; módulos futuros no activados |
| SEC-13 | Pruebas y auditoría del incremento; certificación integral y compra del producto pendientes |

Se conservan las siete obligaciones C06 cerradas/no activadas. Si autoridad independiente, persistencia, aislamiento o prueba requerida no existen, la operación afectada permanece denegada. No se adelanta C07-04 ni otro capítulo. P0/P1 bloquean cierre; no se ofrece un "sí lo compraría" hasta que el sistema ejecutable cumpla 9.5/10 por dimensión, no compensable.

## Auditorías y rollback

A: trazabilidad de los requisitos de incidentes a los contratos, cinco motivos y estados del Maestro, compilación y ejecución de contratos.  
B: aislamiento y denegación por defecto, evidencia ligada a intención, revisión independiente, no activación, negativos reales.  
C: alcance exacto de seis archivos nuevos, .NET API compila con Domain, sin acoplamiento a infraestructura, sin cambios de producto existente/esquema/UX.

El gate de este PR comprueba los seis archivos y la preservación de fuente e historial; el workflow ejecuta .NET 10 real y auditoría Python. No declarar éxito hasta observar resultados. MySQL, Angular/Playwright, UI, rendimiento de servicio y simulacros no se ejecutan en I01 por no existir cambios en esas capas; siguen pendientes en C07-03. No asignar nota integral de C07-03 con evidencia parcial. Rollback: revertir únicamente este PR; no hay migración ni efecto persistido. No tocar main, Maestro, SOLQARYN, VPS o producción.
