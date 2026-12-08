# C07-01 · Extracción canónica y trazabilidad de seguridad

**Estado:** candidato documental; no certificación de runtime ni diseño definitivo.  
**Base dev:** `bbad092532015415e0c1c89191fc48a93646aa51` (PR #225, excepción exclusiva C06 → C07).  
**Autoridad:** Documento Maestro Único, Word blob `fe7aaab60b603f1844e18666e2f99c0ea97e86e9`, SHA-256 `ea5afc89e74915a9b18b9753ddb832f4be8e5d00f5e66b0f008e02e03476444c`.

## Entregables y cobertura

- [Fuente canónica](C07_01_FUENTE_CANONICA.json): reproducción textual de todos los 99 elementos de párrafo de C07 (incluidas celdas y duplicados del contrato de implementación), índices XML 1972 a 2070, base cero; 2 tablas originales de 20 filas incluidas cabeceras, 10 capacidades y 8 riesgos P0. Incluye 7 TEN, las decisiones D-00/D-01/D-02 y 18 criterios COM-T.
- [Matriz](C07_01_MATRIZ_REQUISITOS.json): 25 agrupaciones con trazabilidad íntegra de 99/99 párrafos, propietario funcional, capas, requisitos positivos y negativos, puntos de lectura existentes y dependencias. 28 criterios transversales (7 TEN + 18 COM-T + 3 decisiones). El catálogo es documental; no concede autoridad.
- [Auditor](../../qa/c07_01_requirements_audit.py): compara Word y catálogo, comprueba límites, ejecuta mutaciones hostiles de documentos y valida alcance Git. [Workflow](../../.github/workflows/c07-01-requirements.yml): tres auditorías independientes del incremento.

## Frontera de esta microtarea

C07-01 extrae; C07-02 diseñará; C07-03 codificará; C07-04 probará; C07-05/06/07 auditarán A/B/C; C07-08 cerrará el capítulo. Los puntos de lectura del producto existente no son demostración de seguridad ni propuestas de nuevas rutas. No se cambia frontend, backend, database, permisos, dependencias ni infraestructura. Seguridad, aislamiento por tenant/sucursal/recurso, denegación por defecto, protección de PII y separación SHARED/DEDICATED se mantienen. Los siete pendientes generales de C06 conservan su estado cerrado/no activado. No se dará por cumplida una dependencia pendiente de C06 ni se implementarán pagos, CMS, QR, archivos o infraestructura de otros capítulos de forma anticipada. Los criterios correspondientes se mantienen y, si es necesario, se ensayan mediante fixtures aislados en su fase pertinente. No se realizan despliegues ni se usan datos reales.

La extracción conserva el texto de la fuente incluso donde menciona excepciones P0/P1; la política vigente de CRECISOL exige bloquear P0/P1. La excepción del propietario del 08-12-2026 solo autoriza la secuencia C06 → C07, no excepciones de seguridad.

## Auditorías de esta microtarea y criterio mínimo

| Dimensión | Evidencia verificable | Gate |
|---|---|---|
| A — Producto y fuente | Hash maestro, límites del capítulo, texto exacto, grupos originales, cobertura total y referencias transversales | Todas las comprobaciones A pasan |
| B — Seguridad y privacidad | Denegación de mutaciones de cobertura/autoridad, preservación de P0/P1, pendientes C06, aislamiento y ausencia de grants | Todas las comprobaciones B pasan |
| C — Arquitectura y calidad | Delta exacto de cinco archivos nuevos, referencias existentes, límites por fase, preservación de maestro y producto, rollback documental | Todas las comprobaciones C pasan |

La exigencia es 9.5/10 por dimensión; no se promedian fallos ni se asigna una nota sin evidencia. Para este incremento documental se usa cobertura de criterios obligatorios: 10/10 por dimensión únicamente si todos sus controles aplicables pasan, en caso contrario NO-GO. Compilación Angular/.NET, MySQL y UX visual/rendimiento de producto: N/A **en C07-01**, porque no se modifica código de ejecución, esquema ni interfaz; no son resultados PASS ni quedan dispensados en fases aplicables. El auditor Python y su flujo sí deben ejecutarse realmente.

Rollback: retirar los cinco archivos nuevos mediante reversión del PR documental, sin tocar historial del maestro ni datos. No se certifica C07 completo, no se habilita C08, no se modifica SOLQARYN, main o producción. C07-02 se habilita solo tras cierre de C07-01.
